WriteLine(F().Length);
static Span<int> F() { Span<int> s = stackalloc int[2]; return s; }
