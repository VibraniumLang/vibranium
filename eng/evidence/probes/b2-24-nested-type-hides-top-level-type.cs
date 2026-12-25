WriteLine(O.Get());
public struct Inner
{
    public int V;
    public Inner(int v) { V = 1; }
}
public static class O
{
    public struct Inner
    {
        public int V;
        public Inner(int v) { V = 2; }
    }
    public static int Get() => new Inner(0).V;
}
