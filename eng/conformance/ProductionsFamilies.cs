using System;
using System.Collections.Generic;
using System.Linq;

namespace Vibranium.Conformance;

/// <summary>
/// Default anchors that cover whole families of shapes rather than single programs: Vec growth from every start state,
/// indexes and slices at and around the length, pairs of overlapping argument borrows, every kind of write through every
/// kind of shared place, and every kind of linear resource on every exit path. Each scenario is a helper function called
/// from the enclosing body. A scenario that SPEC rejects carries a <c>vib-reject</c> tag, and a program holds at most one
/// of them: with two of the same ID, a compiler that misses one still reports that ID.
/// </summary>
internal sealed partial class Gen
{
    public static bool IsFamily(Anchor a) => a is >= Anchor.Growth and <= Anchor.Names;

    private bool _famViolated;
    private bool _wantsAsan;

    private bool FamViolate()
    {
        if (_famViolated || !_r.Chance(0.45))
        {
            return false;
        }
        _famViolated = true;
        return true;
    }

    private string FamFn(string prefix, string ret, string pars, string body, params string[] tags) =>
        ActHelper(prefix, n => ret + " " + n + "(" + pars + ") { " + body + " }", "", tags);

    private string FamArg()
    {
        var v = ReadableV(x => x.Type == Ty.Int && x.Kind is not (VK.Const or VK.EnumMember)).Select(x => x.Access).FirstOrDefault();
        return v is null || _r.Chance(0.5) ? L(_r.Range(0, 4)) : v;
    }

    private List<Stmt> FamCall(Inner inner, params string[] helpers)
    {
        var own = new List<Stmt>();
        foreach (var h in helpers)
        {
            own.Add(UseInt($"{h}({FamArg()})"));
        }
        return WithInner(inner, own);
    }

    // ───────────── growth: from empty, at capacity, after shrinking, by several elements ─────────────

    private sealed record FamElem(string Type, Func<string, string> Make, Func<string, string> Read);

    private FamElem FamElement()
    {
        switch (_r.Weighted((45, "int"), (20, "long"), (10, "byte"), (25, "struct")))
        {
            case "long":
                return new("long", e => $"(long)({e})", x => $"(int){x}");
            case "byte":
                return new("byte", e => $"(byte)({e})", x => x);
            case "struct":
            {
                string t = Fresh("Big");
                ActType($"public struct {t}(long a, long b) {{ public long A = a; public long B = b; public long C = a + b; public long D = a - b; }}", "fam.growth.struct");
                return new(t, e => $"new {t}({e}, 1)", x => $"(int)({x}.A + {x}.C - {x}.D)");
            }
            default:
                return new("int", e => e, x => x);
        }
    }

    private List<Stmt> PGrowth(Inner inner)
    {
        // a short allocation is silent without a sanitizer
        _wantsAsan = true;
        string grown = GrowthScenario();
        return FamCall(inner, grown, OwnerScenario());
    }

    private string GrowthScenario()
    {
        var e = FamElement();
        string vt = "Vec<" + e.Type + ">";
        string owner = _r.Weighted((40, "local"), (20, "field"), (15, "ref"), (10, "method"), (8, "loop"), (7, "option"));
        string start = _r.Weighted((18, "collection"), (14, "ctor"), (10, "ctor0"), (18, "capacity"), (20, "literal"), (10, "cleared"), (10, "truncated"));
        int cap = _r.Range(1, 4);
        string lit = "[" + string.Join(", ", Enumerable.Range(1, _r.Range(1, 5)).Select(k => e.Make(L(k)))) + "]";
        string init = start switch
        {
            "collection" => "[]",
            "ctor" => $"new {vt}()",
            "ctor0" => $"new {vt}(0)",
            "capacity" => $"new {vt}({L(cap)})",
            _ => lit,
        };
        string tag = start is "capacity" or "literal" ? "fam.growth.full" : start is "cleared" or "truncated" ? "fam.growth.cleared" : "fam.growth.empty";
        string x = owner switch { "field" or "method" => "h.Items", "ref" => "g", _ => "v" };
        string start0 = owner == "ref" ? "v" : x;
        string pre = start switch
        {
            "capacity" => string.Concat(Enumerable.Range(1, cap).Select(k => $"{start0}.Add({e.Make(L(k))}); ")),
            "cleared" => start0 + ".Clear(); ",
            "truncated" => start0 + ".Truncate(0); ",
            _ => "",
        };
        Func<string, string> put = owner == "method" ? v => $"h.Put({v});" : v => $"{x}.Add({v});";
        var ops = new List<string>();
        int n = _r.Range(1, 3);
        for (int k = 0; k < n; k++)
        {
            string val = e.Make("p + " + L(k));
            int many = _r.Pick([1, 4, 5, 8, 9, 17]);
            ops.Add(_r.Weighted((30, "add"), (12, "push"), (10, "plus"), (18, "loop"), (10, "resize"), (10, "extend"), (6, "reserve"), (4, "self")) switch
            {
                "push" => $"{x}.Push({val});",
                "plus" => $"{x} += {val};",
                "loop" => $"for (int i = 0; i < {L(many)}; i++) {put(e.Make("p + i"))}",
                "resize" => $"{x}.Resize({x}.Count + {L(many)}, {val});",
                "extend" => $"{x}.Extend([{string.Join(", ", Enumerable.Range(0, _r.Range(1, 5)).Select(j => e.Make("p + " + L(j))))}]);",
                "reserve" => $"{x}.Reserve({L(many)}); {put(val)}",
                "self" => put(e.Make(x + ".Count")),
                _ => put(val),
            });
        }
        string grow = string.Join(" ", ops);
        string read = owner is "field" or "method" ? "h.Items" : "v";
        string sum = $"int s = {read}.Count * 1000 + ({read}.Capacity >= {read}.Count ? 0 : 7); for (int i = 0; i < {read}.Count; i++) s += {e.Read(read + "[i]")}; return s;";
        string body;
        switch (owner)
        {
            case "field":
            case "method":
            {
                string h = Fresh("Own");
                ActType($"public sealed class {h} {{ public {vt} Items = {init}; [Mut] public void Put({e.Type} x) {{ Items.Add(x); }} }}", "fam.growth.owner");
                body = $"var h = new {h}(); {pre}{grow} {sum}";
                break;
            }
            case "ref":
            {
                string g = FamFn("Grow", "void", $"ref {vt} g, int p", grow);
                body = $"{vt} v = {init}; {pre}{g}(ref v, p); {sum}";
                break;
            }
            case "loop":
                body = $"int s = 0; for (int j = 0; j < 3; j++) {{ {vt} v = {init}; {pre}{grow} s += v.Count; foreach (var q in v) s += {e.Read("q")}; }} return s;";
                break;
            case "option":
                body = $"{vt} v0 = {init}; {pre.Replace("v.", "v0.", StringComparison.Ordinal)}Option<{vt}> o = Some(v0); ref var v = ref o.UnwrapMut(); {grow} {sum}";
                break;
            default:
                body = $"{vt} v = {init}; {pre}{grow} {sum}";
                break;
        }
        return FamFn("Gr", "int", "int p", body, tag);
    }

    // ───────────── bounds: at the length, one below, one above and negative ─────────────

    private List<Stmt> PBounds(Inner inner) => FamCall(inner, BoundsScenario());

    private string BoundsScenario()
    {
        string kind = _r.Weighted((14, "vec"), (7, "field"), (7, "in"), (7, "param"), (10, "span"), (5, "span-lit"), (8, "ros"), (5, "u8"),
            (10, "slice"), (6, "rslice"), (6, "subspan"), (10, "proj"), (8, "shrunk"), (5, "reserved"));
        int n = _r.Range(2, 4);
        string Elems(int count) => "[" + string.Join(", ", Enumerable.Range(0, count).Select(k => "p + " + L(k))) + "]";
        string decl = "Vec<int> v = " + Elems(n) + "; ";
        string x = "v";
        string len = "v.Count";
        string member = "";
        bool writable = true;
        bool isVec = false;
        bool slices = true;
        switch (kind)
        {
            case "field":
            {
                string h = Fresh("Own");
                ActType($"public sealed class {h} {{ public Vec<int> Items = [{string.Join(", ", Enumerable.Range(1, n).Select(k => L(k)))}]; }}", "fam.bounds.in-range");
                decl = $"var h = new {h}(); ";
                x = "h.Items";
                len = "h.Items.Count";
                isVec = true;
                break;
            }
            case "in":
                x = "g";
                len = "g.Count";
                writable = false;
                slices = false;
                break;
            case "param":
                x = "g";
                len = "g.Length";
                break;
            case "span":
                decl += "Span<int> w = v.AsSpan(); ";
                x = "w";
                len = "w.Length";
                break;
            case "span-lit":
                decl = "Span<int> w = " + Elems(n) + "; ";
                x = "w";
                len = "w.Length";
                break;
            case "ros":
                decl += "ReadOnlySpan<int> w = v.AsReadOnlySpan(); ";
                x = "w";
                len = "w.Length";
                writable = false;
                break;
            case "u8":
                decl = "ReadOnlySpan<byte> w = \"" + "abcd"[..n] + "\"u8; ";
                x = "w";
                len = "w.Length";
                writable = false;
                break;
            case "slice":
                decl = "Vec<int> v = " + Elems(n + 2) + "; Span<int> w = " + (_r.Chance(0.5) ? $"v.Slice(1, {L(n)}); " : $"v[1..{L(n + 1)}]; ");
                x = "w";
                len = "w.Length";
                break;
            case "rslice":
                decl = "Vec<int> v = " + Elems(n + 2) + $"; ReadOnlySpan<int> w = v.ReadOnlySlice(1, {L(n)}); ";
                x = "w";
                len = "w.Length";
                writable = false;
                break;
            case "subspan":
                decl = "Vec<int> v = " + Elems(n + 2) + $"; Span<int> a = v.AsSpan(); Span<int> w = a.Slice(1, {L(n)}); ";
                x = "w";
                len = "w.Length";
                break;
            case "proj":
            {
                string t = Fresh("Pt");
                ActType($"public struct {t}(int a, int b) {{ public int A = a; public int B = b; }}", "fam.bounds.in-range");
                decl = $"Vec<{t}> v = [{string.Join(", ", Enumerable.Range(0, n).Select(k => $"new {t}(p, {L(k)})"))}]; ";
                if (_r.Chance(0.5))
                {
                    decl += $"Span<{t}> w = v.AsSpan(); ";
                    x = "w";
                    len = "w.Length";
                }
                member = _r.Chance(0.5) ? ".A" : ".B";
                slices = false;
                break;
            }
            case "shrunk":
                // the slot past the length still holds the old element
                decl = "Vec<int> v = " + Elems(n + 1) + "; " + _r.Pick(["_ = v.Pop(); ", "v.Truncate(v.Count - 1); ", "v.Clear(); v.Add(p); v.Add(p); ", "v.Resize(v.Count - 1, 0); "]);
                isVec = true;
                break;
            case "reserved":
                decl = "var v = new Vec<int>(8); " + string.Concat(Enumerable.Range(0, n).Select(k => $"v.Add(p + {L(k)}); "));
                isVec = true;
                break;
            default:
                isVec = true;
                break;
        }
        string bump = "";
        string set = "";
        string get = "";
        string Touch(string ix)
        {
            string at = x + "[" + ix + "]" + member;
            switch (writable ? _r.Int(6) : (kind == "u8" ? 0 : _r.Int(2)))
            {
                case 0:
                    return $"s += {at};";
                case 1 when !writable:
                    get = get.Length > 0 ? get : FamFn("Get", "int", "in int a", "return a;");
                    return $"s += {get}(in {at});";
                case 1:
                    return $"{at} = 7;";
                case 2:
                    return $"{at} += 2;";
                case 3:
                    return $"{{ ref var r = ref {at}; r += 3; }}";
                case 4:
                    bump = bump.Length > 0 ? bump : FamFn("Bump", "void", "ref int a", "a += 1;");
                    return $"{bump}(ref {at});";
                default:
                    set = set.Length > 0 ? set : FamFn("Set", "void", "out int a", "a = 9;");
                    return $"{set}(out {at});";
            }
        }
        var parts = new List<string> { "int s = 0;" };
        var tags = new List<string> { "fam.bounds.in-range" };
        int good = _r.Range(1, 3);
        for (int k = 0; k < good; k++)
        {
            parts.Add(Touch(_r.Weighted((40, len + " - 1"), (20, "0"), (20, "^1"), (20, "^" + len))));
        }
        parts.Add($"int n = {len};");
        if (slices && _r.Chance(0.4))
        {
            string ok = _r.Pick([$"{x}.Slice(n, 0)", $"{x}.Slice(0, n)", $"{x}[n..]", $"{x}[..n]", $"{x}.Slice(1, n - 1)", $"{x}.Slice(0, n)"]);
            // only spans have the one-argument form and IsEmpty
            if (x != "v" && x != "h.Items")
            {
                parts.Add($"s += {x}.Slice(n).Length + ({x}.Slice(n - 1).IsEmpty ? 1 : 0);");
            }
            parts.Add($"s += {ok}.Length;");
        }
        parts.Add($"for (int i = 0; i < n; i++) s += {x}[i]{member};");
        if (_r.Chance(0.55))
        {
            parts.Add("WriteLine(s);");
            string bad = _r.Weighted((70, "index"), (slices ? 20 : 0, "slice"), (isVec ? 10 : 0, "len"));
            if (bad == "index")
            {
                tags.Add("fam.bounds.index-oob");
                parts.Add(Touch(_r.Weighted((45, "n"), (15, "n + 1"), (20, "n - n - 1"), (10, "^0"), (10, "^(n + 1)"))));
            }
            else if (bad == "slice")
            {
                tags.Add("fam.bounds.slice-oob");
                parts.Add("s += " + x + _r.Pick([".Slice(0, n + 1)", ".Slice(n + 1, 0)", ".Slice(1, n)", "[..(n + 1)]", "[(n + 1)..]", ".Slice(0, n - n - 1)", "[n..].Slice(1, 0)"]) + ".Length;");
            }
            else
            {
                tags.Add("fam.bounds.len-oob");
                parts.Add(_r.Pick([$"{x}.Truncate(n + 1);", $"{x}.Truncate(n - n - 1);", $"{x}.Resize(n - n - 1, 0);", "var z = new Vec<int>(n - n - 1); s += z.Count;"]));
            }
        }
        parts.Add("return s;");
        string body = string.Join(" ", parts);
        string[] t2 = [.. tags];
        if (kind == "in")
        {
            string g = FamFn("Bd", "int", "in Vec<int> g, int p", body, t2);
            return FamFn("Bd", "int", "int p", decl + $"return {g}(in v, p);");
        }
        if (kind == "param")
        {
            string g = FamFn("Bd", "int", "Span<int> g, int p", body, t2);
            return FamFn("Bd", "int", "int p", decl + $"return {g}(v.AsSpan(), p);");
        }
        return FamFn("Bd", "int", "int p", decl + body, t2);
    }

    // ───────────── overlap: every pair of argument borrows of one root ─────────────

    private sealed record FamBorrow(string Param, string Arg, bool Exclusive, string Read, string Write);

    private static FamBorrow Excl(string param, string arg, string read = "#", string write = "") => new(param, arg, true, read, write);

    private static FamBorrow Shared(string param, string arg, string read = "#") => new(param, arg, false, read, "");

    private List<Stmt> POverlap(Inner inner)
    {
        string borrows = OverlapScenario(FamViolate());
        return FamCall(inner, borrows, FieldArgumentOverlap(FamViolate()));
    }

    private string OverlapScenario(bool violate)
    {
        string root = _r.Pick(["int", "vec", "span", "option", "struct", "class-recv", "struct-recv"]);
        bool both = _r.Chance(0.3);
        if (root is "class-recv" or "struct-recv")
        {
            return ReceiverOverlap(root == "class-recv", violate, both);
        }
        string decl;
        string tail;
        FamBorrow[] all;
        switch (root)
        {
            case "int":
                decl = "int x = p;";
                tail = "x";
                all =
                [
                    Excl("ref int", "ref x", "#", "# += 1;"), Excl("out int", "out x", "#", "# = 5;"),
                    Shared("in int", "in x"), Shared("in int", "x"),
                ];
                break;
            case "vec":
                decl = "Vec<int> v = [p, 2, 3];";
                tail = "v.Count";
                all =
                [
                    Excl("ref Vec<int>", "ref v", "#.Count", "#.Add(1);"), Excl("Span<int>", "v.AsSpan()", "#.Length", "#[0] = 9;"), Excl("ref int", "ref v[0]", "#", "# += 1;"),
                    Shared("in Vec<int>", "in v", "#.Count"), Shared("in Vec<int>", "v", "#[0]"), Shared("ReadOnlySpan<int>", "v.AsReadOnlySpan()", "#.Length"), Shared("in int", "in v[0]"),
                ];
                break;
            case "span":
                decl = "Vec<int> v = [p, 2, 3]; Span<int> g = v.AsSpan();";
                tail = "g.Length";
                all =
                [
                    Excl("Span<int>", "g", "#[0]", "#[0] = 9;"), Excl("ref int", "ref g[0]", "#", "# += 1;"),
                    Shared("ReadOnlySpan<int>", "g", "#[0]"), Shared("in int", "in g[0]"),
                ];
                break;
            case "option":
            {
                string c = Fresh("Cell");
                ActType($"public sealed class {c}(int v) {{ public int V = v; }}", "fam.overlap.type");
                decl = $"Option<{c}> o = Some(new {c}(p));";
                tail = "(o.IsSome ? 1 : 0)";
                all =
                [
                    Excl($"OptionMut<{c}>", "o.AsMut()", "(#.IsSome ? 1 : 0)"), Excl($"ref Option<{c}>", "ref o", "(#.IsSome ? 2 : 0)"),
                    Shared($"OptionRef<{c}>", "o.AsRef()", "(#.IsSome ? 1 : 0)"), Shared($"in Option<{c}>", "in o", "(#.IsSome ? 1 : 0)"),
                ];
                break;
            }
            default:
            {
                string t = Fresh("St");
                ActType($"public struct {t}(int n) {{ public int N = n; }}", "fam.overlap.type");
                decl = $"var t = new {t}(p);";
                tail = "t.N";
                all =
                [
                    Excl($"ref {t}", "ref t", "#.N", "#.N += 1;"), Excl("ref int", "ref t.N", "#", "# += 1;"),
                    Shared($"in {t}", "in t", "#.N"), Shared("in int", "in t.N"),
                ];
                break;
            }
        }
        var excl = all.Where(b => b.Exclusive).ToArray();
        var shared = all.Where(b => !b.Exclusive).ToArray();
        FamBorrow one;
        FamBorrow two;
        string tag;
        if (violate)
        {
            one = _r.Pick(excl);
            two = both ? _r.Pick(excl) : _r.Pick(shared);
            if (_r.Chance(0.5))
            {
                (one, two) = (two, one);
            }
            tag = both ? "fam.overlap.excl-excl" : "fam.overlap.excl-shared";
        }
        else if (_r.Chance(0.6))
        {
            one = _r.Pick(shared);
            two = _r.Pick(shared);
            tag = "fam.overlap.shared";
        }
        else
        {
            // an exclusive borrow of this root next to a borrow of another variable
            one = _r.Pick(excl);
            two = _r.Chance(0.5) ? Shared("in int", "in y") : Excl("ref int", "ref y", "#", "# += 2;");
            decl += " int y = p + 1;";
            tag = "fam.overlap.disjoint";
        }
        string pars = one.Param + " a, " + two.Param + " b";
        string writes = (one.Write.Length > 0 ? one.Write.Replace("#", "a", StringComparison.Ordinal) + " " : "")
            + (two.Write.Length > 0 ? two.Write.Replace("#", "b", StringComparison.Ordinal) + " " : "");
        string value = one.Read.Replace("#", "a", StringComparison.Ordinal) + " * 10 + " + two.Read.Replace("#", "b", StringComparison.Ordinal);
        string args = one.Arg + ", " + two.Arg;
        string call;
        if (_r.Chance(0.2))
        {
            string k = Fresh("Pr");
            ActType($"public sealed class {k} {{ public int S; public {k}({pars}) {{ {writes}S = {value}; }} }}", "fam.overlap.type");
            call = $"var made = new {k}({args}); int s = made.S;";
        }
        else
        {
            string f = FamFn("Pair", "int", pars, writes + "return " + value + ";");
            call = $"int s = {f}({args});";
        }
        return FamFn("Ov", "int", "int p", $"{decl} {call} return s * 10 + {tail};", tag);
    }

    private string ReceiverOverlap(bool isClass, bool violate, bool both)
    {
        string t = Fresh(isClass ? "Cl" : "St");
        string mut = isClass ? "[Mut] public" : "public";
        string ro = isClass ? "public" : "public readonly";
        ActType($"public {(isClass ? "sealed class" : "struct")} {t}(int n) {{ public int N = n; {mut} void Mi(in {t} o) {{ N += o.N; }} {mut} void Mr(ref {t} o) {{ N += o.N; }} {ro} int Ri(in {t} o) => N + o.N; {ro} int Rr(ref {t} o) => N + o.N; }}", "fam.overlap.type");
        // (receiver, parameter): Mi exclusive/shared, Mr exclusive/exclusive, Ri shared/shared, Rr shared/exclusive
        string method = !violate ? "Ri" : both ? "Mr" : _r.Pick(["Mi", "Rr"]);
        string tag = !violate ? "fam.overlap.shared" : both ? "fam.overlap.excl-excl" : "fam.overlap.excl-shared";
        string arg = method is "Mr" or "Rr" ? "ref t" : _r.Pick(["in t", "t"]);
        string call = method.StartsWith('M') ? $"t.{method}({arg}); int s = t.N;" : $"int s = t.{method}({arg});";
        return FamFn("Ov", "int", "int p", $"var t = new {t}(p); {call} return s * 10 + t.N;", tag);
    }

    // ───────────── shared places: every kind of write through every kind of shared or writable place ─────────────

    private List<Stmt> PSharedWrite(Inner inner) => FamCall(inner, SharedWriteScenario(FamViolate()));

    /// <summary>Top-level helpers are invisible inside types: a type whose body writes declares these itself.</summary>
    private const string RefHelpers = "static void Inc(ref int a) { a += 1; } static void Set(out int a) { a = 6; }";

    /// <summary>One write to the class object <paramref name="t"/> (fields N and Items, method Bump).</summary>
    private string ClassWrite(string t, bool inType)
    {
        switch (_r.Int(15))
        {
            case 0:
                return $"{t}.Bump();";
            case 1:
                return $"{t}.N = 5;";
            case 2:
                return $"{t}.N += 2;";
            case 3:
                return $"{t}.N++;";
            case 4:
                return $"{t}.Items.Add(3);";
            case 5:
                return $"{t}.Items[0] = 9;";
            case 6:
                return $"{t}.Items[0] += 1;";
            case 7:
                return $"{{ ref var r = ref {t}.N; r = 3; }}";
            case 8:
                return (inType ? "Inc" : FamFn("Inc", "void", "ref int a", "a += 1;")) + $"(ref {t}.N);";
            case 9:
                return (inType ? "Set" : FamFn("Set", "void", "out int a", "a = 6;")) + $"(out {t}.N);";
            case 10:
                return $"foreach (ref var e in {t}.Items) e += 1;";
            case 11:
                return $"{t}.Items.Clear();";
            case 12:
                return $"{{ Span<int> g = {t}.Items.AsSpan(); g[0] = 4; }}";
            case 13:
                return $"{t}.Items.Resize(4, 1);";
            default:
                return $"{{ ref var r = ref {t}.Items[0]; r = 8; }}";
        }
    }

    /// <summary>One write to the Vec <paramref name="v"/> that C# accepts on a readonly variable too.</summary>
    private string VecWrite(string v, bool inType) => _r.Int(9) switch
    {
        0 => $"{v}.Add(3);",
        1 => $"{v}.Push(3);",
        2 => $"{v}[0] = 9;",
        3 => $"{v}[0] += 1;",
        4 => $"foreach (ref var e in {v}) e += 1;",
        5 => $"{v}.Clear();",
        6 => $"{v}.Resize(4, 1);",
        7 => $"{v}[^1] = 2;",
        _ => (inType ? "Inc" : FamFn("Inc", "void", "ref int a", "a += 1;")) + $"(ref {v}[0]);",
    };

    private string SharedWriteScenario(bool violate)
    {
        string place = violate
            ? _r.Weighted((18, "class"), (8, "holder"), (11, "struct"), (9, "vec"), (7, "readonly-field"), (9, "this"), (7, "pattern"), (6, "pattern-vec"), (25, "cursor"))
            : _r.Weighted((20, "class"), (10, "holder"), (20, "struct"), (20, "vec"), (10, "this"), (20, "cursor"));
        string c = Fresh("Obj");
        const string Members = "public int N = n; public Vec<int> Items = [n, 2]; [Mut] public void Bump() { N += 1; }";
        ActType($"public sealed class {c}(int n) {{ {Members} }}", "fam.shared.type");
        string Sum(string t) => $"int s = {t}.N * 100 + {t}.Items.Count * 10; foreach (var e in {t}.Items) s += e; return s;";
        string how = violate ? "in" : "ref";
        switch (place)
        {
            case "class":
            {
                string m = FamFn("Wr", "void", $"{how} {c} t", ClassWrite("t", false), violate ? "fam.shared.in" : "fam.shared.writable");
                return FamFn("Sh", "int", "int p", $"var t = new {c}(p); {m}({how} t); {Sum("t")}");
            }
            case "holder":
            {
                string h = Fresh("Hold");
                ActType($"public sealed class {h}({c} o) {{ public {c} Obj = o; }}", "fam.shared.type");
                string m = FamFn("Wr", "void", $"{how} {h} h", ClassWrite("h.Obj", false), violate ? "fam.shared.in" : "fam.shared.writable");
                return FamFn("Sh", "int", "int p", $"var h = new {h}(new {c}(p)); {m}({how} h); {Sum("h.Obj")}");
            }
            case "struct":
            {
                string w = Fresh("Wrap");
                ActType($"public struct {w}({c} o, Vec<int> items) {{ public {c} Obj = o; public Vec<int> Items = items; }}", "fam.shared.type");
                bool obj = _r.Chance(0.6);
                string m = FamFn("Wr", "void", $"{how} {w} w", obj ? ClassWrite("w.Obj", false) : VecWrite("w.Items", false), violate ? "fam.shared.in" : "fam.shared.writable");
                return FamFn("Sh", "int", "int p", $"var w = new {w}(new {c}(p), [p, 2]); {m}({how} w); int s = w.Obj.N * 100 + w.Items.Count * 10 + w.Obj.Items.Count; foreach (var e in w.Items) s += e; return s;");
            }
            case "vec":
            {
                string m = FamFn("Wr", "void", $"{how} Vec<int> v", VecWrite("v", false), violate ? "fam.shared.in" : "fam.shared.writable");
                return FamFn("Sh", "int", "int p", $"Vec<int> v = [p, 2]; {m}({how} v); int s = v.Count * 100; foreach (var e in v) s += e; return s;");
            }
            case "readonly-field":
            {
                string h = Fresh("Ro");
                ActType($"public sealed class {h} {{ public readonly Vec<int> Items = [1, 2]; [Mut] public void Go() {{ {VecWrite("Items", true)} }} {RefHelpers} }}", "fam.shared.readonly-field");
                return FamFn("Sh", "int", "int p", $"var h = new {h}(); h.Go(); int s = h.Items.Count * 100 + p; foreach (var e in h.Items) s += e; return s;");
            }
            case "this":
            {
                string u = Fresh("Self");
                string target = _r.Chance(0.6) ? "this" : "Obj";
                string mark = violate ? "public" : "[Mut] public";
                ActType($"public sealed class {u}(int n) {{ {Members} public {c} Obj = new {c}(n); {mark} void Go() {{ {ClassWrite(target, true)} }} {RefHelpers} }}", violate ? "fam.shared.this" : "fam.shared.writable");
                return FamFn("Sh", "int", "int p", $"var t = new {u}(p); t.Go(); int u = t.Obj.N * 1000 + t.Obj.Items.Count; {Sum("t").Replace("return s;", "return s + u;", StringComparison.Ordinal)}");
            }
            case "pattern":
            {
                string write = _r.Chance(0.15) ? $"t = new {c}(3);" : ClassWrite("t", false);
                string use = _r.Chance(0.6)
                    ? $"if (o is Some<{c}>(var t)) {{ {write} s += t.N; }}"
                    : $"switch (o) {{ case Some<{c}>(var t): {{ {write} s += t.N; }} break; default: break; }}";
                return FamFn("Sh", "int", "int p", $"Option<{c}> o = Some(new {c}(p)); int s = 0; {use} return s;", "fam.shared.pattern");
            }
            case "pattern-vec":
            {
                string write = _r.Chance(0.2) ? "q = [1];" : VecWrite("q", false);
                return FamFn("Sh", "int", "int p", $"Vec<int> a = [p, 2]; Option<Vec<int>> o = Some(a); int s = 0; if (o is Some<Vec<int>>(var q)) {{ {write} s += q.Count; }} return s;", "fam.shared.pattern");
            }
            default:
            {
                // a cursor binding may write through the object but never replace or alias the binding itself
                string write = violate
                    ? _r.Int(8) switch
                    {
                        1 => $"{FamFn("Swap", "void", $"ref {c} a", $"a = new {c}(7);")}(ref t);",
                        2 => $"{FamFn("Put", "void", $"out {c} a", $"a = new {c}(8);")}(out t);",
                        3 => $"{{ ref var r = ref t; r = new {c}(4); }}",
                        // a construction and a move can lower to different statements, checked in different places
                        4 => $"t = new {c}(3);",
                        _ => $"{{ var other = new {c}(5); t = other; }}",
                    }
                    : _r.Pick(["t.Bump();", "t.N = 5;", "t.N += 2;", "t.Items.Add(3);", "t.Items[0] = 9;"]);
                string use = _r.Int(3) switch
                {
                    0 => $"var m = o.AsMut(); if (m is Some<{c}>(var t)) {{ {write} s += t.N; }}",
                    1 => $"if (o.AsMut() is Some<{c}>(var t)) {{ {write} s += t.N; }}",
                    _ => $"var m = o.AsMut(); switch (m) {{ case Some<{c}>(var t): {{ {write} s += t.N; }} break; default: break; }}",
                };
                return FamFn("Sh", "int", "int p", $"Option<{c}> o = Some(new {c}(p)); int s = 0; {use} return s;", violate ? "fam.shared.cursor" : "fam.shared.writable");
            }
        }
    }

    // ───────────── linear resources: every kind on every exit path ─────────────

    private List<Stmt> PLinearExit(Inner inner)
    {
        EnsureResource();
        bool violate = FamViolate();
        return !violate && _r.Chance(0.3) ? FamCall(inner, UsingExitScenario()) : FamCall(inner, LinearScenario(violate));
    }

    private string UsingExitScenario()
    {
        string loop = _r.Pick(["for (int i = 0; i < 4; i++)", "for (int i = 0; i < 3; i++)"]);
        string body = _r.Int(4) switch
        {
            0 => $"{loop} {{ using var r = new Res(i); if (i == p) break; s += r.Id; }}",
            1 => $"{loop} {{ using var r = new Res(i); if (i == p) continue; s += r.Id; }}",
            2 => $"using var a = new Res(1); {loop} {{ using var b = new Res(i + 2); if (i == p) return s + b.Id; s += b.Id; }}",
            _ => $"{loop} {{ using var a = new Res(i); switch (p) {{ case 1: {{ using var b = new Res(7); s += b.Id; break; }} default: break; }} if (i == p) break; s += a.Id; }}",
        };
        return FamFn("Ux", "int", "int p", $"int s = 0; {body} return s;", "fam.linear.using-exit");
    }

    private string LinearScenario(bool violate)
    {
        string kind = _r.Weighted((55, "res"), (25, "option"), (20, "result"));
        string type = kind switch { "option" => "Option<Res>", "result" => "Result<Res, int>", _ => "Res" };
        string Make(string id) => kind switch { "option" => $"Some(new Res({id}))", "result" => $"Ok(new Res({id}))", _ => $"new Res({id})" };
        string peek = kind switch { "option" => "s += r.IsSome ? 1 : 0;", "result" => "s += r.IsOk ? 1 : 0;", _ => "s += r.Id;" };
        string eatBody = kind switch
        {
            "option" => "if (q.IsNone(out var y)) return 0; using var g = y; return g.Id;",
            "result" => "if (q.IsErr(out var y, out var err)) return err; using var g = y; return g.Id;",
            _ => "using var g = q; return g.Id;",
        };
        // made on first use: an unused local function is a C# warning
        string eat = "";
        string Eat() => eat.Length > 0 ? eat : eat = FamFn("Eat", "int", type + " q", eatBody);
        string Take() => $"s += {Eat()}(r);";
        string make = $"{type} r = {Make("p + 1")};";
        string body;
        int shape = _r.Int(kind == "res" ? 9 : 11);
        switch (shape)
        {
            case 0:
                body = violate ? $"{make} {peek}" : $"{make} {peek} {Take()}";
                break;
            case 1:
                body = violate ? $"{make} if (p > 1) {Take()}" : $"{make} if (p > 1) {Take()} else {Take()}";
                break;
            case 2:
                body = violate ? $"{make} if (p > 1) return s; {Take()}" : $"{make} if (p > 1) {{ {Take()} return s; }} {Take()}";
                break;
            case 3:
            case 4:
            {
                string jump = shape == 3 ? "break" : "continue";
                string early = violate ? $"if (i == p) {jump};" : $"if (i == p) {{ {Take()} {jump}; }}";
                body = $"for (int i = 0; i < 3; i++) {{ {type} r = {Make("i")}; {early} {Take()} }}";
                break;
            }
            case 5:
                body = $"for (int i = 0; i < 2; i++) {{ {type} r = {Make("i")}; {(violate ? peek : Take())} }}";
                break;
            case 6:
                body = $"{{ {make} {(violate ? peek : Take())} }} s += 1;";
                break;
            case 7:
                body = $"switch (p) {{ case 1: {{ {make} {(violate ? peek : Take())} break; }} default: break; }}";
                break;
            case 8:
            {
                // a by-value parameter is consumed by the callee or not at all
                string drop = violate ? FamFn("Drop", "int", type + " r", $"int s = 0; {peek} return s;", "fam.linear.unconsumed") : Eat();
                string pass = $"int s = 0; {make} s += {drop}(r); return s + p;";
                return violate ? FamFn("Ln", "int", "int p", pass) : FamFn("Ln", "int", "int p", pass, "fam.linear.consumed");
            }
            case 9:
                body = violate ? $"{make} r = {Make("p + 2")}; {Take()}" : $"{make} {Take()} r = {Make("p + 2")}; {Take()}";
                break;
            default:
                // the unwrapped payload is itself a linear local
                body = kind == "option"
                    ? $"{make} if (!r.IsNone(out var y)) {{ {(violate ? "s += y.Id;" : "using var g = y; s += g.Id;")} }}"
                    : $"{make} var y = r.Unwrap(); {(violate ? "s += y.Id;" : "using var g = y; s += g.Id;")}";
                break;
        }
        return FamFn("Ln", "int", "int p", $"int s = 0; {body} return s;", violate ? "fam.linear.unconsumed" : "fam.linear.consumed");
    }
}
