using K = Box;
WriteLine(C.Get());
WriteLine(K.Value());
public static class Box
{
    public static int Value() => 1;
}
public static class C
{
    public static class K
    {
        public static int Value() => 2;
    }
    public static int Get() => K.Value();
}
