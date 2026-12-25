Vec<int> v = [9, 4, 7, 1, 8, 2, 2, 0];
Sort(v.AsSpan());
foreach (var x in v) { Write(x); Write(" "); }
WriteLine();
var m = new Matrix(3);
for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) m[i, j] = i * 3 + j;
var p = Mul(in m, in m);
WriteLine(p[2, 2]); WriteLine(p[0, 1]);
static void Sort(Span<int> a)
{
    if (a.Length < 2) return;
    int pivot = a[a.Length / 2], i = 0, j = a.Length - 1;
    while (i <= j)
    {
        while (a[i] < pivot) i++;
        while (a[j] > pivot) j--;
        if (i <= j) { int t = a[i]; a[i] = a[j]; a[j] = t; i++; j--; }
    }
    if (j > 0) Sort(a[..(j + 1)]);
    if (i < a.Length) Sort(a[i..]);
}
static Matrix Mul(in Matrix a, in Matrix b)
{
    var r = new Matrix(a.N);
    for (int i = 0; i < a.N; i++) for (int j = 0; j < a.N; j++) for (int k = 0; k < a.N; k++) r[i, j] += a[i, k] * b[k, j];
    return r;
}
struct Matrix(int n)
{
    private Vec<int> _d = Zeros(n * n);
    public readonly int N = n;
    public int this[int r, int c] { readonly get => _d[r * N + c]; set => _d[r * N + c] = value; }
    private static Vec<int> Zeros(int n) { var v = new Vec<int>(n); v.Resize(n, 0); return v; }
}
