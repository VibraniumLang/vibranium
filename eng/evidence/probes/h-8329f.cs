var p = new P(1);
WriteLine(1);
readonly struct P(int x) { public readonly int X = x; public void F() { G(ref X); } static void G(ref int x) { } }
