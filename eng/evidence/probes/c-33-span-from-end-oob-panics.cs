ReadOnlySpan<byte> s = "abc"u8;
int k = Id(4);
WriteLine(1);
WriteLine(s[^k]);
WriteLine(2);

static int Id(int v) => v;
