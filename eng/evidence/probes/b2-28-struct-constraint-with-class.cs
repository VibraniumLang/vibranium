WriteLine(G(new C()));
static int G<T>(T x) where T : struct => 1;
public sealed class C
{
    public int V;
}
