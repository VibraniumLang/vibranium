Vec<int> v = [1, 2, 3];
int z = 0;
ref int keep = ref z;
foreach (ref var x in v) keep = ref x;
for (int i = 0; i < 1000; i++) v.Add(i);
WriteLine(keep);
