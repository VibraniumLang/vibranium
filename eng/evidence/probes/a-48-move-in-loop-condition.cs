Vec<int> v = [1, 2, 3];
int i = 0;
while (i < 3 && Take(v) > 0) i++;
WriteLine(i);

static int Take(Vec<int> v) => v.Count;
