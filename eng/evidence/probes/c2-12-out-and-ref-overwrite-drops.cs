var sb = new StringBuf(4);
sb += "old";
Fill(out sb, 3);
WriteLine(sb.Length);
Reset(ref sb);
WriteLine(sb.Length);
Fill(out var fresh, 5);
WriteLine(fresh.Length);
var h = new Holder();
Fill(out h.Buf, 7);
WriteLine(h.Buf.Length);
Fill(out h.Buf, 2);
WriteLine(h.Buf.Length);
Vec<long> v = [1, 2, 3];
Grow(ref v, 100);
WriteLine(v.Count);
Replace(ref v);
WriteLine(v.Count);
var n = new Node(1);
MakeNode(out n, 9);
WriteLine(n.V);

static void Fill(out StringBuf s, int k)
{
    s = new StringBuf(k);
    for (int i = 0; i < k; i++) s += "z";
}
static void Reset(ref StringBuf s) => s = new StringBuf(0);
static void Grow(ref Vec<long> v, int k)
{
    for (int i = 0; i < k; i++) v.Push(i);
}
static void Replace(ref Vec<long> v) => v = [7];
static void MakeNode(out Node n, int x) => n = new Node(x);

public sealed class Holder
{
    public StringBuf Buf = new StringBuf(1);
}
public sealed class Node(int v)
{
    public int V = v;
    public Vec<int> Data = new Vec<int>(8);
}
