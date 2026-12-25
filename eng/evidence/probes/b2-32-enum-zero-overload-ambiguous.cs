WriteLine(O.F(0));
public enum E { A, B }
public static class O
{
    public static string F(E e) => "enum";
    public static string F(long x) => "long";
}
