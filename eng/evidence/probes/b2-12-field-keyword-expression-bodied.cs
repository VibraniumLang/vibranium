var s = new S(5);
WriteLine(s.P);
WriteLine(s.Raw());
public struct S
{
    private int field;
    public S(int v) { field = v; }
    public readonly int P => field;
    public readonly int Raw() => field;
}
