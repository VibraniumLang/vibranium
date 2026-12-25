using System;
using System.Collections.Generic;
using System.Linq;

namespace Vibranium.Conformance;

/// <summary>
/// Flow families: a view parameter assigned again and then returned, held or passed on; variables bound by a loop
/// condition or a guard whose views reach the next pass; values moved out of every kind of borrowed place; owners
/// overwritten or left behind on every exit; every way to zero a value; and ordinary names that look like keywords.
/// </summary>
internal sealed partial class Gen
{
    private List<Stmt> PViewFlow(Inner inner)
    {
        var helpers = new List<string> { _r.Chance(0.5) ? RepointScenario(FamViolate()) : ConditionScenario(FamViolate()) };
        helpers.Add(MoveScenario(FamViolate()));
        return FamCall(inner, [.. helpers]);
    }

    private string RepointScenario(bool violate)
    {
        string view = _r.Chance(0.7) ? "ReadOnlySpan<int>" : "Span<int>";
        string from = view == "Span<int>" ? "AsSpan" : "AsReadOnlySpan";
        string Again(string s) => _r.Int(5) switch
        {
            0 => $"{s} = {s}[1..];",
            1 => $"{s} = {s}.Slice(1, {s}.Length - 1);",
            2 => $"do {{ {s} = {s}[1..]; }} while ({s}.Length > 1);",
            3 => $"{view} held = {s}; {s} = held[1..];",
            _ => $"if ({s}.Length > 2) {{ {s} = {s}[2..]; }} else {{ {s} = {s}[1..]; }}",
        };
        switch (violate ? _r.Int(4) : 4 + _r.Int(3))
        {
            case 0:
            {
                // elision ties the result of an instance method to `this`, never to the parameter
                string cls = Fresh("Cut");
                ActType($"public sealed class {cls}(int n) {{ public int N = n; public {view} Skip({view} s) {{ {Again("s")} return s; }} }}", "fam.view.return-elided");
                return FamFn("Rp", "int", "int p", $"var c = new {cls}(p); Vec<int> v = [p, 2, 3, 4]; {view} r = c.Skip(v.{from}()); return r.Length + c.N;");
            }
            case 1:
            {
                string pick = ActHelper("Pk", n => $"{view} {n}({view} a, {view} b) {{ {Again("a")} return a; }}", "[return: LifetimeOf(\"b\")]", "fam.view.return-other");
                return FamFn("Rp", "int", "int p", $"Vec<int> v = [p, 2, 3, 4]; Vec<int> w = [5, 6, 7]; {view} r = {pick}(v.{from}(), w.{from}()); return r.Length;");
            }
            case 2:
            {
                // the only borrowed input, so the result borrows the argument however the parameter was assigned
                string cut = FamFn("Ct", view, $"{view} s", $"{Again("s")} return s;");
                string mutate = _r.Pick(["v.Add(9);", "v.Clear();", "v.Reserve(9);", "v.Resize(9, 1);"]);
                return FamFn("Rp", "int", "int p", $"Vec<int> v = [p, 2, 3, 4]; {view} r = {cut}(v.{from}()); {mutate} return r.Length + r[0];", "fam.view.owner-mutated");
            }
            case 3:
            {
                // moved out and back, both arguments are still the caller's one view
                string two = FamFn("Tw", "int", "Span<int> a, Span<int> b", "a[0] = 9; return b[0];");
                string twice = FamFn("Mo", "int", "Span<int> a", $"Span<int> held = a; a = held; return {two}(a, a);", "fam.view.moved-back-overlap");
                return FamFn("Rp", "int", "int p", $"Vec<int> v = [p, 2, 3]; return {twice}(v.AsSpan());");
            }
            case 4:
            {
                string cls = Fresh("Cut");
                ActType($"public sealed class {cls}(int n) {{ public int N = n; [return: LifetimeOf(\"s\")] public {view} Skip({view} s) {{ {Again("s")} return s; }} }}", "fam.view.return-ok");
                return FamFn("Rp", "int", "int p", $"var c = new {cls}(p); Vec<int> v = [p, 2, 3, 4]; {view} r = c.Skip(v.{from}()); int s = r.Length + r[0] + c.N; v.Add(9); return s + v.Count;");
            }
            case 5:
            {
                string pick = ActHelper("Pk", n => $"{view} {n}({view} a, {view} b) {{ {Again("b")} a = b; return a; }}", "[return: LifetimeOf(\"b\")]", "fam.view.return-ok");
                return FamFn("Rp", "int", "int p", $"Vec<int> v = [p, 2, 3, 4]; Vec<int> w = [5, 6, 7, 8]; int s = 0; {{ {view} r = {pick}(v.{from}(), w.{from}()); s = r.Length + r[0]; }} v.Add(1); w.Add(2); return s + v.Count + w.Count;");
            }
            default:
            {
                string walk = FamFn("Wk", "int", $"{view} s", $"int t = 0; while (s.Length > 0) {{ t += s[0]; s = s[1..]; }} return t;");
                return FamFn("Rp", "int", "int p", $"Vec<int> v = [p, 2, 3, 4]; int s = {walk}(v.{from}()); v.Add(9); return s + {walk}(v.{from}());", "fam.view.return-ok");
            }
        }
    }

    private string ConditionScenario(bool violate)
    {
        string node = Fresh("Nd");
        ActType($"public sealed class {node}(Vec<int> items) {{ public Vec<int> Items = items; }}", "fam.view.type");
        string make = FamFn("Mk", $"Option<{node}>", "int i", $"if (i > 3) return None; return Some(new {node}([i, i + 1]));");
        string show = FamFn("Sw", "bool", "ReadOnlySpan<int> s", "WriteLine(s.Length > 0 ? s[0] : -1); return true;");
        // a violating condition lets the view outlive the payload it was taken from; a valid one uses it at once
        string keep = violate
            ? $"(s = n.Items.AsReadOnlySpan()).Length > {(_r.Chance(0.5) ? "0" : "9")}"
            : "n.Items.AsReadOnlySpan().Length > 0";
        string guardKeep = violate ? "(s = n.Items.AsReadOnlySpan()).Length > 9" : "n.Items.AsReadOnlySpan().Length > 9";
        string cond = $"{make}(i) is Some<{node}>(var n) && {show}(s) && {keep}";
        string body = _r.Int(5) switch
        {
            0 => $"do {{ i++; }} while ({cond});",
            1 => $"while ({cond} && i < 3) {{ i++; }}",
            2 => $"for (; {cond}; i++) {{ if (i > 2) {(_r.Chance(0.5) ? "break" : "continue")}; }}",
            3 => $"for (i = 1; i < 4; i++) {{ switch (i) {{ case var k when {make}(k) is Some<{node}>(var n) && {show}(s) && {guardKeep}: i = 9; break; default: break; }} }}",
            _ => $"for (i = 1; i < 4; i++) {{ int m = i switch {{ var k when {make}(k) is Some<{node}>(var n) && {show}(s) && {guardKeep} => 1, _ => 2 }}; i += m - m; }}",
        };
        return FamFn("Cd", "int", "int p", $"int i = 0; ReadOnlySpan<int> s = default; {body} return i + p;", violate ? "fam.view.condition-outlived" : "fam.view.condition-ok");
    }

    /// <summary>A non-Copy value taken by value out of a place that only lends it, or (valid) read or lent on.</summary>
    private string MoveScenario(bool violate)
    {
        string cls = Fresh("Mv");
        ActType($"public sealed class {cls}(int n) {{ public int N = n; }}", "fam.move.type");
        string hold = Fresh("Mh");
        ActType($"public sealed class {hold}({cls} o) {{ public {cls} Obj = o; }}", "fam.move.type");
        // made on first use: an unused local function is a C# warning
        string use = "";
        string look = "";
        string Use() => use.Length > 0 ? use : use = FamFn("Us", "int", $"{cls} c", "return c.N;");
        string Look() => look.Length > 0 ? look : look = FamFn("Lk", "int", $"in {cls} c", "return c.N;");
        string Take(string t) => !violate
            ? _r.Int(3) switch
            {
                0 => $"s += {t}.N;",
                1 => $"s += {Look()}(in {t});",
                _ => $"s += {Look()}({t});",
            }
            : _r.Int(5) switch
            {
                0 => $"s += {Use()}({t});",
                1 => $"var y = {t}; s += y.N;",
                2 => $"s += Some({t}).IsSome ? 1 : 0;",
                3 => $"var h2 = new {hold}({t}); s += h2.Obj.N;",
                _ => $"Option<{cls}> o2 = Some({t}); s += o2.IsSome ? 1 : 0;",
            };
        string tag = violate ? "fam.move.borrowed" : "fam.move.lent";
        switch (_r.Int(6))
        {
            case 0:
                return FamFn("Ms", "int", "int p", $"Option<{cls}> o = Some(new {cls}(p)); int s = 0; if (o is Some<{cls}>(var t)) {{ {Take("t")} }} return s;", tag);
            case 1:
                return FamFn("Ms", "int", "int p", $"Option<{cls}> o = Some(new {cls}(p)); int s = 0; switch (o) {{ case Some<{cls}>(var t): {{ {Take("t")} }} break; default: break; }} return s;", tag);
            case 2:
                return FamFn("Ms", "int", "int p", $"Option<{cls}> o = Some(new {cls}(p)); int s = 0; if (o.AsMut() is Some<{cls}>(var t)) {{ {Take("t")} }} return s;", tag);
            case 3:
            {
                string lend = FamFn("Ld", "int", $"in {hold} h", $"int s = 0; {Take("h.Obj")} return s;", tag);
                return FamFn("Ms", "int", "int p", $"var h = new {hold}(new {cls}(p)); return {lend}(in h);");
            }
            case 4:
            {
                string lend = FamFn("Ld", "int", $"in {cls} c", $"int s = 0; {Take("c")} return s;", tag);
                return FamFn("Ms", "int", "int p", $"var c = new {cls}(p); return {lend}(in c);");
            }
            default:
            {
                string self = Fresh("Me");
                ActType($"public sealed class {self}(int n) {{ public {cls} Obj = new {cls}(n); static int Use({cls} c) => c.N; static int Look(in {cls} c) => c.N; public int Go() {{ int s = 0; {(violate ? _r.Pick(["s += Use(Obj);", "var y = Obj; s += y.N;", "s += Use(this.Obj);"]) : _r.Pick(["s += Obj.N;", "s += Look(in Obj);"]))} return s; }} }}", tag);
                return FamFn("Ms", "int", "int p", $"var t = new {self}(p); return t.Go();");
            }
        }
    }

    // ───────────── owners overwritten or left on an exit: a missed drop shows as a leak ─────────────

    private string OwnerScenario()
    {
        string box = Fresh("Bx");
        ActType($"public sealed class {box}(Vec<int> items) {{ public Vec<int> Items = items; }}", "fam.drop.type");
        string hold = Fresh("Bh");
        ActType($"public sealed class {hold} {{ public {box} Obj = new {box}([1]); public Vec<int> Vals = [1]; public Option<{box}> Next = None; }}", "fam.drop.type");
        string wrap = Fresh("Bw");
        ActType($"public struct {wrap}(Vec<int> items) {{ public Vec<int> Items = items; }}", "fam.drop.type");
        string reset = "";
        string Reset() => reset.Length > 0 ? reset : reset = FamFn("Rs", "void", "ref Vec<int> x", "x = [6, 7];");
        var parts = new List<string> { $"var h = new {hold}(); var w = new {wrap}([1]); Vec<int> t = [p]; Option<{box}> o = None; int s = 0;" };
        int ops = _r.Range(3, 6);
        for (int k = 0; k < ops; k++)
        {
            string jump = _r.Pick(["continue", "break"]);
            parts.Add(_r.Int(12) switch
            {
                0 => $"h.Obj = new {box}([2, {L(k)}]); s += h.Obj.Items[0];",
                1 => "h.Vals = [3, p]; s += h.Vals[1];",
                2 => $"h.Next = Some(new {box}([4])); h.Next = Some(new {box}([5]));",
                3 => "h.Next = None;",
                4 => "w.Items = [8, p]; s += w.Items[1];",
                5 => "t = [9, p]; s += t[1];",
                6 => $"o = Some(new {box}([p])); o = Some(new {box}([p, 1]));",
                7 => $"{Reset()}(ref t); {Reset()}(ref h.Vals); s += t[0] + h.Vals[1];",
                8 => $"for (int i = 0; i < 3; i++) {{ Vec<int> a = [i]; var b = new {box}([i]); if (i == p) {jump}; s += a[0] + b.Items[0]; }}",
                9 => $"for (int i = 0; i < 3; i++) {{ Vec<int> a = [i]; switch (p) {{ case 1: {{ Vec<int> c = [i + 1]; s += c[0]; break; }} default: {{ s += 1; }} break; }} if (i == 1) {jump}; s += a[0]; }}",
                10 => $"{{ int i = 0; while (i < 3) {{ var b = new {box}([i]); i++; if (i == p) continue; s += b.Items[0]; }} }}",
                _ => $"for (int i = 0; i < 2; i++) {{ for (int j = 0; j < 2; j++) {{ Vec<int> a = [i, j]; if (j == p) {jump}; s += a[1]; }} h.Vals = [i]; }}",
            });
        }
        if (_r.Chance(0.3))
        {
            parts.Add($"if (p > 1) {{ Vec<int> early = [p]; return s + early[0]; }}");
        }
        parts.Add("return s;");
        return FamFn("Ow", "int", "int p", string.Join(" ", parts), "fam.drop.owner");
    }

    // ───────────── receiver and argument kinds in one call ─────────────

    /// <summary>A method on a class or struct given a borrow of the receiver's own field.</summary>
    private string FieldArgumentOverlap(bool violate)
    {
        bool isClass = _r.Chance(0.6);
        string t = Fresh(isClass ? "Fr" : "Fs");
        (string Param, string Arg, bool Exclusive, string Body)[] args =
        [
            ("ref int a", "ref t.N", true, "a += 1; return a;"),
            ("in int a", "in t.N", false, "return a;"),
            ("Span<int> a", "t.Items.AsSpan()", true, "a[0] = 9; return a[0];"),
            ("ReadOnlySpan<int> a", "t.Items.AsReadOnlySpan()", false, "return a[0];"),
            ("ref Vec<int> a", "ref t.Items", true, "a.Add(1); return a.Count;"),
            ("in Vec<int> a", "in t.Items", false, "return a.Count;"),
        ];
        var arg = _r.Pick(args);
        // exclusive receiver: a [Mut] class method or a method of a struct that is not readonly
        bool receiver = violate ? !arg.Exclusive || _r.Chance(0.5) : false;
        if (!violate)
        {
            arg = _r.Pick(args.Where(x => !x.Exclusive).ToArray());
        }
        string mark = isClass ? (receiver ? "[Mut] public" : "public") : (receiver ? "public" : "public readonly");
        ActType($"public {(isClass ? "sealed class" : "struct")} {t}(int n) {{ public int N = n; public Vec<int> Items = [n, 2]; {mark} int Go({arg.Param}) {{ {arg.Body} }} }}", "fam.overlap.type");
        return FamFn("Ov", "int", "int p", $"var t = new {t}(p); int s = t.Go({arg.Arg}); return s + t.N + t.Items.Count;", violate ? "fam.overlap.receiver-field" : "fam.overlap.shared");
    }

    // ───────────── zeroed values and names that look like keywords ─────────────

    private List<Stmt> PNames(Inner inner)
    {
        var helpers = new List<string> { ZeroScenario(FamViolate()), KeywordScenario() };
        return FamCall(inner, [.. helpers]);
    }

    private string ZeroScenario(bool violate)
    {
        string cls = Fresh("Zc");
        ActType($"public sealed class {cls}(int n) {{ public int N = n; }}", "fam.zero.type");
        string plain = Fresh("Zp");
        ActType($"public struct {plain} {{ public int A; public long B; }}", "fam.zero.type");
        if (!violate)
        {
            return FamFn("Ze", "int", "int p",
                $"int a = default; {plain} q = new {plain}(); {plain} r = default; var u = default({plain}); Option<{cls}> o = default; ReadOnlySpan<int> e = default; bool b = default(bool); return a + q.A + r.A + u.A + (o.IsSome ? 1 : 0) + e.Length + (b ? 1 : 0) + p;",
                "fam.zero.valid");
        }
        string held = _r.Pick(["string", "string", cls, "Vec<int>", "Result<int, int>"]);
        string wrap = Fresh("Zw");
        string body;
        switch (_r.Int(6))
        {
            case 0:
                body = $"{held} x = default; _ = x; return p;";
                break;
            case 1:
                body = $"var x = default({held}); _ = x; return p;";
                break;
            case 2:
                ActType($"public struct {wrap} {{ public int A; public {held} H; }}", "fam.zero.type");
                body = $"var x = new {wrap}(); return x.A + p;";
                break;
            case 3:
                ActType($"public struct {wrap} {{ public int A; public {held} H; }}", "fam.zero.type");
                body = _r.Chance(0.5) ? $"{wrap} x = default; return x.A + p;" : $"var x = default({wrap}); return x.A + p;";
                break;
            case 4:
                // a field no constructor assigns
                ActType($"public sealed class {wrap} {{ public int A; public {held} H; public {wrap}(int a) {{ A = a; }} }}", "fam.zero.unassigned");
                body = $"var x = new {wrap}(p); return x.A;";
                break;
            default:
                ActType($"public struct {wrap} {{ public int A; public {held} H; public {wrap}(int a) {{ A = a; }} }}", "fam.zero.unassigned");
                body = $"var x = new {wrap}(p); return x.A;";
                break;
        }
        return FamFn("Ze", "int", "int p", body, "fam.zero.invalid");
    }

    private string KeywordScenario()
    {
        if (_r.Chance(0.06))
        {
            // in an accessor `field` is the compiler's own backing field, which is an auto-property (cut)
            string auto = Fresh("Kf");
            ActType($"public struct {auto} {{ public int P {{ get {{ return field; }} set {{ field = value * 2; }} }} }}", "fam.names.field-keyword");
            return FamFn("Kn", "int", "int p", $"var f = new {auto}(); f.P = p; return f.P;");
        }
        var names = new List<string>
        {
            "field", "value", "var", "nameof", "yield", "record", "union", "with", "when", "or", "not", "and", "closed", "extension", "scoped", "file",
            "required", "init", "get", "set", "add", "remove", "global", "dynamic", "partial", "async", "await", "from", "select", "where", "args", "managed", "unmanaged", "notnull",
        };
        _r.Shuffle(names);
        string a = names[0];
        string b = names[1];
        string c = names[2];
        string cls = Fresh("Kw");
        // inside a setter `value` is the assigned value, so a member of that name is reached through `this`
        ActType($"public sealed class {cls} {{ public int {a} = 3; public int {b}() => this.{a} + 1; public int P {{ get {{ return this.{a}; }} [Mut] set {{ this.{a} = value + 1; }} }} }}", "fam.names.keyword");
        var parts = new List<string> { $"var t = new {cls}(); int {c} = p + 1; t.P = {c}; int s = t.{a} + t.{b}() + t.P + {c}; {c} += 2; s += {c};" };
        if (_r.Chance(0.5))
        {
            string pass = FamFn("Kp", "int", $"int {a}, int {b}", $"return {a} * 10 + {b};");
            parts.Add($"s += {pass}(s, {c});");
        }
        parts.Add("return s;");
        return FamFn("Kn", "int", "int p", string.Join(" ", parts), "fam.names.ordinary");
    }
}
