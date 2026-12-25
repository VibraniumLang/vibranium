// The program's own Range and Index, beside slicing syntax.
var r = new Range(2, 9);
WriteLine(r.Size);
Index i = Index.Of(4);
WriteLine(i.Value);
Vec<int> v = [1, 2, 3, 4];
WriteLine(v[1..3].Length); WriteLine(v[^1]);
readonly struct Range(int lo, int hi) { public int Size => hi - lo; }
readonly struct Index(int value) { public int Value => value; public static Index Of(int v) => new Index(v); }
