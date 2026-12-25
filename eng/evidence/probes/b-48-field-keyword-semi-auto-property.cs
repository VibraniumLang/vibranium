var s = new S();
s.P = 3;
WriteLine(s.P);
s.P = 8;
WriteLine(s.P);
public struct S
{
    public int P { get { return field; } set { field = value * 2; } }
}
