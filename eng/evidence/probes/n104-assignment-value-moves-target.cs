Vec<int> a = [1];
Vec<int> b = [2];
var c = (b = a);
WriteLine(b.Count + c.Count);
