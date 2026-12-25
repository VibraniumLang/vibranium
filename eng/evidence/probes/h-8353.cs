Span<int> s = default;
if (true) { s = stackalloc int[1]; }
WriteLine(s.Length);
