var s = new S(1);
WriteLine(s.P);
s.P = 5;
WriteLine(s.P);
public struct S
{
    private int value;
    public S(int v) { this.value = v; }
    public int P
    {
        readonly get { return value; }
        set { this.value = value + 100; }
    }
}
