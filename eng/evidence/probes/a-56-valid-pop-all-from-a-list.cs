Option<Node> stack = None;
for (int i = 1; i < 5; i++) stack = Some(new Node(i, stack.Take()));
int last = 0;
while (stack.Take() is Some<Node>(var n))
{
    last = last * 10 + n.V;
    stack = n.Next.Take();
}
WriteLine(last);
WriteLine(stack.IsSome);

public sealed class Node(int v, Option<Node> next)
{
    public int V = v;
    public Option<Node> Next = next;
}
