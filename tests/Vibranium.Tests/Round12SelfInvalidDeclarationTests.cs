using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Vibranium.Tests;

// Declarations, literals and directives that only vib-self used to accept (docs/SPEC.md §4 "C# validity").
public sealed class Round12SelfInvalidDeclarationTests
{
    private const string Void = "'void' is only valid as a method's return type (CS1547/CS1536/CS0670/CS0547/CS0620).";
    private const string NoInit = "An implicitly-typed variable must be initialized (CS0818).";
    private const string NoTarget = "'default' has no target type here (CS8716/CS8310/CS8315/CS8505).";
    private const string NoArg = "An untyped 'default' argument gives this call nothing to choose a type from (CS0121/CS0411).";
    private const string VoidVar = "An implicitly-typed variable cannot be initialized with a 'void' expression (CS0815).";
    private const string VoidDiscard = "A 'void' expression cannot be assigned, not even to '_' (CS8209).";
    private const string VoidPattern = "A pattern needs a value, not a 'void' expression (CS8117/CS8119).";
    private const string Number = "Invalid number: a prefix needs digits after it, and '_' may only stand between digits (CS1013).";
    private const string Exponent = "Invalid real literal: the exponent needs digits (CS0595).";
    private const string Line = "Malformed '#line' directive (CS1576).";
    private const string Nullable = "Malformed '#nullable' directive (CS8637/CS8668).";
    private const string Region = "'#region' has no matching '#endregion' (CS1038).";
    private const string EndRegion = "'#endregion' has no matching '#region' (CS1028).";
    private const string AfterComment = "Preprocessor directives must appear as the first non-whitespace character on a line.";
    private const string DuplicateTp = "Duplicate type parameter (CS0692).";
    private const string TpOfType = "A type parameter cannot have the name of its containing type (CS0694).";
    private const string NonGeneric = "Constraints are only allowed on a generic declaration (CS0080).";
    private const string UnknownWhere = "A 'where' clause names no type parameter of this declaration (CS0699).";
    private const string SecondWhere = "A type parameter has a second 'where' clause; list its constraints in one (CS0409).";
    private const string Combined = "'class', 'struct' and 'unmanaged' cannot be combined or repeated, and come first (CS0449).";
    private const string MethodTp = "A parameter, local or local function cannot have the name of a method type parameter (CS0412).";
    private const string Alias = "A namespace or type and a 'using' alias share this name in one scope (CS0576).";
    private const string DuplicateAlias = "Duplicate 'using' alias in the same scope.";
    private const string ColorColor = "Ambiguous between a type and a primary-constructor parameter: the method group has static and instance members (CS9106).";
    private const string StringEmpty = "'string.Empty' is not a supported member in Vibranium v0.2; write \"\".";
    private const string ConstFit = "Cannot implicitly convert numeric expression to target type in Vibranium.";
    private const string UlongNegation = "Unary '-' cannot be applied to this operand type in Vibranium.";
    private const string NotStatement = "Only assignment, invocation, object creation, increment, and decrement expressions can be used as statements.";
    private const string ArgsName = "Top-level statements cannot declare 'args': C# already has a parameter of that name (CS0136). Choose another name.";
    private const string ProgramArguments = "'args' and parameters of Main are not supported in Vibranium; read the program's arguments with Env.Args().";
    private const string GenericPattern = "Patterns other than var and discard on a value of generic type parameter type are not supported in Vibranium v0.2.";

    public static IEnumerable<object[]> InvalidCSharp()
    {
        // the name of the hidden `args` parameter of top-level statements
        yield return new object[] { "CS0136", ArgsName, "var args = Env.Args().Unwrap();\nWriteLine(args.Count);\n" };
        yield return new object[] { "CS0136", ArgsName, "{ int args = 1; WriteLine(args); }\n" };
        yield return new object[] { "CS0136", ArgsName, "Vec<int> v = [1];\nforeach (var args in v) { WriteLine(args); }\n" };
        yield return new object[] { "CS0136", ArgsName, "for (int args = 0; args < 1; args++) { WriteLine(args); }\n" };
        yield return new object[] { "CS0136", ArgsName, "Option<int> o = Some(1);\nif (o is Some<int>(var args)) { WriteLine(args); }\n" };
        yield return new object[] { "CS0136", ArgsName, "Option<int> o = Some(1);\nWriteLine(o switch { Some<int>(var args) => args, NoneType => 0 });\n" };
        yield return new object[] { "CS0136", ArgsName, "if (int.TryParse(\"1\", out var args)) { WriteLine(args); }\n" };
        yield return new object[] { "CS0136", ArgsName, "args();\nstatic void args() { }\n" };
        // void outside a return type
        yield return new object[] { "CS1547", Void, "F();\nstatic void F() { void x; }\n" };
        yield return new object[] { "CS1536", Void, "return 0;\nstatic class K { public static int F(void x) => 0; }\n" };
        yield return new object[] { "CS0670", Void, "return 0;\nclass C { public void X; }\n" };
        yield return new object[] { "CS0547", Void, "return 0;\nclass C { public void P => 1; }\n" };
        yield return new object[] { "CS0620", Void, "return 0;\nclass C { public void this[int i] => 1; }\n" };
        yield return new object[] { "CS1547", Void, "Option<void> o = None;\nreturn 0;\n" };
        yield return new object[] { "CS1547", Void, "WriteLine(K.F<void>());\nstatic class K { public static int F<T>() => 0; }\n" };
        yield return new object[] { "CS1547", Void, "var x = default(void);\nreturn 0;\n" };
        yield return new object[] { "CS1547", Void, "Vec<int> v = [1];\nforeach (void x in v) { }\n" };
        // a private constant of another type, on every path that reads a constant
        yield return new object[] { "CS0122", "inaccessible", "const string A = K.S;\nWriteLine(A);\nstatic class K { private const string S = \"x\"; }\n" };
        yield return new object[] { "CS0122", "inaccessible", "const int A = K.S;\nWriteLine(A);\nstatic class K { private const int S = 1; }\n" };
        yield return new object[] { "CS0122", "inaccessible", "const bool A = K.S;\nWriteLine(A);\nstatic class K { private const bool S = true; }\n" };
        yield return new object[] { "CS0122", "inaccessible", "const char A = K.S;\nWriteLine((int)A);\nstatic class K { const char S = 'x'; }\n" };
        yield return new object[] { "CS0122", "inaccessible", "const double A = K.S;\nWriteLine(A > 0);\nstatic class K { private const double S = 1.5; }\n" };
        yield return new object[] { "CS0122", "inaccessible", "using N = App.K;\nconst string A = N.S;\nWriteLine(A);\nnamespace App { public static class K { private const string S = \"x\"; } }\n" };
        yield return new object[] { "CS0122", "inaccessible", "const string A = App.K.S;\nWriteLine(A);\nnamespace App { public static class K { private const string S = \"x\"; } }\n" };
        yield return new object[] { "CS0122", "inaccessible", "const string A = K.S + \"y\";\nWriteLine(A);\nstatic class K { private const string S = \"x\"; }\n" };
        yield return new object[] { "CS0122", "", "int x = 1;\nswitch (x) { case K.S: WriteLine(1); break; default: WriteLine(2); break; }\nstatic class K { private const int S = 1; }\n" };
        yield return new object[] { "CS0122", "", "int x = 1;\nWriteLine(x switch { K.S => 1, _ => 2 });\nstatic class K { private const int S = 1; }\n" };
        yield return new object[] { "CS0122", "inaccessible", "return 0;\nstatic class K { private const int S = 1; }\nstatic class U { public static int F(int x = K.S) => x; }\n" };
        yield return new object[] { "CS0122", "inaccessible", "WriteLine(U.B);\nstatic class K { private const int S = 1; }\nstatic class U { public const int B = K.S; }\n" };
        // a switch expression takes its type from the arm types alone, so a constant does not convert
        yield return new object[] { "CS8506", "A switch expression without a best common arm type requires a target type.", "bool c = false;\nvar r = GetI(out int y) switch { 2 when (c ? 2 : y) > 5 => 2147483648, _ => 2 };\nWriteLine(r);\nstatic int GetI(out int v) { v = 16777217; return 2; }\n" };
        yield return new object[] { "CS8506", "A switch expression without a best common arm type requires a target type.", "int x = 1;\nvar r = x switch { 1 => 1u, _ => 2 };\nWriteLine(r);\n" };
        // a user-defined compound assignment operator is public
        yield return new object[] { "CS9308", "(CS9308)", "var a = new Acc(); a += [1]; WriteLine(a.V);\nstruct Acc { public int V; [Mut] public void operator +=(Span<int> s) { V = 1; } [Mut] private void operator +=(ReadOnlySpan<int> s) { V = 2; } }\n" };
        yield return new object[] { "CS9308", "(CS9308)", "var a = new Acc(); a += []; WriteLine(a.V);\nsealed class Acc { public int V; [Mut] public void operator +=(Span<int> s) { V = 1; } [Mut] private void operator +=(ReadOnlySpan<int> s) { V = 2; } }\n" };
        yield return new object[] { "CS9308", "(CS9308)", "return 0;\nsealed class Acc { public int V; [Mut] void operator +=(int x) { V = x; } }\n" };
        // a private nested type, named from outside its type
        yield return new object[] { "CS0122", "inaccessible", "const int L = A.N.K;\nWriteLine(L);\nstatic class A { private static class N { public const int K = 7; } }\n" };
        yield return new object[] { "CS0122", "(CS0122)", "WriteLine(A.N.F());\nstatic class A { private static class N { public static int F() => 7; } }\n" };
        yield return new object[] { "CS0122", "(CS0122)", "WriteLine(A.N.F());\nstatic class A { static class N { public static int F() => 7; } }\n" };
        yield return new object[] { "CS0122", "(CS0122)", "var x = new A.N();\nWriteLine(x.V);\nstatic class A { private sealed class N { public int V = 1; } }\n" };
        yield return new object[] { "CS0122", "(CS0122)", "Vec<A.N> v = [];\nWriteLine(v.Count);\nstatic class A { private sealed class N { } }\n" };
        yield return new object[] { "CS0122", "inaccessible", "WriteLine((int)A.E.X);\nstatic class A { private enum E { X } }\n" };
        yield return new object[] { "CS0122", "", "WriteLine(K.Size<A.N>());\nstatic class A { private struct N { public int V; } }\nstatic class K { public static int Size<T>() where T : unmanaged => 1; }\n" };
        // a signature type less accessible than its member
        yield return new object[] { "CS0050", "(CS0050)", "using B = Box;\nreturn 0;\npublic static class K { public static B F() => new B(); }\nsealed class Box { }\n" };
        yield return new object[] { "CS0050", "(CS0050)", "WriteLine(K.Make().V);\npublic static class K { public static Box Make() => new Box(); }\nsealed class Box { public int V = 1; }\n" };
        yield return new object[] { "CS0050", "(CS0050)", "return 0;\nstatic class K { private sealed class N { } public static N F() => new N(); }\n" };
        yield return new object[] { "CS0051", "(CS0051)", "return 0;\nsealed class Box { }\npublic static class K { public static int F(Box b) => 1; }\n" };
        yield return new object[] { "CS0051", "(CS0051)", "return 0;\nsealed class Box { }\npublic sealed class K { public K(Box b) { } }\n" };
        yield return new object[] { "CS0051", "(CS0051)", "return 0;\nsealed class Box { }\npublic sealed class K(Box b) { public int V => 1; }\n" };
        yield return new object[] { "CS0052", "(CS0052)", "return 0;\nsealed class Box { }\npublic sealed class K { public Box B = new Box(); }\n" };
        yield return new object[] { "CS0052", "(CS0052)", "return 0;\nsealed class Box { }\npublic sealed class K { public Vec<Box> B = []; }\n" };
        yield return new object[] { "CS0053", "(CS0053)", "return 0;\nsealed class Box { }\npublic static class K { public static Box B => new Box(); }\n" };
        yield return new object[] { "CS0054", "(CS0054)", "return 0;\nsealed class Box { }\npublic sealed class K { public Box this[int i] => new Box(); }\n" };
        yield return new object[] { "CS0055", "(CS0055)", "return 0;\nsealed class Box { }\npublic sealed class K { public int this[Box b] => 1; }\n" };
        yield return new object[] { "CS0057", "(CS0057)", "return 0;\nsealed class Box { }\npublic sealed class K { [Mut] public void operator +=(Box b) { } }\n" };
        // a public member of a private nested type is still reachable inside the outer type
        yield return new object[] { "CS0050", "(CS0050)", "return 0;\nstatic class K { private sealed class N { public Q M() => new Q(); private sealed class Q { } } }\n" };
        // accessors and indexers
        yield return new object[] { "CS0276", "(CS0276)", "WriteLine(1);\nstruct P { public int X { private get => 1; } }\n" };
        yield return new object[] { "CS0276", "(CS0276)", "WriteLine(1);\nstruct P { public int this[int i] { private get => 1; } }\n" };
        yield return new object[] { "CS0273", "(CS0273)", "WriteLine(1);\nstruct P { int _x; public int X { get => _x; [Mut] public set => _x = value; } }\n" };
        yield return new object[] { "CS0274", "(CS0274)", "WriteLine(1);\nstruct P { int _x; public int X { private get => _x; [Mut] private set => _x = value; } }\n" };
        yield return new object[] { "CS0571", "", "var v = new P();\nWriteLine(v.get_X());\nstruct P { public int X => 1; }\n" };
        yield return new object[] { "CS0571", "", "var v = new P();\nv.set_X(2);\nstruct P { int _x; public int X { get => _x; [Mut] set => _x = value; } }\n" };
        yield return new object[] { "CS0571", "", "var v = new P();\nWriteLine(v.get_Item(0));\nstruct P { public int this[int i] => i; }\n" };
        yield return new object[] { "CS0548", "(CS0548)", "WriteLine(1);\nstruct P { public int X { } }\n" };
        // a member read or write is never a call of a method or indexer with the accessor's internal name
        yield return new object[] { "CS1061", "", "var v = new P();\nWriteLine(v.Item);\nstruct P { public int this[int i] => i; }\n" };
        yield return new object[] { "CS1061", "", "var v = new P();\nv.Item = 3;\nstruct P { int _x; public int this[int i] { get => _x; [Mut] set => _x = value; } }\n" };
        yield return new object[] { "CS1061", "", "var v = new P();\nWriteLine(v.X);\nstruct P { public int get_X(int a) => a; }\n" };
        yield return new object[] { "CS1061", "", "var v = new P();\nWriteLine(v.X);\nstruct P { public int get_X() => 2; }\n" };
        yield return new object[] { "CS1061", "", "var v = new P();\nv.X = 3;\nstruct P { int _x; [Mut] public void set_X(int a) { _x = a; } }\n" };
        yield return new object[] { "CS0117", "", "WriteLine(P.X);\nstatic class P { public static int get_X() => 2; }\n" };
        yield return new object[] { "CS0103", "", "WriteLine(new P().F());\nstruct P { public int get_X(int a) => a; public int F() => X; }\n" };
        yield return new object[] { "CS0571", "", "WriteLine(P.get_X());\nstatic class P { public static int X => 1; }\n" };
        yield return new object[] { "CS0571", "", "var v = new P();\nWriteLine(v.F());\nstruct P { public int X => 1; public int F() => get_X(); }\n" };
        yield return new object[] { "CS1007", "(CS1007)", "WriteLine(1);\nstruct P { public int X { get => 1; get => 2; } }\n" };
        yield return new object[] { "CS1007", "(CS1007)", "WriteLine(1);\nstruct P { int _x; public int X { get => _x; [Mut] set => _x = value; [Mut] set => _x = value; } }\n" };
        yield return new object[] { "CS1007", "(CS1007)", "WriteLine(1);\nstruct P { public int this[int i] { get => 1; get => 2; } }\n" };
        yield return new object[] { "CS1109", "(CS1109)", "WriteLine(1);\nstatic class O { public static class E { public static int F(this int x) => x; } }\n" };
        yield return new object[] { "CS1551", "(CS1551)", "WriteLine(1);\nstruct P { public int this[] => 1; }\n" };
        // var and default with nothing to take a type from
        yield return new object[] { "CS0818", NoInit, "var x;\nWriteLine(1);\n" };
        yield return new object[] { "CS8716", NoTarget, "var x = default;\nWriteLine(1);\n" };
        yield return new object[] { "CS8716", NoTarget, "_ = default;\nWriteLine(1);\n" };
        yield return new object[] { "CS8716", NoTarget, "WriteLine(default.ToString());\n" };
        yield return new object[] { "CS8716", NoTarget, "int y = -default;\nWriteLine(y);\n" };
        yield return new object[] { "CS8310", NoTarget, "int y = 1 + default;\nWriteLine(y);\n" };
        yield return new object[] { "CS8315", NoTarget, "bool b = default == default;\nWriteLine(b);\n" };
        yield return new object[] { "CS8716", NoTarget, "bool b = true;\nbool c = b && default;\nWriteLine(c);\n" };
        yield return new object[] { "CS8716", NoTarget, "bool b = true;\nbool c = default || b;\nWriteLine(c);\n" };
        yield return new object[] { "CS8505", NoTarget, "int x = 1;\nWriteLine(x is default);\n" };
        yield return new object[] { "CS0121", NoArg, "Prelude.WriteLine(default);\n" };
        yield return new object[] { "CS0411", NoArg, "Option<int> o = Prelude.Some(default);\nWriteLine(o.IsSome);\n" };
        yield return new object[] { "CS0815", VoidVar, "var x = F();\nstatic void F() { }\n" };
        yield return new object[] { "CS8209", VoidDiscard, "_ = F();\nstatic void F() { }\n" };
        yield return new object[] { "CS8117", VoidPattern, "if (F() is var x) { }\nstatic void F() { }\n" };
        yield return new object[] { "CS8119", VoidPattern, "switch (F()) { default: break; }\nstatic void F() { }\n" };
        // numeric literals
        yield return new object[] { "CS1013", Number, "int x = 0x;\nWriteLine(x);\n" };
        yield return new object[] { "CS1013", Number, "int x = 0b;\nWriteLine(x);\n" };
        yield return new object[] { "CS1013", Number, "int x = 0x1_;\nWriteLine(x);\n" };
        yield return new object[] { "CS1013", Number, "int x = 0b_;\nWriteLine(x);\n" };
        yield return new object[] { "CS1013", Number, "int x = 1_;\nWriteLine(x);\n" };
        yield return new object[] { "CS1013", Number, "double x = 1_.5;\nWriteLine(x > 0);\n" };
        yield return new object[] { "CS1013", Number, "double x = 1.5_;\nWriteLine(x > 0);\n" };
        yield return new object[] { "CS1013", Number, "double x = 1e_5;\nWriteLine(x > 0);\n" };
        yield return new object[] { "CS0595", Exponent, "double d = 2e+;\nWriteLine(d > 0);\n" };
        yield return new object[] { "CS0595", Exponent, "double d = 1e;\nWriteLine(d > 0);\n" };
        // directives
        yield return new object[] { "CS1576", Line, "#line abc\nWriteLine(1);\n" };
        yield return new object[] { "CS1576", Line, "#line \"a.cs\"\nWriteLine(1);\n" };
        yield return new object[] { "CS1578", Line, "#line 1\"a.cs\"\nWriteLine(1);\n" };
        yield return new object[] { "CS8637", Nullable, "#nullable sometimes\nWriteLine(1);\n" };
        yield return new object[] { "CS8668", Nullable, "#nullable enable everything\nWriteLine(1);\n" };
        yield return new object[] { "CS1038", Region, "#region open\nWriteLine(1);\n" };
        yield return new object[] { "CS1028", EndRegion, "WriteLine(1);\n#endregion\n" };
        yield return new object[] { "CS1040", AfterComment, "/* note */ #nullable enable\nWriteLine(1);\n" };
        // generic declarations
        yield return new object[] { "CS0692", DuplicateTp, "WriteLine(1);\nstatic void F<T, T>(T x) { }\n" };
        yield return new object[] { "CS0692", DuplicateTp, "return 0;\nclass C<T, T> { }\n" };
        yield return new object[] { "CS0694", TpOfType, "return 0;\nclass C<C> { }\n" };
        yield return new object[] { "CS0080", NonGeneric, "WriteLine(1);\nstatic void F() where T : unmanaged { }\n" };
        yield return new object[] { "CS0699", UnknownWhere, "WriteLine(1);\nstatic void F<T>(T x) where U : unmanaged { }\n" };
        yield return new object[] { "CS0409", SecondWhere, "WriteLine(1);\nstatic void F<T>(T x) where T : struct where T : unmanaged { }\n" };
        yield return new object[] { "CS0449", Combined, "WriteLine(1);\nstatic void F<T>(T x) where T : unmanaged, struct { }\n" };
        yield return new object[] { "CS0412", MethodTp, "K.F<int>(1);\nstatic class K { public static void F<T>(int T) { } }\n" };
        yield return new object[] { "CS0412", MethodTp, "K.F<int>(1);\nstatic class K { public static void F<T>(T x) { int T = 1; WriteLine(T); } }\n" };
        // name clashes
        yield return new object[] { "CS0576", Alias, "using N = System.Int32;\nN x = 1;\nWriteLine(x);\nnamespace N { public sealed class Z { } }\n" };
        yield return new object[] { "CS0576", Alias, "using Clash = System.Int32;\nClash x = 1;\nWriteLine(x);\nnamespace Clash.Sub { public sealed class Z { } }\n" };
        yield return new object[] { "CS0576", Alias, "global using Clash = System.Int32;\nClash x = 1;\nWriteLine(x);\nnamespace Clash { public sealed class Z { } }\n" };
        yield return new object[] { "CS0576", Alias, "WriteLine(M.K.F());\nnamespace M\n{\n    using Clash = System.Int32;\n    public static class K { public static Clash F() => 1; }\n    namespace Clash { public sealed class Z { } }\n}\n" };
        yield return new object[] { "CS0576", Alias, "using Clash = M.Helpers;\nWriteLine(Clash.One());\nnamespace M { public static class Helpers { public static int One() => 1; } }\nnamespace Clash { public sealed class Z { } }\n" };
        yield return new object[] { "CS1537", DuplicateAlias, "global using N = System.Int32;\nusing N = System.Int64;\nWriteLine(1);\n" };
        yield return new object[] { "CS9106", ColorColor, "var c = new C(new Color());\nWriteLine(c.Get());\npublic sealed class Color { public static int M(int x) => 1; public int M(long y) => 2; }\npublic sealed class C(Color Color) { public int Get() => Color.M(1); }\n" };
        // constants have their C# type, not the 64 bits they were once folded in
        yield return new object[] { "CS0031", ConstFit, "byte b = (1 << 31) >> 31;\nWriteLine(b);\n" };
        yield return new object[] { "CS0031", ConstFit, "var h = new H();\nWriteLine(h.B);\npublic sealed class H { public byte B = (1 << 31) >> 31; }\n" };
        yield return new object[] { "CS0031", ConstFit, "WriteLine(R());\nstatic byte R() => (1 << 31) >> 31;\n" };
        yield return new object[] { "CS0029", ConstFit, "ReadOnlySpan<byte> s = [(1 << 31) >> 31];\nWriteLine(s[0]);\n" };
        yield return new object[] { "CS0031", ConstFit, "byte b = 1;\nb += (1 << 31) >> 31;\nWriteLine(b);\n" };
        // parentheses that change what C# reads
        yield return new object[] { "CS0023", UlongNegation, "var a = -(9223372036854775808);\nWriteLine(1);\n" };
        yield return new object[] { "CS0201", NotStatement, "int x = 0;\n(x++);\nWriteLine(x);\n" };
        yield return new object[] { "CS0201", NotStatement, "(F());\nstatic void F() { }\n" };
        // a static local function cannot read the hidden `args`
        yield return new object[] { "CS8421", ProgramArguments, "F();\nstatic void F() { WriteLine(args.Length); }\n" };
    }

    [Theory]
    [MemberData(nameof(InvalidCSharp))]
    public Task SelfHost_Round12_InvalidDeclaration_Rejected(string csharpId, string message, string source) =>
        Round12SelfCSharpValidity.RejectAsync(source, csharpId, "VIB000", message);

    [Theory]
    [InlineData("WriteLine(args.Length);\n")]
    [InlineData("static class Program { static void Main(string[] args) { } }\n")]
    public Task SelfHost_Round12_ProgramArguments_PointToEnvArgs(string source) =>
        Round12RuleWitness.RejectAsync(source, "VIB000", ProgramArguments, banned: true);

    [Theory]
    [InlineData("WriteLine(F<int>(Some(3)));\nstatic int F<T>(Option<T> o) where T : unmanaged => o is Some<T>(T x) ? 1 : 0;\n")]
    [InlineData("WriteLine(F<int>(Some(3)));\nstatic int F<T>(Option<T> o) where T : unmanaged => o switch { Some<T>(T x) => 1, _ => 0 };\n")]
    [InlineData("WriteLine(F<int>(Some(3)));\nstatic int F<T>(Option<T> o) where T : unmanaged\n{\n    switch (o)\n    {\n        case Some<T>(T x): return 1;\n        default: return 0;\n    }\n}\n")]
    public Task SelfHost_Round12_GenericPayloadDeclarationPattern_Matches_Stage0(string source) =>
        Round12RuleWitness.RejectAsync(source, "VIB000", GenericPattern, exact: true);

    [Theory]
    [InlineData("var s = System.String.Empty;\nWriteLine(1);\n")]
    [InlineData("using System;\nvar s = String.Empty;\nWriteLine(1);\n")]
    [InlineData("WriteLine(string.Empty.AsUtf8().Length);\n")]
    [InlineData("using static System.String;\nvar s = Empty;\nWriteLine(1);\n")]
    public async Task SelfHost_Round12_StringEmpty_Is_Not_A_Member(string source)
    {
        var check = await Round12RuleWitness.CheckAllAsync(source);
        Assert.Contains("VIB000", check.Stage0);
        Assert.Equal(new[] { "VIB000" }, check.Self);
        Assert.Contains(StringEmpty, check.SelfOutput, System.StringComparison.Ordinal);
    }

    [Theory]
    // void as a return type, synthesized or written
    [InlineData("var c = new C(); c.P = 2; c.Add(1); var s = new S(); s += 3; Local(); K.F(); WriteLine(c.P + s.X);\nstatic void Local() { }\nstatic class K { public static void F() { } }\nclass C { private int _p; public C() { _p = 0; } public int P { get { return _p; } [Mut] set { _p = value; } } [Mut] public void Add(int a) { _p += a; } }\nstruct S { public int X; public void operator +=(int a) { X += a; } }\n")]
    // default where the context gives the type
    [InlineData("int a = default;\nvar b = default(int);\nint c = a > 0 ? 1 : default;\na = default;\nif (a != default) WriteLine(0);\nWriteLine(a + b + c + F(default) + G());\nstatic int F(int x) => x;\nstatic int G() => default;\n")]
    // well formed literals
    [InlineData("int a = 1_000; int b = 0x_1; int c = 0b_1; int d = 1__000; double e = 1_000.5e1_0; double f = .5;\nWriteLine(a + b + c + d);\nWriteLine(e > f);\n")]
    // well formed directives
    [InlineData("#nullable enable\n#nullable disable annotations\n#nullable restore warnings\n#region outer\n#region inner\n#endregion\n#endregion\n#line 100 \"a.cs\"\nWriteLine(1);\n#line default\n#line hidden\n#line (1,1)-(1,5) 10 \"a.cs\"\nWriteLine(2);\n#line 7 // note\n#line default\n")]
    // generic declarations C# accepts
    [InlineData("WriteLine(K.M<int>(1) + P<int>.A());\nstatic class K { public static int M<T>(T x) where T : unmanaged => 1; }\nstatic class P<T> where T : unmanaged { public static int A() => 1; }\n")]
    // patterns C# and Vibranium accept on a generic payload
    [InlineData("WriteLine(F<int>(Some(3)) + G<int>(Some(4)) + H(Some(5)));\nstatic int F<T>(Option<T> o) where T : unmanaged => o is Some<T>(var x) ? 1 : 0;\nstatic int G<T>(Option<T> o) where T : unmanaged => o is Some<T>(_) ? 1 : 0;\nstatic int H(Option<int> o) => o is Some<int>(int x) ? x : 0;\n")]
    // aliases without a clash, and a clashing alias nothing names
    [InlineData("using N = System.Int32;\nN x = 1;\nWriteLine(x);\n")]
    [InlineData("using Clash = System.Int32;\nWriteLine(1);\nnamespace Clash { public sealed class Z { } }\n")]
    // names a type parameter or a property takes before the clashing alias
    [InlineData("using T = System.Int32;\nWriteLine(K.Id<int>(3));\nstatic class K { public static T Id<T>(T x) where T : unmanaged => x; }\nnamespace T { public sealed class Z { } }\n")]
    [InlineData("using N = M.Sub;\nvar h = new Holder();\nWriteLine(h.Get());\npublic readonly struct Inner { public int One() => 1; }\npublic sealed class Holder { private Inner _inner; public Holder() { _inner = new Inner(); } public Inner N => _inner; public int Get() => N.One(); }\nnamespace M.Sub { public sealed class Y { } }\nnamespace N { public sealed class Z { } }\n")]
    // Color Color where parentheses, `global::` or the type arguments settle what `Color` is
    [InlineData("var c = new C(new Color());\nWriteLine(c.Get());\npublic sealed class Color { public static int M(int x) => 1; public int M(long y) => 2; }\npublic sealed class C(Color Color) { public int Get() => (Color).M(1); }\n")]
    [InlineData("var c = new C(new Color());\nWriteLine(c.Get() + c.Other());\npublic sealed class Color { public static int M(int x) => 1; public int M(long y) => 2; public int I() => 3; }\npublic sealed class C(Color Color) { public int Get() => global::Color.M(1); public int Other() => Color.I(); }\n")]
    [InlineData("var c = new C(new Color());\nWriteLine(c.Get());\npublic sealed class Color { public static int M(int x) => 1; public int M<T>(T y) where T : unmanaged => 2; }\npublic sealed class C(Color Color) { public int Get() => Color.M<int>(1); }\n")]
    // Color Color with only static or only instance methods in the group
    [InlineData("var c = new C(new Color());\nWriteLine(c.Get() + c.Other());\npublic sealed class Color { public static int S(int x) => x; public int I(int x) => x + 1; }\npublic sealed class C(Color Color) { public int Get() => Color.S(1); public int Other() => Color.I(1); }\n")]
    // `args` where C# allows it: local functions shadow (C# 8), and a program with its own Main has no parameter
    [InlineData("WriteLine(F(1) + G() + H());\nstatic int F(int args) => args + 1;\nstatic int G() { int args = 2; return args; }\nstatic int H() { { int args = 3; return args; } }\n")]
    [InlineData("static class Program { static void Main() { var args = Env.Args().Unwrap(); WriteLine(args.Count); } }\n")]
    [InlineData("WriteLine(K.F(1));\nstatic class K { public static int F(int args) { return args; } }\n")]
    // the empty string itself
    [InlineData("const string Empty = \"\";\nvar s = \"\";\nWriteLine(s.AsUtf8().Length + Empty.AsUtf8().Length);\n")]
    public async Task SelfHost_Round12_ValidDeclaration_Controls_Accepted(string source)
    {
        var check = await Round12RuleWitness.CheckAllAsync(source);
        Assert.Empty(check.Stage0);
        Assert.Empty(check.Analyzer);
        Assert.True(check.Self.Length == 0, check.SelfOutput);
    }

    // the valid neighbours of the rules above
    [Theory]
    [InlineData("WriteLine(K.Alias);\nWriteLine(K.N.Read());\nWriteLine(K.Pick(1));\nstatic class K\n{\n    private const string S = \"x\";\n    private const int I = 1;\n    public const string Alias = (S);\n    public static int Pick(int x) => x switch { K.I => K.I + 10, _ => 0 };\n    public static class N { public static string Read() { const string a = K.S; return a; } }\n}\n", "x\nx\n11\n")]
    [InlineData("int x = 1;\nuint r = x switch { 1 => 2147483648, _ => 2 };\nbyte b = x switch { 1 => 7, _ => 2 };\nWriteLine(r);\nWriteLine(b);\nWriteLine(F(x switch { 1 => 2147483648, _ => 2 }));\nWriteLine(G(x));\nstatic uint F(uint v) => v;\nstatic uint G(int x) => x switch { 1 => 3000000000, _ => 5 };\n", "2147483648\n7\n2147483648\n3000000000\n")]
    [InlineData("int x = 1;\nvar w = x switch { 1 => 1u, _ => 2u };\nvar v = x switch { 1 => 'a', _ => 65 };\nlong l = x switch { 2 => 1u, _ => -1 };\nWriteLine(w);\nWriteLine(v);\nWriteLine(l);\n", "1\n97\n-1\n")]
    [InlineData("var a = new Acc(); a += [1]; WriteLine(a.V);\nsealed class Acc { public int V; [Mut] public void operator +=(Span<int> s) { V = 1; } }\n", "1\n")]
    [InlineData("WriteLine(A.Run());\nstatic class A\n{\n    private static class N\n    {\n        public const int K = 7;\n        public static int F() => K;\n        public sealed class Box { public int V = 1; }\n    }\n    private enum E { X, Y }\n    public static class M { public static int G() => N.F() + A.N.K + (int)E.Y; }\n    public static int Run() { A.N.Box b = new A.N.Box(); return M.G() + b.V; }\n}\n", "16\n")]
    [InlineData("WriteLine(K.Make().V);\nWriteLine(H.Run());\nWriteLine(Q.F().V);\nWriteLine(G.Id<int>(4));\nVec<Item> items = Pub.Items();\nWriteLine(items.Count);\nstatic class K { public static Box Make() => new Box(); }\nsealed class Box { public int V = 1; }\nsealed class H\n{\n    private sealed class N { public int V = 2; }\n    private static N Make() => new N();\n    public static int Run() => Make().V;\n}\npublic static class Q { internal static Box F() => new Box(); }\npublic static class G { public static Box Id<Box>(Box x) => x; }\npublic sealed class Item { }\npublic static class Pub { public static Vec<Item> Items() => [new Item()]; }\n", "1\n2\n1\n4\n1\n")]
    [InlineData("var v = new P();\nWriteLine(v.get_Y());\nv.Bump();\nWriteLine(v.X);\nstruct P\n{\n    int _x;\n    public int X { get => _x; [Mut] private set => _x = value; }\n    [Mut] public void Bump() { X = X + 3; }\n    public int get_Y() => 2;\n}\n", "2\n3\n")]
    [InlineData("WriteLine(K.Run());\nstatic class K\n{\n    private sealed class N { public Q M() => new Q(); internal Q P2 => new Q(); }\n    private sealed class Q { public int V = 1; }\n    public static int Run() => new N().M().V + new N().P2.V;\n}\n", "2\n")]
    public Task SelfHost_Round12_ValidNeighbours_Run(string source, string expected) => Round12RuleWitness.AcceptAsync(source, expected);
}
