long total = 0;
for (int i = 0; i < 50; i++)
{
    var v = new Vec<long>(2);
    var sb = new StringBuf(1);
    v.Push(i);
    sb += "x";
    if (i % 7 == 0) continue;
    var node = new Node(i);
    if (i % 11 == 0)
    {
        total += Consume(node);
        continue;
    }
    if (i == 45) break;
    total += v[0] + sb.Length + node.V;
}
WriteLine(total);
WriteLine(Search(10));
WriteLine(Search(-1));
WriteLine(CondMove(true));
WriteLine(CondMove(false));

static long Consume(Node n) => n.V * 1000;

static int Search(int target)
{
    for (int a = 0; a < 5; a++)
    {
        var outer = new Vec<int>(4);
        outer.Push(a);
        for (int b = 0; b < 5; b++)
        {
            var inner = new StringBuf(8);
            inner.Append(b);
            if (a * 5 + b == target) return outer[0] * 100 + inner.Length;
        }
    }
    return -1;
}

static long CondMove(bool give)
{
    var n = new Node(7);
    var keep = new Vec<int>(1);
    keep.Push(1);
    long r = 0;
    if (give) r = Consume(n);
    else r = keep.Count;
    return r;
}

public sealed class Node(long v)
{
    public long V = v;
    public Vec<long> Payload = new Vec<long>(3);
}
