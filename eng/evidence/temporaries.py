#!/usr/bin/env python3
"""Probes for views of temporaries (SPEC 3.3 "Temporaries"), each with the verdict SPEC expects.

  temporaries.py list                          prints the id and expected verdict of every probe
  temporaries.py generate --out DIR            writes every probe as DIR/<id>.cs
  temporaries.py run --shard I --shards N --out DIR   runs every N-th probe through eng/conformance's `run` mode
  temporaries.py total --dir DIR               adds up the shards; exits 1 unless every probe is as expected

A shard also builds one probe with each compiler at -O0 and -O3 with --asan and checks that ASan is in the binary.

Expected verdicts:
  accept      C#, the Analyzer, Stage-0 and self accept; managed, Stage-0 and self (-O0 and -O3, ASan and LSan) print
              the expected output and end with the expected exit code
  VIBnnn      the Analyzer, Stage-0 and self report exactly this ID, in the probe's body; C# accepts
  VIBnnn+     the same, but other IDs may come with it; all three report the same set
  csharp      C# itself rejects the program; Stage-0 and self reject it too
"""
import argparse
import concurrent.futures
import json
import os
import re
import subprocess
import sys
from collections import Counter
from pathlib import Path

sys.dont_write_bytecode = True
import common  # noqa: E402

REPO = Path(__file__).resolve().parent.parent.parent
SCRIPT = REPO / "eng" / "conformance" / "run-conformance.sh"
LEGS = ["managed", "stage0-O0-asan", "self-O0-asan", "stage0-O3-asan", "self-O3-asan"]
COMPILERS = {"stage0": "src/vib/bin/Release/net11.0/vib.dll", "self": "src/vib-self/bin/Release/net11.0/vib-self.dll"}
CONTROL = "loop--foreach-copy"
MINIMUM = 200

# Helpers are appended to a probe only when it names them: C# warns about an unused local function.
FUNCTIONS = {
    "MakeVec": "static Vec<int> MakeVec(int a) { Vec<int> v = [a, a + 1, a + 2]; return v; }",
    "MakeBuf": "static StringBuf MakeBuf(string s) { var b = new StringBuf(); b.Append(s); return b; }",
    "MakeMap": "static StrMap<int> MakeMap() { var m = new StrMap<int>(4); _ = m.Set(\"alpha\", 1); return m; }",
    "MakeHolder": "static Holder MakeHolder(int a) => new Holder(a);",
    "MakeBox": "static Box MakeBox(int a) => new Box(a);",
    "MakePair": "static Pair MakePair(int a) => new Pair(a);",
    "MakeNode": "static Option<Node> MakeNode(int v) => Some(new Node(v));",
    "Peek": "static OptionRef<Node> Peek(in Option<Node> o) => o.AsRef();",
    "MakeOptHolder": "static Option<Holder> MakeOptHolder(int a) => Some(new Holder(a));",
    "MakeOpt": "static Option<Vec<int>> MakeOpt(int a) => Some(MakeVec(a));",
    "NoVec": "static Option<Vec<int>> NoVec() => None;",
    "TryVec": "static Result<Vec<int>, int> TryVec(int a) { if (a > 0) return Ok(MakeVec(7)); return Err(3); }",
    "TryOpen": "static Option<Res> TryOpen(int a) { if (a > 0) return Some(Open(a)); return None; }",
    "Open": "static Res Open(int id) => new Res(id);",
    "Grow": "static Vec<int> Grow(Vec<int> v) { v.Add(99); return v; }",
    "View": "static ReadOnlySpan<int> View(in Vec<int> v) => v.AsReadOnlySpan();",
    "Tail": "static ReadOnlySpan<int> Tail(ReadOnlySpan<int> s) => s[1..];",
    "Id": "static ref readonly Vec<int> Id(in Vec<int> v) => ref v;",
    "PickX": "[return: LifetimeOf(\"x\")] static ReadOnlySpan<int> PickX(ReadOnlySpan<int> x, ReadOnlySpan<int> y) => x;",
    "PickY": "[return: LifetimeOf(\"y\")] static ReadOnlySpan<int> PickY(ReadOnlySpan<int> x, ReadOnlySpan<int> y) => y;",
    "PickAny": "[return: LifetimeOf(\"x\", \"y\")] static ReadOnlySpan<int> PickAny(ReadOnlySpan<int> x, ReadOnlySpan<int> y) { if (x[0] > 5) return x; return y; }",
    "AddUp": "static int AddUp(ReadOnlySpan<int> a, ReadOnlySpan<int> b) => a[0] + b[0];",
    "Mix": "static int Mix(Span<int> a, Span<int> b) { a[0] = b[1]; return a[0] * 10 + b[0]; }",
    "Sum": "static int Sum(ReadOnlySpan<int> s) { int t = 0; foreach (var x in s) t += x; return t; }",
    "SumBytes": "static int SumBytes(ReadOnlySpan<byte> s) { int t = 0; foreach (var x in s) t += x; return t; }",
    "Bump": "static void Bump(ref int x) { x = x + 1; WriteLine(x); }",
    "Yes": "static bool Yes(int a) => a > 0;",
    "Num": "static int Num(int a) => a;",
}
TYPES = {
    "Holder": "sealed class Holder(int a) { public Vec<int> Items = [a, a + 1, a + 2]; public ReadOnlySpan<int> All() => Items.AsReadOnlySpan(); }",
    "Box": "struct Box { public Holder H; public Box(int a) { H = new Holder(a); } public readonly ReadOnlySpan<int> Items => H.Items.AsReadOnlySpan(); }",
    "Pair": "struct Pair { public Vec<int> A; public Vec<int> B; public Pair(int a) { A = [a, a + 1, a + 2]; B = [a + 3]; } }",
    "Node": "sealed class Node(int v) { public int V = v; }",
    "Res": "sealed class Res(int id) : IDisposable { public Vec<int> Items = [id, id + 1]; public ReadOnlySpan<int> All() => Items.AsReadOnlySpan(); public void Dispose() { WriteLine(-1); } }",
}

PROBES = []


def named(name, text):
    return re.search(rf"\b{name}\b", text) is not None


def probe(probe_id, group, expect, body, out="", exit_code=0):
    functions, types = [], []
    grown = True
    while grown:
        text = "\n".join([body, *(FUNCTIONS[f] for f in functions), *(TYPES[t] for t in types)])
        more_f = [f for f in FUNCTIONS if f not in functions and re.search(rf"\b{f}\(", text)]
        more_t = [t for t in TYPES if t not in types and named(t, text)]
        functions += more_f
        types += more_t
        grown = bool(more_f or more_t)
    source = "\n".join([body.rstrip("\n"), *(FUNCTIONS[f] for f in functions), *(TYPES[t] for t in types)]) + "\n"
    PROBES.append({"id": probe_id, "group": group, "expect": expect, "source": source, "out": out, "exit": exit_code,
                   "body_lines": len(body.rstrip("\n").split("\n"))})


def lines(*values):
    return "".join(f"{v}\n" for v in values)


class Source:
    """An expression that yields a view of a temporary.

    owner/view: the temporary, and the view of it with {o} for the owner; owner None: only `view`, a whole expression.
    roots: "struct" when C# itself limits the view to the statement (the owner is a struct value), so returning it or
    storing it in an outer variable is a C# error; "class" when C# allows both and only SPEC forbids them.
    pre: statements the expression needs before it. once: the expression may be evaluated only once after `pre`.
    """

    def __init__(self, name, owner, view, values, roots="struct", element="int", span=False, pre="", once=False, owner_type="var"):
        self.name, self.owner, self.view, self.values, self.roots = name, owner, view, values, roots
        self.pre, self.once, self.owner_type = pre, once, owner_type
        self.expr = view if owner is None else view.replace("{o}", owner)
        self.type = f"{'Span' if span else 'ReadOnlySpan'}<{element}>"
        self.reference = f"{'ref' if span else 'ref readonly'} {element}"
        self.sum = "Sum" if element == "int" else "SumBytes"


ALPHA = [ord(c) for c in "alpha"]
SOURCES = [
    Source("vec-asspan", "MakeVec(7)", "{o}.AsSpan()", [7, 8, 9], span=True),
    Source("vec-asreadonlyspan", "MakeVec(7)", "{o}.AsReadOnlySpan()", [7, 8, 9]),
    Source("vec-range", "MakeVec(7)", "{o}[1..3]", [8, 9], span=True),
    Source("vec-readonlyslice", "MakeVec(7)", "{o}.ReadOnlySlice(1, 2)", [8, 9]),
    Source("vec-view-range", "MakeVec(7)", "{o}.AsReadOnlySpan()[1..]", [8, 9]),
    Source("in-parameter", "MakeVec(7)", "View({o})", [7, 8, 9]),
    Source("collection-expression", "[5, 6, 7]", "View({o})", [5, 6, 7], owner_type="Vec<int>"),
    Source("nested-view-calls", "MakeVec(7)", "Tail(View({o}))", [8, 9]),
    Source("nested-owner-calls", "Grow(MakeVec(7))", "{o}.AsReadOnlySpan()", [7, 8, 9, 99]),
    Source("stringbuf-utf8", "MakeBuf(\"abc\")", "{o}.AsUtf8()", [97, 98, 99], element="byte"),
    Source("stringbuf-slice", "MakeBuf(\"abc\")", "{o}.Slice(1, 2)", [98, 99], element="byte"),
    Source("strmap-key", "MakeMap()", "{o}.KeyAt(0)", ALPHA, element="byte"),
    Source("class-field", "MakeHolder(7)", "{o}.Items.AsSpan()", [7, 8, 9], roots="class", span=True),
    Source("class-method", "MakeHolder(7)", "{o}.All()", [7, 8, 9], roots="class"),
    Source("new-object", "new Holder(7)", "{o}.Items.AsReadOnlySpan()", [7, 8, 9], roots="class"),
    Source("box-property", "MakeBox(7)", "{o}.Items", [7, 8, 9], roots="class"),
    Source("struct-field", "MakePair(7)", "{o}.A.AsReadOnlySpan()", [7, 8, 9]),
    Source("move", "Move(m)", "{o}.AsReadOnlySpan()", [7, 8, 9], pre="var m = MakeVec(7);", once=True),
    Source("conditional-owner", "(Yes(1) ? MakeVec(7) : MakeVec(4))", "{o}.AsReadOnlySpan()", [7, 8, 9]),
    Source("switch-owner", "(Num(1) switch { 1 => MakeVec(7), _ => MakeVec(4) })", "{o}.AsReadOnlySpan()", [7, 8, 9]),
    Source("conditional-view", None, "(Yes(1) ? MakeVec(7).AsReadOnlySpan() : MakeVec(4).AsReadOnlySpan())", [7, 8, 9]),
    Source("conditional-mixed", None, "(Yes(0) ? n.AsReadOnlySpan() : MakeVec(7).AsReadOnlySpan())", [7, 8, 9], pre="var n = MakeVec(1);"),
    Source("option-unwrap", "MakeOpt(7).Unwrap()", "{o}.AsReadOnlySpan()", [7, 8, 9]),
    Source("option-unwrapor", "NoVec().UnwrapOr(MakeVec(7))", "{o}.AsReadOnlySpan()", [7, 8, 9]),
    Source("option-class-payload", "MakeOptHolder(7).Unwrap()", "{o}.Items.AsReadOnlySpan()", [7, 8, 9], roots="class"),
    Source("result-unwrap", "TryVec(1).Unwrap()", "{o}.AsReadOnlySpan()", [7, 8, 9]),
    Source("lifetimeof-temporary", None, "PickY(n.AsReadOnlySpan(), MakeVec(7).AsReadOnlySpan())", [7, 8, 9], pre="var n = MakeVec(1);"),
]


def matrix():
    for s in SOURCES:
        pre, v, a = s.pre + "\n" if s.pre else "", s.expr, s.values
        inline = s.pre + " " if s.pre else ""

        def add(context, expect, body, out="", source=s):
            probe(f"{source.name}--{context}", context, expect, body, out)

        # The view is used only within the expression that creates the temporary.
        add("read", "accept", f"{pre}WriteLine({v}[0]);", lines(a[0]))
        add("length", "accept", f"{pre}WriteLine({v}.Length);", lines(len(a)))
        add("from-end", "accept", f"{pre}WriteLine({v}[^1]);", lines(a[-1]))
        add("argument", "accept", f"{pre}WriteLine({s.sum}({v}));", lines(sum(a)))
        add("copied-element", "accept", f"{pre}int e = {v}[1];\nWriteLine(e);", lines(a[1]))
        add("switch-value", "accept", f"{pre}WriteLine({v}.Length switch {{ {len(a)} => 1, _ => 2 }});", lines(1))
        add("loop", "accept", f"int t = 0;\nfor (int i = 0; i < 3; i++)\n{{\n    {inline}t += {v}[0] + i;\n}}\nWriteLine(t);", lines(3 * a[0] + 3))
        add("conditional-arm", "accept", f"for (int i = 0; i < 2; i++)\n{{\n    {inline}WriteLine(i > 0 ? {v}[0] : 0);\n}}", lines(0, a[0]))
        add("short-circuit", "accept", f"for (int i = 0; i < 2; i++)\n{{\n    {inline}WriteLine(i > 0 && {v}[0] > 0);\n}}", lines("False", "True"))
        add("early-return", "accept", f"WriteLine(F(1));\nWriteLine(F(9));\nstatic int F(int k)\n{{\n    {inline}if (k > 3) return k;\n    return {v}[0];\n}}", lines(a[0], 9))
        if not s.once:
            add("twice", "accept", f"{pre}if ({v}[0] > 0) WriteLine({v}.Length);\nelse WriteLine(0);", lines(len(a)))
            add("return-from-condition", "accept", f"WriteLine(F(0));\nWriteLine(F(1000));\nstatic int F(int k)\n{{\n    {inline}if ({v}[0] > k) return {v}.Length;\n    return {v}[1];\n}}", lines(len(a), a[1]))

        # A named variable receives the view.
        add("named", "VIB007", f"{pre}{s.type} s = {v};\nWriteLine(s[0]);")
        add("var", "VIB007", f"{pre}var s = {v};\nWriteLine(s[0]);")
        add("is-var", "VIB007", f"{pre}if ({v} is var s && s.Length > 0) WriteLine(s[0]);")
        add("ref-element", "VIB007", f"{pre}{s.reference} r = ref {v}[0];\nWriteLine(r);")
        add("named-in-loop", "VIB007", f"for (int i = 0; i < 2; i++)\n{{\n    {inline}var s = {v};\n    WriteLine(s[0]);\n}}")
        add("named-early-return", "VIB007", f"WriteLine(F(1));\nstatic int F(int k)\n{{\n    {inline}var s = {v};\n    if (k > 1) return s.Length;\n    return s[0];\n}}")
        escape = "VIB007" if s.roots == "class" else "csharp"
        add("outer-variable", escape, f"{pre}{s.type} s = [];\ns = {v};\nWriteLine(s[0]);")
        add("returned", escape, f"WriteLine(Bad()[0]);\nstatic {s.type} Bad()\n{{\n    {inline}return {v};\n}}")

        # The owner is bound to a local first.
        if s.owner is not None:
            view = s.view.replace("{o}", "o")
            bind = f"{s.owner_type} o = {s.owner};"
            add("owner-local", "accept", f"{pre}{bind}\n{s.type} s = {view};\nWriteLine(s[0]);\nWriteLine(s.Length);", lines(a[0], len(a)))
            add("owner-local-in-loop", "accept", f"for (int i = 0; i < 2; i++)\n{{\n    {inline}{bind}\n    var s = {view};\n    WriteLine(s[0] + i);\n}}", lines(a[0], a[0] + 1))
            if not s.once:
                add("owner-overwritten", "VIB003", f"{pre}{bind}\nvar s = {view};\no = {s.owner};\nWriteLine(s[0]);")


def option_and_result():
    def add(name, expect, body, out="", exit_code=0):
        probe(f"payload--{name}", "option and result payloads", expect, body, out, exit_code)

    use = " is Some<Node>(var n)) WriteLine(n.V);"
    add("peek-pattern", "accept", "if (Peek(MakeNode(7))" + use, lines(7))
    add("peek-converted-argument", "accept", "if (Peek(Some(new Node(7)))" + use, lines(7))
    add("peek-issome", "accept", "WriteLine(Peek(MakeNode(7)).IsSome);", lines("True"))
    add("peek-not-return", "accept", "Run();\nstatic void Run()\n{\n    if (Peek(MakeNode(7)) is not Some<Node>(var n)) return;\n    WriteLine(n.V);\n}", lines(7))
    add("peek-in-loop", "accept", "for (int i = 0; i < 3; i++)\n{\n    if (Peek(MakeNode(i)) is Some<Node>(var n)) WriteLine(n.V);\n}", lines(0, 1, 2))
    add("peek-named", "VIB007", "var r = Peek(MakeNode(7));\nif (r" + use)
    add("peek-converted-named", "VIB007", "var r = Peek(Some(new Node(7)));\nif (r" + use)
    add("peek-is-var", "VIB007", "if (Peek(MakeNode(7)) is var r && r.IsSome) WriteLine(1);")
    add("peek-owner-local", "accept", "var o = MakeNode(7);\nvar r = Peek(o);\nif (r" + use, lines(7))
    add("asref-temporary", "VIB000", "if (MakeNode(7).AsRef()" + use)
    add("asref-static-call", "VIB000", "if (OptionExtensions.AsRef(MakeNode(7))" + use)
    add("asref-local", "accept", "var o = MakeNode(7);\nif (o.AsRef()" + use, lines(7))
    some = "is Some<Vec<int>>(var v)"
    add("some-read", "accept", f"if (MakeOpt(7) {some}) WriteLine(v[0]);", lines(7))
    add("some-view-of-binding", "accept", f"if (MakeOpt(7) {some})\n{{\n    var s = v.AsReadOnlySpan();\n    WriteLine(s[2]);\n}}", lines(9))
    add("some-mutate-binding", "accept", f"if (MakeOpt(7) {some})\n{{\n    v.Add(5);\n    WriteLine(v.Count);\n}}", lines(4))
    add("some-none-path", "accept", f"if (NoVec() {some}) WriteLine(v[0]);\nelse WriteLine(0);", lines(0))
    add("some-not-return", "accept", "Run();\nstatic void Run()\n{\n    if (MakeOpt(7) is not Some<Vec<int>>(var v)) return;\n    var s = v.AsSpan();\n    s[0] = 5;\n    WriteLine(v[0]);\n}", lines(5))
    add("some-break", "accept", f"while (MakeOpt(7) {some})\n{{\n    WriteLine(v[0]);\n    break;\n}}", lines(7))
    add("some-continue", "accept", "for (int i = 0; i < 3; i++)\n{\n    if (MakeOpt(i) is not Some<Vec<int>>(var v)) continue;\n    if (i == 1) continue;\n    WriteLine(v[0]);\n}", lines(0, 2))
    add("switch-expression", "accept", "WriteLine(MakeOpt(7) switch { Some<Vec<int>>(var v) => v[0], NoneType => 0 });", lines(7))
    add("switch-expression-none", "accept", "WriteLine(NoVec() switch { Some<Vec<int>>(var v) => v[0], NoneType => 0 });", lines(0))
    add("switch-expression-view", "accept", "WriteLine(MakeOpt(7) switch { Some<Vec<int>>(var v) => Sum(v.AsReadOnlySpan()), NoneType => 0 });", lines(24))
    statement = "switch (MakeOpt(7))\n{\n    %s\n    case NoneType:\n        WriteLine(0);\n        break;\n}"
    add("switch-statement", "accept", statement % "case Some<Vec<int>>(var v):\n        WriteLine(v.AsReadOnlySpan()[1]);\n        break;", lines(8))
    add("switch-guard-false", "accept", statement % "case Some<Vec<int>>(var v) when v.Count > 5:\n        WriteLine(1);\n        break;\n    case Some<Vec<int>>(var w):\n        WriteLine(w[0]);\n        break;", lines(7))
    add("switch-guard-moves-binding", "VIB005", statement % "case Some<Vec<int>>(var v) when v.Count > 1:\n        WriteLine(Grow(v).Count);\n        break;\n    case Some<Vec<int>>(var w):\n        WriteLine(w[0]);\n        break;")
    add("result-ok", "accept", "WriteLine(TryVec(1) switch { Ok<Vec<int>>(var v) => v.AsReadOnlySpan()[0], Err<int>(var e) => e });", lines(7))
    add("result-err", "accept", "WriteLine(TryVec(0) switch { Ok<Vec<int>>(var v) => v.AsReadOnlySpan()[0], Err<int>(var e) => e });", lines(3))
    add("result-iserr", "accept", "WriteLine(F(1));\nWriteLine(F(0));\nstatic int F(int a)\n{\n    if (TryVec(a).IsErr(out var v, out var e)) return e.Error;\n    return v.AsReadOnlySpan()[0];\n}", lines(7, 3))
    add("option-isnone", "accept", "WriteLine(F(7));\nstatic int F(int a)\n{\n    if (MakeOpt(a).IsNone(out var v)) return 0;\n    return v.AsReadOnlySpan()[0];\n}", lines(7))
    add("unwrap-returned", "accept", "WriteLine(F().Count);\nstatic Vec<int> F() => MakeOpt(7).Unwrap();", lines(3))
    add("unwrapor-unused-fallback", "accept", "WriteLine(MakeOpt(7).UnwrapOr(MakeVec(1)).Count);", lines(3))
    add("discarded-option", "accept", "_ = MakeOpt(7);\nWriteLine(1);", lines(1))


def loops_and_foreach():
    def add(name, expect, body, out="", exit_code=0):
        probe(f"loop--{name}", "loops and foreach", expect, body, out, exit_code)

    add("foreach-copy", "accept", "foreach (var x in MakeVec(7)) WriteLine(x);", lines(7, 8, 9))
    add("foreach-copy-break", "accept", "foreach (var x in MakeVec(7))\n{\n    WriteLine(x);\n    break;\n}", lines(7))
    add("foreach-copy-return", "accept", "WriteLine(F());\nstatic int F()\n{\n    foreach (var x in MakeVec(7))\n    {\n        if (x > 7) return x;\n    }\n    return 0;\n}", lines(8))
    add("foreach-copy-nested", "accept", "int t = 0;\nforeach (var x in MakeVec(1))\n{\n    foreach (var y in MakeVec(x)) t += y;\n}\nWriteLine(t);", lines(27))
    add("foreach-copy-conditional", "accept", "foreach (var x in Yes(1) ? MakeVec(7) : MakeVec(1)) WriteLine(x);", lines(7, 8, 9))
    add("foreach-copy-unwrap", "accept", "foreach (var x in MakeOpt(7).Unwrap()) WriteLine(x);", lines(7, 8, 9))
    add("foreach-copy-move", "accept", "var v = MakeVec(7);\nforeach (var x in Move(v)) WriteLine(x);", lines(7, 8, 9))
    add("foreach-ref", "VIB007", "foreach (ref var x in MakeVec(7))\n{\n    x = x + 1;\n    WriteLine(x);\n}")
    add("foreach-ref-span", "VIB007", "foreach (ref var x in MakeVec(7).AsSpan())\n{\n    x = x + 1;\n    WriteLine(x);\n}")
    add("foreach-ref-readonly", "VIB007", "foreach (ref readonly var x in MakeVec(7).AsReadOnlySpan()) WriteLine(x);")
    add("foreach-lines", "VIB007", "foreach (var line in MakeBuf(\"a\\nbb\").Lines()) WriteLine(line);")
    add("foreach-utf8-lines", "VIB007", "foreach (var line in MakeBuf(\"a\\nbb\").AsUtf8().Lines()) WriteLine(line);")
    add("foreach-ref-owner-local", "accept", "var v = MakeVec(7);\nforeach (ref var x in v)\n{\n    x = x + 1;\n    WriteLine(x);\n}", lines(8, 9, 10))
    add("foreach-lines-owner-local", "accept", "var b = MakeBuf(\"a\\nbb\");\nforeach (var line in b.Lines()) WriteLine(line);", lines("a", "bb"))
    add("while-condition", "accept", "int n = 0;\nwhile (MakeVec(n).AsReadOnlySpan()[0] < 3) n++;\nWriteLine(n);", lines(3))
    add("do-condition", "accept", "int n = 0;\ndo\n{\n    n++;\n} while (MakeVec(n)[0] < 3);\nWriteLine(n);", lines(3))
    add("for-header", "accept", "for (int i = MakeVec(0)[0]; i < MakeVec(3)[0]; i += MakeVec(1)[0]) WriteLine(i);", lines(0, 1, 2))
    add("continue-after-temporary", "accept", "for (int i = 0; i < 3; i++)\n{\n    if (MakeVec(i).AsReadOnlySpan()[0] == 1) continue;\n    WriteLine(i);\n}", lines(0, 2))
    add("foreach-copy-view", "accept", "foreach (var x in MakeVec(7).AsReadOnlySpan()) WriteLine(x);", lines(7, 8, 9))
    add("foreach-copy-in-parameter", "accept", "foreach (var x in View(MakeVec(7))) WriteLine(x);", lines(7, 8, 9))
    add("foreach-copy-class-field", "accept", "foreach (var x in MakeHolder(7).Items) WriteLine(x);", lines(7, 8, 9))
    add("foreach-copy-utf8", "accept", "foreach (var x in MakeBuf(\"ab\").AsUtf8()) WriteLine(x);", lines(97, 98))


def using_resources():
    def add(name, expect, body, out="", exit_code=0):
        probe(f"using--{name}", "using", expect, body, out, exit_code)

    add("read", "accept", "using var r = Open(7);\nWriteLine(r.All()[0]);", lines(7, -1))
    add("named-view", "accept", "using var r = Open(7);\nReadOnlySpan<int> s = r.All();\nWriteLine(s[1]);", lines(8, -1))
    add("statement", "accept", "using (var r = Open(7))\n{\n    WriteLine(Sum(r.All()));\n}\nWriteLine(0);", lines(15, -1, 0))
    add("loop", "accept", "for (int i = 0; i < 2; i++)\n{\n    using var r = Open(i);\n    WriteLine(r.All()[1]);\n}", lines(1, -1, 2, -1))
    early = "static int F(int k)\n{\n    using var r = Open(7);\n    if (r.All()[0] > k) return MakeVec(k).AsReadOnlySpan()[1];\n    return r.All().Length;\n}"
    add("early-return", "accept", f"WriteLine(F(1));\nWriteLine(F(9));\n{early}", lines(-1, 2, -1, 2))
    add("moved-temporary", "accept", "Eat(Open(7));\nstatic void Eat(Res r)\n{\n    using var o = r;\n    WriteLine(o.All()[0]);\n}", lines(7, -1))
    add("option-guard", "accept", "Run(7);\nRun(0);\nWriteLine(5);\nstatic void Run(int a)\n{\n    if (TryOpen(a).IsNone(out var r)) return;\n    using var o = r;\n    WriteLine(o.All()[0]);\n}", lines(7, -1, 5))
    add("option-switch", "accept", "switch (TryOpen(7))\n{\n    case Some<Res>(var r):\n    {\n        using var o = r;\n        WriteLine(o.All()[0]);\n        break;\n    }\n    case NoneType:\n        WriteLine(0);\n        break;\n}", lines(7, -1))
    add("two-temporaries-inside", "accept", "using var r = Open(7);\nWriteLine(AddUp(r.All(), MakeVec(1).AsReadOnlySpan()));", lines(8, -1))
    add("view-returned", "VIB007+", "WriteLine(F()[0]);\nstatic ReadOnlySpan<int> F()\n{\n    using var r = Open(7);\n    return r.All();\n}")
    add("linear-temporary-not-consumed", "VIB006+", "WriteLine(Open(7).All()[0]);")


def calls_and_statements():
    def add(name, expect, body, out="", exit_code=0):
        probe(f"call--{name}", "nested calls and statements", expect, body, out, exit_code)

    add("two-temporaries", "accept", "WriteLine(AddUp(MakeVec(1).AsReadOnlySpan(), MakeVec(5).AsReadOnlySpan()));", lines(6))
    add("two-mutable-temporaries", "accept", "WriteLine(Mix(MakeVec(1).AsSpan(), MakeVec(5).AsSpan()));", lines(65))
    add("owner-chain", "accept", "WriteLine(View(Grow(Grow(MakeVec(7)))).Length);", lines(5))
    add("view-chain", "accept", "WriteLine(AddUp(View(MakeVec(1)), Tail(View(MakeVec(5)))));", lines(7))
    add("extend-from-temporary", "accept", "var v = MakeVec(1);\nv.Extend(MakeVec(5).AsReadOnlySpan());\nWriteLine(v.Count);\nWriteLine(v[3]);", lines(6, 5))
    add("append-from-temporary", "accept", "var b = MakeBuf(\"ab\");\nb.Append(MakeBuf(\"cd\").AsUtf8());\nWriteLine(b.AsUtf8());", lines("abcd"))
    add("write-temporary-text", "accept", "WriteLine(MakeBuf(\"ab\").AsUtf8());\nWriteLine(MakeMap().KeyAt(0));", lines("ab", "alpha"))
    add("lifetimeof-named", "accept", "var n = MakeVec(1);\nvar s = PickX(n.AsReadOnlySpan(), MakeVec(5).AsReadOnlySpan());\nWriteLine(s[0]);", lines(1))
    add("lifetimeof-any", "VIB007", "var n = MakeVec(1);\nvar s = PickAny(n.AsReadOnlySpan(), MakeVec(5).AsReadOnlySpan());\nWriteLine(s[0]);")
    add("lifetimeof-any-same-expression", "accept", "var n = MakeVec(1);\nWriteLine(PickAny(n.AsReadOnlySpan(), MakeVec(5).AsReadOnlySpan())[0]);", lines(5))
    add("recursion", "accept", "WriteLine(Rec(4));\nstatic int Rec(int k) => k == 0 ? 0 : MakeVec(k).AsReadOnlySpan()[0] + Rec(k - 1);", lines(10))
    add("ref-return", "accept", "WriteLine(Id(MakeVec(7))[0]);", lines(7))
    add("ref-return-named", "VIB007", "ref readonly Vec<int> r = ref Id(MakeVec(7));\nWriteLine(r[0]);")
    add("ref-argument-into-temporary", "accept", "Bump(ref MakeVec(7).AsSpan()[0]);", lines(8))
    add("store-into-temporary", "accept", "MakeVec(7).AsSpan()[0] = 5;\nWriteLine(1);", lines(1))
    add("owner-moved-under-view", "VIB003", "var o = MakeVec(7);\nWriteLine(Two(o.AsReadOnlySpan(), o));\nstatic int Two(ReadOnlySpan<int> s, Vec<int> v) => s[0] + v[0];")
    add("by-value-owner-view-returned", "VIB007", "WriteLine(Bad(MakeHolder(7))[0]);\nstatic ReadOnlySpan<int> Bad(Holder h) => h.All();")
    add("by-value-vec-view-returned", "csharp", "WriteLine(Bad(MakeVec(7))[0]);\nstatic ReadOnlySpan<int> Bad(Vec<int> v) => v.AsReadOnlySpan();")
    add("panic-with-live-temporary", "accept", "WriteLine(MakeVec(7).AsReadOnlySpan()[Num(5)]);", "", 101)
    add("discarded-vec", "accept", "_ = MakeVec(7);\nWriteLine(1);", lines(1))
    add("statement-result", "accept", "MakeVec(7);\nWriteLine(1);", lines(1))
    add("reassigned-owner", "accept", "var v = MakeVec(7);\nv = Grow(v);\nv = Grow(v);\nWriteLine(v.Count);", lines(5))
    add("and-chain", "accept", "if (MakeVec(7)[0] == 7 && MakeVec(8)[0] == 8) WriteLine(1);\nelse WriteLine(0);", lines(1))
    add("or-chain", "accept", "if (MakeVec(7)[0] == 1 || MakeVec(8)[0] == 8) WriteLine(1);\nelse WriteLine(0);", lines(1))
    arms = "WriteLine((%s ? v.AsReadOnlySpan() : MakeVec(1).AsReadOnlySpan()).Length);\n"
    add("conditional-arms-both-ways", "accept", "Vec<int> v = [9];\n" + arms % "Yes(1)" + arms % "Yes(0)", lines(1, 3))
    add("conditional-arms-named-owners", "accept", "var n = MakeVec(1);\nvar m = MakeVec(7);\nvar s = Yes(0) ? n.AsReadOnlySpan() : m.AsReadOnlySpan();\nWriteLine(s[0]);", lines(7))


matrix()
option_and_result()
loops_and_foreach()
using_resources()
calls_and_statements()


def ids(text):
    """The diagnostic IDs in `ID@line:column message` or `error ID: message` text."""
    return sorted(set(re.findall(r"\b((?:VIB|CS)\d{3,4})(?=[@:])", text)))


def parse(text):
    """The oracle lines that `run` prints after the source."""
    start = text.rfind("\nsdk-roslyn errors: ")
    if start < 0:
        return None
    fields, runs, disagreements = {}, {}, []
    for line in text[start + 1:].splitlines():
        key, _, value = line.partition(": ")
        if key == "DISAGREEMENT":
            disagreements.append(value)
        elif key.endswith(" run"):
            runs[key[:-4]] = value
        else:
            fields[key] = value
    if any(k not in fields for k in ("analyzer", "stage0 check", "self check")):
        return None
    self_check = fields["self check"]
    # The line of every VIB diagnostic, to see that it is reported in the probe and not in a helper.
    at = {"analyzer": re.findall(r"\bVIB\d{3}@(\d+):", fields["analyzer"]),
          "stage0": re.findall(r"\bVIB\d{3}@(\d+):", fields["stage0 check"]),
          "self": re.findall(r"\((\d+),\d+\): error VIB\d{3}", self_check)}
    return {
        "at": {f: [int(n) for n in found] for f, found in at.items()},
        "csharp": ids(fields["sdk-roslyn errors"]),
        "warnings": ids(fields.get("sdk-roslyn warnings (errors under TreatWarningsAsErrors)", "")),
        "analyzer": ids(fields["analyzer"]),
        "stage0": [] if fields["stage0 check"] == "OK" else ids(fields["stage0 check"]) or ["(no ID)"],
        "self": [] if self_check.startswith("exit=0 ") else (ids(self_check) if self_check.startswith("exit=1 ") else []) or ["(no ID)"],
        "crash": " CRASH " in fields["analyzer"] or " CRASH " in fields["stage0 check"] or not re.match(r"exit=[01] ", self_check),
        "runs": runs,
        "disagreements": disagreements,
    }


def judge(p, r):
    """Problems of one probe, most serious first; empty when everything is as expected."""
    if r is None:
        return ["harness: the tool printed no result"]
    problems = []
    frontends = {"analyzer": r["analyzer"], "stage0": r["stage0"], "self": r["self"]}
    accepts = [f for f, found in frontends.items() if not found]
    if r["crash"]:
        problems.append("crash: a frontend crashed")
    expect = p["expect"]
    if expect == "csharp":
        if not r["csharp"]:
            problems.append("probe: C# accepts this program, the expectation is wrong")
        # The Analyzer runs beside the C# errors and need not repeat them.
        problems += [f"unsound: {f} accepts a program that C# rejects" for f in accepts if f != "analyzer"]
        return problems
    if r["csharp"]:
        return problems + [f"probe: C# rejects this program ({', '.join(r['csharp'])}), the probe is wrong"]
    if expect == "accept":
        problems += [f"over-rejection: {f} reports {', '.join(found)}" for f, found in frontends.items() if found]
        if not any(frontends.values()):
            want = f"exit={p['exit']} out=[{p['out'].replace(chr(10), '|')}]"
            for leg in LEGS:
                got = r["runs"].get(leg)
                if got is None:
                    problems.append(f"run: {leg} did not run")
                elif not got.startswith(want + " err=["):
                    problems.append(f"run: {leg} gives {got[:200]}, expected {want}")
    else:
        want = expect.rstrip("+")
        problems += [f"unsound: {f} accepts, expected {want}" for f in accepts]
        for f, found in frontends.items():
            if found and (found != [want] if not expect.endswith("+") else want not in found):
                problems.append(f"wrong ID: {f} reports {', '.join(found)}, expected {expect}")
            at = r["at"][f]
            if found and (not at or max(at) > p["body_lines"]):
                problems.append(f"wrong place: {f} reports at line {', '.join(map(str, at)) or '(none)'}, the probe ends at {p['body_lines']}")
        if len({tuple(x) for x in frontends.values()}) > 1:
            problems.append("disagreement: the frontends report different IDs")
    problems += [f"disagreement: {d}" for d in r["disagreements"]]
    return problems


def cmd_generate(out):
    folder = Path(out)
    folder.mkdir(parents=True, exist_ok=True)
    for p in PROBES:
        (folder / f"{p['id']}.cs").write_text(p["source"])


def sanitizers(out):
    """A program that runs cleanly under ASan says nothing when ASan is missing. help=1 makes an instrumented binary
    list the sanitizer's flags. Returns the builds that don't."""
    missing = []
    for name, dll in COMPILERS.items():
        for level in ("-O0", "-O3"):
            program = out / f"control-{name}{level}"
            command = ["dotnet", str(REPO / dll), "build", str(out / "probes" / f"{CONTROL}.cs"), "--sysroot", str(REPO / "src"), level,
                       "--asan", "-o", str(program)]
            try:
                built = subprocess.run(command, cwd=REPO, capture_output=True, text=True, timeout=600)
                if built.returncode != 0 or not program.exists():
                    print(f"control {name} {level} did not build:\n{built.stdout}{built.stderr}")
                    missing.append(f"{name} {level} (did not build)")
                    continue
                ran = subprocess.run([str(program)], env={**os.environ, "ASAN_OPTIONS": "help=1"}, capture_output=True, text=True, timeout=60)
            except (OSError, subprocess.TimeoutExpired) as error:
                missing.append(f"{name} {level} ({type(error).__name__})")
                continue
            if ran.returncode != 0 or "Available flags for AddressSanitizer" not in ran.stderr:
                missing.append(f"{name} {level}")
            program.unlink()
    return missing


def cmd_run(args):
    out = Path(args.out).resolve()
    cmd_generate(out / "probes")
    mine = [p for n, p in enumerate(PROBES) if n % args.shards == args.shard]
    (out / "oracles").mkdir(exist_ok=True)

    def one(p):
        command = [str(SCRIPT), "run", str(out / "probes" / f"{p['id']}.cs"), "--exec", "--profile", "soundness"]
        try:
            done = subprocess.run(command, cwd=REPO, env={**os.environ, "CONF_SKIP_BUILD": "1"}, capture_output=True, text=True, timeout=900)
            text, code = done.stdout + "\n" + done.stderr, done.returncode
        except subprocess.TimeoutExpired:
            text, code = "timeout", -1
        (out / "oracles" / f"{p['id']}.txt").write_text(text)
        result = parse(text) if code == 0 else None
        return {"id": p["id"], "group": p["group"], "expect": p["expect"], "problems": judge(p, result), "result": result}

    with concurrent.futures.ThreadPoolExecutor(args.jobs) as pool:
        results = []
        for r in pool.map(one, mine):
            results.append(r)
            print(f"{'ok  ' if not r['problems'] else 'FAIL'} {r['id']} [{r['expect']}] {' | '.join(r['problems'])}", flush=True)
    control = sanitizers(out)
    print(f"sanitizer control: {'ASan is in every build' if not control else 'NOT PROVEN on ' + ', '.join(control)}")
    data = {"shard": args.shard, "shards": args.shards, "commit": os.environ.get("GITHUB_SHA", ""), "attempt": common.run_attempt(),
            "control": control, "results": results}
    (out / f"shard-{args.shard}.json").write_text(json.dumps(data, indent=1) + "\n")
    return 1 if control or any(r["problems"] for r in results) else 0


def cmd_total(args):
    root = Path(args.dir)
    folder_out = common.output_folder(args.out, root)
    results, commits, attempts, unproven = {}, set(), {}, set()
    for path in sorted(root.glob("**/shard-*.json")):
        data = json.loads(path.read_text())
        commits.add(data["commit"])
        attempts[f"shard {data['shard']}"] = data.get("attempt", "")
        unproven.update(data.get("control", ["a shard without the control"]))
        for r in data["results"]:
            results[r["id"]] = r
    missing = [p["id"] for p in PROBES if p["id"] not in results]
    failed = [results[p["id"]] for p in PROBES if p["id"] in results and results[p["id"]]["problems"]]
    problems = []
    if len(PROBES) < MINIMUM:
        problems.append(f"only {len(PROBES)} probes, {MINIMUM} are required")
    if missing:
        problems.append(f"{len(missing)} probes have no result: {', '.join(missing[:20])}")
    if failed:
        problems.append(f"{len(failed)} probes are not as expected")
    if len(commits) > 1:
        problems.append("the shards ran on different commits")
    if unproven:
        problems.append("sanitizers not proven on: " + ", ".join(sorted(unproven)))
    problems += common.attempt_problems(attempts)
    out = [f"# Views of temporaries: {'FAIL' if problems else 'PASS'} (release commit {common.release_commit()})\n",
           f"{len(PROBES)} probes, each with a verdict from SPEC. Run commit {', '.join(sorted(commits)) or 'unknown'}.\n"]
    out += [f"* {p}" for p in problems]
    by_expect = Counter(p["expect"] for p in PROBES)
    good = Counter(p["expect"] for p in PROBES if p["id"] in results and not results[p["id"]]["problems"])
    out += ["\n| Expected | Probes | As expected |\n|---|---|---|"] + [f"| {e} | {n} | {good[e]} |" for e, n in sorted(by_expect.items())]
    out += ["\n| Context | Probes | As expected |\n|---|---|---|"]
    groups = Counter(p["group"] for p in PROBES)
    ok = Counter(p["group"] for p in PROBES if p["id"] in results and not results[p["id"]]["problems"])
    out += [f"| {g} | {n} | {ok[g]} |" for g, n in groups.items()]
    if failed:
        kinds = Counter(p.split(":")[0] for r in failed for p in r["problems"][:1])
        out.append("\nFailures by kind (first problem of each probe): " + ", ".join(f"{k} {n}" for k, n in kinds.most_common()))
        out.append("\n| Probe | Expected | Problems |\n|---|---|---|")
        for r in failed[:400]:
            text = "; ".join(r["problems"]).replace("|", "\\|")
            out.append(f"| {r['id']} | {r['expect']} | {text[:500]} |")
    warned = [r["id"] for r in results.values() if r["result"] and r["result"]["warnings"]]
    if warned:
        out.append(f"\nProbes with a C# warning: {', '.join(sorted(warned))}")
    text = "\n".join(out) + "\n"
    print(text)
    (folder_out / "total.md").write_text(text)
    return 1 if problems else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    sub.add_parser("list")
    sub.add_parser("generate").add_argument("--out", required=True)
    run = sub.add_parser("run")
    run.add_argument("--shard", type=int, required=True)
    run.add_argument("--shards", type=int, required=True)
    run.add_argument("--jobs", type=int, default=4)
    run.add_argument("--out", required=True)
    total = sub.add_parser("total")
    total.add_argument("--dir", required=True)
    total.add_argument("--out", default=".")
    args = parser.parse_args()
    if len({p["id"] for p in PROBES}) != len(PROBES):
        sys.exit("two probes have the same id")
    if args.command == "list":
        for p in PROBES:
            print(f"{p['id']}\t{p['expect']}")
    elif args.command == "generate":
        cmd_generate(args.out)
    elif args.command == "run":
        return cmd_run(args)
    else:
        return cmd_total(args)
    return 0


if __name__ == "__main__":
    sys.exit(main())
