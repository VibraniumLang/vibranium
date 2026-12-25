WriteLine(new S()[^1]);
struct S { public int Length => 3; public int this[int a, int b] => a + b; }
