WriteLine(O.F(1));
int v = 1;
WriteLine(O.G(v));
uint w = 1;
WriteLine(O.H(w));
byte b = 1;
WriteLine(O.K(b));
char c = 'a';
WriteLine(O.L(c));
WriteLine(O.M(1));
public static class O
{
    public static string F(uint x) => "uint";
    public static string F(long x) => "long";
    public static string G(long x) => "long";
    public static string G(float x) => "float";
    public static string H(long x) => "long";
    public static string H(ulong x) => "ulong";
    public static string K(short x) => "short";
    public static string K(ushort x) => "ushort";
    public static string L(ushort x) => "ushort";
    public static string L(int x) => "int";
    public static string M(byte x) => "byte";
    public static string M(short x) => "short";
}
