WriteLine(K.Make().V);
WriteLine(H.Run());
WriteLine(Q.F().V);
WriteLine(G.Id<int>(4));
Vec<Item> items = Pub.Items();
WriteLine(items.Count);
static class K { public static Box Make() => new Box(); }
sealed class Box { public int V = 1; }
sealed class H
{
    private sealed class N { public int V = 2; }
    private static N Make() => new N();
    public static int Run() => Make().V;
}
public static class Q { internal static Box F() => new Box(); }
public static class G { public static Box Id<Box>(Box x) => x; }
public struct Item { public int V; }
public static class Pub { public static Vec<Item> Items() => [new Item()]; }
