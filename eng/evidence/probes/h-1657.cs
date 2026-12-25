Vec<int> v = [1];
foreach (var x in v) F(ref x);
static void F(ref int x) { }
