Span<byte> b = [(byte)'a', (byte)'b'];
WriteLine(F(in b));
static int F(in Span<byte> s) => s.StartsWith("ab") ? 1 : 0;
