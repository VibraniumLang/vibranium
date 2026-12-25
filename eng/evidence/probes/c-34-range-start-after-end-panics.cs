Vec<int> v = [1, 2, 3, 4];
int a = Id(3);
int b = Id(1);
WriteLine(1);
Span<int> bad = v[a..b];
WriteLine(bad.Length);

static int Id(int v) => v;
