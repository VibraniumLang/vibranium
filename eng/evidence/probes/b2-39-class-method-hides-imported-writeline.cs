C.Run();
public static class C
{
    public static void WriteLine(long x) => Vibranium.Prelude.WriteLine(x + 1000);
    public static void Run() => WriteLine(5);
}
