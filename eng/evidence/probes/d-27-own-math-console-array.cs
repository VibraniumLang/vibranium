// System.Math is outside the subset, so a user writes one.
WriteLine(Math.Max(3, 4)); WriteLine(Math.Abs(-5));
WriteLine(Array.Sum([1, 2, 3]));
Console.WriteLine("mine");
WriteLine(Int32.Parse("x"));
static class Math { public static int Max(int a, int b) => a > b ? a : b; public static int Abs(int a) => a < 0 ? -a : a; }
static class Array { public static int Sum(ReadOnlySpan<int> s) { int t = 0; foreach (var x in s) t += x; return t; } }
static class Console { public static void WriteLine(string s) { Write("<"); Write(s); Prelude.WriteLine(">"); } }
static class Int32 { public static int Parse(string s) => 99; }
