Vec<int> v = [1, 2, 3, 4];
int start = Id(1);
int len = Id(int.MaxValue);
WriteLine(1);
var bad = v.Slice(start, len);
WriteLine(bad[100000]);

static int Id(int v) => v;
