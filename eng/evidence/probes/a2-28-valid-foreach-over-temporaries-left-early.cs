int total = 0;
for (int i = 1; i < 6; i++)
{
    foreach (var x in MakeVec(i))
    {
        if (x == 3) continue;
        if (x == 5) break;
        total += x;
    }
    foreach (var y in new Node(MakeVec(i)).Items.AsReadOnlySpan())
    {
        if (y == 4) break;
        total += y;
    }
}
WriteLine(total);
WriteLine(Find(4));

static int Find(int k)
{
    for (int i = 1; i < 9; i++)
    {
        foreach (var x in MakeVec(i))
        {
            if (x == k) return i;
        }
    }
    return -1;
}

static Vec<int> MakeVec(int a) { Vec<int> v = [a, a + 1, a + 2]; return v; }

public sealed class Node(Vec<int> items) { public Vec<int> Items = items; }
