WriteLine(K.Alias);
WriteLine(K.N.Read());
WriteLine(K.Pick(1));
static class K
{
    private const string S = "x";
    private const int I = 1;
    public const string Alias = (S);
    public static int Pick(int x) => x switch { K.I => K.I + 10, _ => 0 };
    public static class N { public static string Read() { const string a = K.S; return a; } }
}
