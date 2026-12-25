var s = new S(5);
s.P = 7;
WriteLine(s.P);
WriteLine(s.Raw());
public struct S
{
    private int field;
    public S(int v) { field = v; }
    public int P { get { return field; } set { field = value; } }
    public readonly int Raw() => field;
}
