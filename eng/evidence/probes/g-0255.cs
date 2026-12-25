int n = 1;
if (n > 0) { try { Span<int> s = stackalloc int[1]; } finally { } }
