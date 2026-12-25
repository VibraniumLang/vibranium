var s = new S(5);
WriteLine(s[10]);
WriteLine(s.P);
public struct S
{
    private int field;
    public S(int v) { field = v; }
    public readonly int this[int i] { get { return field + i; } }
    public readonly int P { get { return this.field + @field; } }
}
