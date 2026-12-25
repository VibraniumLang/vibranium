// Forms SPEC 1 and 2 call supported: unchecked, global::, var _ discards, named arguments in place, scoped parameters.
int big = int.MaxValue;
WriteLine(unchecked(big + 1));
unchecked { big += 2; }
WriteLine(big);
global::System.Console.WriteLine(global::Vibranium.Std.Bytes.Eq("a", "a"));
WriteLine(Sub(a: 9, b: 4));
if (TryHalf(9, out _)) WriteLine("even"); else WriteLine("odd");
WriteLine(Len([1, 2, 3]));
Mode m = (Mode)1; WriteLine((int)m); WriteLine(m == Mode.Write); WriteLine((int)(m | Mode.Exec));
static int Sub(int a, int b) => a - b;
static bool TryHalf(int n, out int half) { half = n / 2; return n % 2 == 0; }
static int Len(scoped ReadOnlySpan<int> s) => s.Length;
enum Mode { Read, Write, Exec }
