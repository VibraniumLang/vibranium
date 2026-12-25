var s = new S();
WriteLine(s.M(1));
public struct S
{
    public int Pad;
    public readonly string M(long x) => "instance";
}
public static class Ext
{
    public static string M(this S s, int x) => "extension";
}
