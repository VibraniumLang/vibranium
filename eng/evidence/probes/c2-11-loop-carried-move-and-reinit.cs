var buf = new StringBuf(1);
long eaten = 0;
for (int i = 0; i < 40; i++)
{
    if (i % 4 == 0)
    {
        eaten += Eat(buf);
        buf = new StringBuf(1);
        continue;
    }
    if (i % 4 == 1)
    {
        buf += "x";
        continue;
    }
    if (i == 39)
    {
        eaten += Eat(buf);
        break;
    }
    buf.Append(i);
}
WriteLine(eaten);
var node = new Node(1);
int j = 0;
while (j < 10)
{
    if (j % 3 == 2)
    {
        eaten += Take(node);
        node = new Node(j);
    }
    else
    {
        node.V += j;
    }
    j++;
}
WriteLine(eaten);
WriteLine(node.V);

static long Eat(StringBuf s) => s.Length;
static long Take(Node n) => n.V;

public sealed class Node(long v)
{
    public long V = v;
    public Vec<int> Extra = new Vec<int>(2);
}
