Vec<int> v = [1, 2, 3];
v.Truncate(1);
int i = Id(1);
WriteLine(v[0]);
WriteLine(v[i]);

static int Id(int v) => v;
