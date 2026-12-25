using System;
using System.Collections.Generic;
using System.Linq;

namespace Vibranium.Conformance;

/// <summary>
/// Value and library families: operator precedence without parentheses, prefix and postfix forms on every kind of place,
/// every literal and escape form, constants in conversion contexts, and the members of Vec, StringBuf, StrMap and the
/// UTF-8 views with boundary arguments, including which of them invalidate a live view. The output is compared with
/// .NET's, so accepted scenarios need no expected values.
/// </summary>
internal sealed partial class Gen
{
    private List<Stmt> PValues(Inner inner)
    {
        var helpers = new List<string>();
        var forms = new List<int> { 0, 1, 2, 3, 4 };
        _r.Shuffle(forms);
        foreach (int form in forms.Take(3))
        {
            helpers.Add(form switch
            {
                0 => PrecedenceScenario(),
                1 => CrementScenario(),
                2 => LiteralScenario(),
                3 => ConstantScenario(),
                _ => RemainderScenario(),
            });
        }
        if (_r.Chance(0.03))
        {
            // the implicit `args` of top-level statements: C# refuses a top-level local of that name
            _pendingTopStmts.Add(Raw("int args = 1; WriteLine(args);", "fam.names.args"));
        }
        return FamCall(inner, [.. helpers]);
    }

    private string IntChain(int ops)
    {
        string Term() => _r.Weighted((6, ""), (1, "-"), (1, "~")) + _r.Pick(["a", "b", "c", "p", L(_r.Range(1, 9))]);
        var sb = new System.Text.StringBuilder(Term());
        for (int i = 0; i < ops; i++)
        {
            string op = _r.Pick(["+", "-", "*", "&", "^", "|", "<<", ">>", "/", "%"]);
            // a literal divisor keeps division defined whatever the operands around it are
            sb.Append(' ').Append(op).Append(' ').Append(op is "/" or "%" ? L(_r.Range(2, 7)) : Term());
        }
        return sb.ToString();
    }

    private string BoolChain(int ops)
    {
        string Atom() => _r.Pick(["a < b", "c > p", "a == c", "b != p", "a <= 2", "b >= c", "x", "!x", "y", "!y"]);
        string last = Atom();
        var sb = new System.Text.StringBuilder(last);
        for (int i = 0; i < ops; i++)
        {
            string next = Atom();
            // a variable compared with itself is a C# warning
            string[] joins = next == last ? ["&&", "||", "&", "|", "^"] : ["&&", "||", "&", "|", "^", "==", "!="];
            string op = _r.Pick(joins);
            sb.Append(' ').Append(op).Append(' ').Append(next);
            last = next;
        }
        return sb.ToString();
    }

    private string PrecedenceScenario()
    {
        var parts = new List<string> { "int a = p + 2; int b = p * 3 - 1; int c = 5; bool x = p > 1; bool y = b > 4;" };
        for (int i = 0; i < 3; i++)
        {
            parts.Add($"WriteLine({IntChain(_r.Range(2, 5))});");
        }
        parts.Add($"WriteLine({BoolChain(_r.Range(2, 4))});");
        parts.Add($"WriteLine({BoolChain(1)} ? {IntChain(2)} : {IntChain(2)});");
        parts.Add($"int d = c; d {_r.Pick(["+=", "-=", "*=", "&=", "^=", "|=", "<<=", ">>="])} {IntChain(2)}; return d;");
        return FamFn("Pc", "int", "int p", string.Join(" ", parts), "fam.values.precedence");
    }

    private string CrementScenario()
    {
        string cls = Fresh("Cr");
        ActType($"public sealed class {cls}(int n) {{ public int F = n; public long G = n; int q = n; public int P {{ get => q; [Mut] set => q = value; }} }}", "fam.values.type");
        string st = Fresh("Cv");
        ActType($"public struct {st}(int n) {{ public int F = n; int q = n; public int P {{ readonly get => q; set => q = value; }} }}", "fam.values.type");
        string bump = FamFn("Bu", "int", "ref int a", "return a++ * 100 + ++a + a-- * 10 + --a;");
        // one way to the local: a live `ref` beside a use of its variable would be refused
        string local = _r.Chance(0.5) ? "z" : "r";
        var parts = new List<string> { $"var h = new {cls}(p); var t = new {st}(p); int z = p; {(local == "r" ? "ref int r = ref z; " : "")}Vec<int> v = [p, 2, 3]; byte y = 3; int i = 0; int s = 0;" };
        for (int k = 0; k < 6; k++)
        {
            string place = _r.Weighted((2, local), (2, "h.F"), (1, "h.G"), (3, "h.P"), (2, "t.F"), (3, "t.P"), (2, "v[0]"), (1, "y"));
            string one = _r.Pick([$"{place}++", $"++{place}", $"{place}--", $"--{place}", $"({place} += 3)", $"({place} -= 2)"]);
            if (_r.Chance(0.3))
            {
                one += " * 10 + " + _r.Pick([$"{place}++", $"++{place}"]);
            }
            parts.Add($"WriteLine((long)({one})); WriteLine((long){place});");
        }
        parts.Add(_r.Pick([
            "v[i++] += i; v[++i] = i; WriteLine(v[0] * 100 + v[2] + i);",
            "v[i] = i++; v[i++] = ++i; WriteLine(v[0] * 100 + v[1] + i);",
            "v[i++]++; ++v[i++]; WriteLine(v[0] * 100 + v[1] + i);",
        ]));
        parts.Add($"s += {bump}(ref z); s += {bump}(ref h.F); s += {bump}(ref v[1]); Span<int> w = v.AsSpan(); w[2]++; ++w[0]; return s + z + h.F + v[0] + v[1] + v[2] + y;");
        return FamFn("Cm", "int", "int p", string.Join(" ", parts), "fam.values.crement");
    }

    private string LiteralScenario()
    {
        var parts = new List<string> { "int s = p;" };
        string[] chars = ["'a'", @"'\x41'", @"'\x4A'", @"'\x041'", @"'\x0041'", @"'\u0041'", @"'\U00000041'", @"'\0'", @"'\a'", @"'\b'", @"'\f'", @"'\n'", @"'\r'", @"'\t'", @"'\v'", @"'\\'", @"'\''", "'\"'", @"'\e'", @"'\x7'", @"'\xFFF'", @"'\u00e9'", @"'\x00e9'", @"'\x20AC'"];
        for (int i = 0; i < 3; i++)
        {
            parts.Add($"WriteLine((int){_r.Pick(chars)});");
        }
        string[] pieces = ["a", "1", "g", "BC", @"\x41", @"\x4a", @"\x9", @"\x041", @"\x0041", @"\t", @"\\", "\\\"", @"\0", @"\u00e9", @"\U0001F600", @"\e", @"\r\n", "é", "€", " "];
        string Text() => "\"" + string.Concat(Enumerable.Range(0, _r.Range(1, 4)).Select(_ => _r.Pick(pieces))) + "\"";
        string one = _r.Chance(0.2) ? "@\"a\"\"b\\x41\\n\"" : Text();
        string two = Text();
        parts.Add($"ReadOnlySpan<byte> u = {one}u8; WriteLine(u.Length); foreach (var q in u) s = s * 31 + q; ReadOnlySpan<byte> w = {two}.AsUtf8(); WriteLine(w.Length); foreach (var q in w) WriteLine((int)q); WriteLine({Text()});");
        string[] numbers = ["0x7fff_ffff", "0b1010_1010", "1_000_000", "0xFFFFFFFF", "0x80000000", "2147483648", "-2147483648", "-9223372036854775808", "4294967296", "18446744073709551615", "0xFFu", "100L", "1ul", "0xFFFF_FFFF_FFFF_FFFF", "-0x80000000", "0B11", "'a' + 1", "9223372036854775807"];
        for (int i = 0; i < 3; i++)
        {
            parts.Add($"WriteLine({_r.Pick(numbers)});");
        }
        parts.Add("return s;");
        return FamFn("Li", "int", "int p", string.Join(" ", parts), "fam.values.literal");
    }

    private string ConstantScenario()
    {
        string[] constants =
        [
            "(1 << 31) >> 31", "1 << 31", "(1 << 31) >>> 31", "-(2147483648)", "-2147483648", "-(-5)", "unchecked(2147483647 + 1)", "unchecked((byte)300)",
            "(byte)(200 + 55)", "2147483647 + 1L", "unchecked((int)0xFFFFFFFF)", "0xFFFFFFFF >> 16", "(short)(1 << 14)", "100 - (127 + 1)",
            "-(128)", "200 + 55", "(1 << 8) - 1", "(-7) / 2", "-7 % 3", "~0", "(((5)))", "1 << 33", "-16 >> 2", "unchecked((uint)-1)",
            "unchecked(-(-2147483647 - 1))", "unchecked((sbyte)(0x7F + 1))", "1L << 40", "('A') + 1",
        ];
        string narrow = _r.Pick(["byte", "sbyte", "short", "uint"]);
        string ov = Fresh("Ov");
        ActType($"public static class {ov} {{ public static long W({narrow} v) => 1000000000000L + v; public static long W(long v) => v; }}", "fam.values.type");
        string holder = Fresh("Kc");
        ActType($"public sealed class {holder} {{ public long F = {_r.Pick(constants)}; public long R() => {_r.Pick(constants)}; public byte N() => (200 + 55); }}", "fam.values.type");
        var parts = new List<string> { $"long s = p; var k = new {holder}(); WriteLine(k.F); WriteLine(k.R()); WriteLine((int)k.N());" };
        for (int i = 0; i < 3; i++)
        {
            string c = _r.Pick(constants);
            string n = L(i);
            parts.Add(_r.Int(6) switch
            {
                0 => $"WriteLine({ov}.W({c}));",
                1 => $"var a{n} = {c}; WriteLine(a{n}); WriteLine(a{n} - 1);",
                2 => $"long f{n} = {c}; WriteLine(f{n});",
                3 => $"Vec<long> v{n} = [{c}, 2]; WriteLine(v{n}[0]);",
                4 => $"s += {c}; WriteLine(s);",
                _ => $"WriteLine({ov}.W({c})); WriteLine((long)({c}) * 3);",
            });
        }
        parts.Add(_r.Pick([
            "byte b = (200 + 55); b += (1 + 2); WriteLine((int)b);",
            "sbyte b = -(128); b -= (1); WriteLine((int)b);",
            "short b = (1 << 14); b += (short)(1 << 14); WriteLine((int)b);",
            "ushort b = (1 << 16) - 1; b++; WriteLine((int)b);",
            "char b = (char)(65 + 1); b++; WriteLine((int)b);",
            "uint b = (1u << 31); b += (1); WriteLine(b);",
        ]));
        parts.Add("return (int)s;");
        var tags = new List<string> { "fam.values.constant" };
        if (_r.Chance(0.04))
        {
            parts.Insert(1, _r.Pick(["byte bad = (1 << 31) >> 31; WriteLine((int)bad);", "var bad = -(9223372036854775808); WriteLine(bad);", "sbyte bad = -(-128); WriteLine((int)bad);"]));
            tags.Add("fam.values.constant-invalid");
        }
        return FamFn("Cn", "int", "int p", string.Join(" ", parts), [.. tags]);
    }

    private string RemainderScenario()
    {
        string div = _r.Pick(["-3.0", "2.5", "-0.75", "7.0"]);
        return FamFn("Rm", "int", "int p",
            $"double d = p - 7.5; float f = p + 0.5f; WriteLine((long)((d % {div}) * 1000)); WriteLine((long)((-d % {div}) * 1000)); WriteLine((long)(((-f) % 3f) * 1000)); int n = p - 9; WriteLine(n % 4); WriteLine(n / 4); WriteLine(n >> 1); WriteLine(n >>> 28); long m = n; m %= -7L; return (int)m;",
            "fam.values.remainder");
    }

    // ───────────── library members at their boundaries, and views they invalidate ─────────────

    private List<Stmt> PLibrary(Inner inner)
    {
        // a write one past an exact capacity is silent without a sanitizer
        _wantsAsan = true;
        string members = _r.Int(4) switch
        {
            0 => VecMembers(),
            1 => StringBufMembers(),
            2 => StrMapMembers(),
            _ => Utf8Members(),
        };
        string view = ViewScenario(FamViolate());
        return FamCall(inner, members, view);
    }

    private string VecMembers()
    {
        var parts = new List<string> { _r.Pick(["Vec<int> v = [p, 2, 3];", "Vec<int> v = [];", "var v = new Vec<int>(4); v.Add(p);", "Vec<int> v = [p];"]), "int s = 0;" };
        int ops = _r.Range(3, 6);
        for (int k = 0; k < ops; k++)
        {
            parts.Add(_r.Int(12) switch
            {
                0 => _r.Pick(["v.Add(p);", "v.Push(7);", "v += 8;"]),
                1 => "s += v.Pop().UnwrapOr(-1);",
                2 => _r.Pick(["v.Truncate(v.Count);", "v.Truncate(0);", "if (v.Count > 0) v.Truncate(v.Count - 1);", "v.Clear();"]),
                3 => _r.Pick(["v.Reserve(0);", "v.Reserve(1);", "v.Reserve(v.Capacity - v.Count);", "v.Reserve(v.Capacity - v.Count + 1);", "v.Reserve(9);"]),
                4 => _r.Pick(["v.Extend([1, 2, 3]);", "v.Extend([p]);", "{ Vec<int> other = [4, 5, 6, 7, 8]; v.Extend(other.AsReadOnlySpan()); }"]),
                5 => _r.Pick(["v.Resize(v.Capacity, 3);", "v.Resize(v.Capacity + 1, 3);", "v.Resize(v.Count, 3);", "v.Resize(0, 3);", "v.Resize(v.Count + 1, p);", "v.Resize(v.Capacity * 2 + 1, 4);"]),
                6 => "{ int all = v.Count; s += v.Slice(all, 0).Length + v.Slice(0, all).Length; }",
                7 => "if (v.Count > 0) { int from = 1; int rest = v.Count - 1; s += v.ReadOnlySlice(from, rest).Length + v.ReadOnlySlice(0, rest).Length; }",
                8 => "{ Span<int> w = v.AsSpan(); for (int i = 0; i < w.Length; i++) w[i] += i; }",
                9 => "foreach (ref var q in v) q += 1;",
                10 => "v.Add(v.Count); v.Add(v.Count > 0 ? v[0] : 1);",
                _ => "v.Resize(v.Count + 5, v.Count);",
            });
            parts.Add("WriteLine(v.Count); WriteLine(v.Capacity >= v.Count); foreach (var q in v) s = s * 31 + q; WriteLine(s);");
        }
        if (_r.Chance(0.15))
        {
            parts.Add(_r.Pick(["int last = 1; s += v.ReadOnlySlice(last, v.Count).Length;", "s += v.ReadOnlySlice(v.Count + 1, 0).Length;", "int size = v.Count; s += v.ReadOnlySlice(1, size).Length;"]));
        }
        parts.Add("return s;");
        return FamFn("Vm", "int", "int p", string.Join(" ", parts), "fam.library.vec");
    }

    private string StringBufMembers()
    {
        var parts = new List<string> { _r.Pick(["var b = new StringBuf();", "var b = new StringBuf(0);", "var b = new StringBuf(3);"]), "int s = 0;" };
        int ops = _r.Range(3, 7);
        for (int k = 0; k < ops; k++)
        {
            parts.Add(_r.Int(10) switch
            {
                0 => _r.Pick(["b.Append(\"ab\");", "b += \"c\\r\\n\";", "b.Append(\"\");", "b.Append(\"é€\"u8);"]),
                1 => _r.Pick(["b.AppendLine();", "b.AppendLine(\"x\\r\");", "b.AppendLine(\"\");"]),
                2 => _r.Pick(["b.Append(p);", "b.AppendInt(-2147483648);", "b.AppendLong(-9223372036854775808L);", "b.Append(true);"]),
                3 => _r.Pick(["b.AppendHex(-1L, 0);", "b.AppendHex(255L, 4);", "b.AppendHex(0L, 0);"]),
                4 => _r.Pick(["b.AppendRune(0x7F);", "b.AppendRune(0x80);", "b.AppendRune(0x800);", "b.AppendRune(0x10000);", "b.AppendRune(0x10FFFF);"]),
                5 => _r.Pick(["b.Truncate(b.Length);", "b.Truncate(0);", "b.Clear();"]),
                6 => "b.AppendAscii((byte)'\\n');",
                7 => "if (b.Length > 0) s = s * 31 + b[b.Length - 1] + b[0] + b.Slice(b.Length, 0).Length + b.Slice(0, b.Length).Length;",
                8 => "foreach (var line in b.Lines()) s = s * 31 + line.Length;",
                _ => "_ = b.TryAppend(\"ok\");",
            });
        }
        parts.Add("WriteLine(b.Length); foreach (var line in b.Lines()) WriteLine(line.Length); WriteLine(b.AsUtf8()); return s;");
        return FamFn("Sm", "int", "int p", string.Join(" ", parts), "fam.library.stringbuf");
    }

    private string StrMapMembers()
    {
        var parts = new List<string> { $"var m = new StrMap<int>({L(_r.Pick([0, 1, 3, 4]))});", "int s = p;" };
        string[] keys = ["\"a\"", "\"b\"", "\"\"", "\"aa\"", "\"é\"", "\"k1\"", "\"k2\"", "\"k3\"", "\"k4\"", "\"k5\""];
        int ops = _r.Range(6, 14);
        for (int k = 0; k < ops; k++)
        {
            string key = _r.Pick(keys);
            parts.Add(_r.Int(8) switch
            {
                0 or 1 or 2 => $"s += m.Set({key}, {L(k)}).UnwrapOr(-1);",
                3 => $"s += m.Remove({key}).UnwrapOr(-2);",
                4 => $"s = s * 31 + m.Get({key}).UnwrapOr(-3);",
                5 => $"WriteLine(m.Contains({key}));",
                6 => $"if (m.Find({key}) >= 0) s += m.KeyAt(m.Find({key})).Length + m.ValueAt(m.Find({key}));",
                _ => _r.Chance(0.3) ? "m.Clear();" : "WriteLine(m.Count);",
            });
        }
        parts.Add("WriteLine(m.Count);");
        parts.Add(string.Join(" ", keys.Select(key => $"s = s * 31 + m.Get({key}).UnwrapOr(-4);")));
        parts.Add("return s;");
        return FamFn("Mm", "int", "int p", string.Join(" ", parts), "fam.library.strmap");
    }

    private string Utf8Members()
    {
        string[] pieces = ["a", "b", " ", "\\t", "\\r", "\\n", "\\r\\n", "\\n\\r", "é", "ab"];
        string Text(int min) => "\"" + string.Concat(Enumerable.Range(0, _r.Range(min, 7)).Select(_ => _r.Pick(pieces))) + "\"";
        string needle = Text(0).Length > 6 ? "\"ab\"" : Text(0);
        var parts = new List<string>
        {
            $"string text = {Text(0)}; ReadOnlySpan<byte> u = text.AsUtf8(); ReadOnlySpan<byte> k = {needle}u8; int s = p;",
            "foreach (var line in text.Lines()) { WriteLine(line.Length); foreach (var q in line) s = s * 31 + q; }",
            "foreach (var line in u.Lines()) s = s * 31 + line.Length;",
            "WriteLine(u.IndexOf(k)); WriteLine(u.LastIndexOf((byte)'a')); WriteLine(u.IndexOf((byte)'\\n'));",
            "WriteLine(u.Contains(k)); WriteLine(u.StartsWith(k)); WriteLine(u.EndsWith(k)); WriteLine(u.SequenceEqual(k));",
            "WriteLine(u.Trim().Length); WriteLine(u.TrimStart().Length); WriteLine(u.TrimEnd().Length);",
            "WriteLine(s); return s;",
        };
        return FamFn("Um", "int", "int p", string.Join(" ", parts), "fam.library.utf8");
    }

    /// <summary>A view of a Vec, StringBuf or StrMap, a call on its owner, and a use of the view.</summary>
    private string ViewScenario(bool violate)
    {
        string setup;
        string view;
        string use;
        string mutate;
        bool shared;
        string read;
        switch (_r.Weighted((50, "vec"), (25, "stringbuf"), (10, "strmap"), (15, "span")))
        {
            case "span":
            {
                // a view taken from a Span freezes it
                setup = "Vec<int> v = [p, 2, 3]; Span<int> g = v.AsSpan();";
                (view, use, shared) = _r.Pick([
                    ("ReadOnlySpan<int> r = g;", "s += r[0];", true),
                    ("ReadOnlySpan<int> r = g.Slice(1);", "s += r[0];", true),
                    ("Span<int> r = g[1..];", "s += r[0];", false),
                    ("Span<int> r = g.Slice(0, 2);", "s += r[0];", false),
                    ("ref var r = ref g[0];", "s += r;", false),
                ]);
                mutate = _r.Pick(["g[0] = 9;", "g[^1] += 1;", "g[1] = 4;"]);
                read = "s += g.Length + g[0] + (g.IsEmpty ? 1 : 0);";
                break;
            }
            case "vec":
            {
                setup = "Vec<int> v = [p, 2, 3];";
                (view, use, shared) = _r.Pick([
                    ("ReadOnlySpan<int> r = v.AsReadOnlySpan();", "s += r[0];", true),
                    ("ReadOnlySpan<int> r = v.ReadOnlySlice(0, 1);", "s += r[0];", true),
                    ("Span<int> r = v.AsSpan();", "s += r[0];", false),
                    ("Span<int> r = v.Slice(0, 1);", "s += r[0];", false),
                    ("Span<int> r = v[1..];", "s += r[0];", false),
                    ("ref var r = ref v[0];", "s += r;", false),
                ]);
                mutate = _r.Pick(["v.Add(4);", "v.Push(4);", "v += 4;", "_ = v.Pop();", "v.Clear();", "v.Truncate(1);", "v.Truncate(v.Count);", "v.Reserve(0);", "v.Reserve(8);", "v.Extend([4]);", "v.Resize(8, 1);", "v.Resize(3, 1);", "v[0] = 9;"]);
                read = "s += v.Count + v[0] + v.Capacity;";
                break;
            }
            case "stringbuf":
            {
                setup = "var b = new StringBuf(16); b.Append(\"abc\");";
                (view, use, shared) = _r.Pick([
                    ("ReadOnlySpan<byte> r = b.AsUtf8();", "s += r[0];", true),
                    ("ReadOnlySpan<byte> r = b.Slice(0, 1);", "s += r[0];", true),
                ]);
                mutate = _r.Pick(["b.Append(\"x\");", "b += \"y\";", "b.AppendLine();", "b.AppendInt(3);", "b.AppendLong(3L);", "b.AppendHex(3L, 2);", "b.AppendRune(65);", "b.AppendBool(true);", "b.AppendAscii((byte)65);", "_ = b.TryAppend(\"z\");", "b.Clear();", "b.Truncate(0);"]);
                read = "s += b.Length + b[0];";
                break;
            }
            default:
            {
                setup = "var m = new StrMap<int>(4); _ = m.Set(\"a\", p); _ = m.Set(\"b\", 2);";
                view = "ReadOnlySpan<byte> r = m.KeyAt(0);";
                use = "s += r[0];";
                shared = true;
                mutate = _r.Pick(["_ = m.Set(\"c\", 3);", "_ = m.Set(\"a\", 3);", "_ = m.Remove(\"a\");", "m.Clear();"]);
                read = "s += m.Count + m.Get(\"a\").UnwrapOr(0);";
                break;
            }
        }
        string body = violate
            ? $"{setup} int s = 0; {view} {use} {mutate} {use} return s;"
            : $"{setup} int s = 0; {view} {(shared ? read : "")} {use} {mutate} {read} return s;";
        return FamFn("Vw", "int", "int p", body, violate ? "fam.library.view-invalidated" : "fam.library.view-ok");
    }
}
