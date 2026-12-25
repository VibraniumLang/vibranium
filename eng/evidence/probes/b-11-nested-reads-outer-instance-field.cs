WriteLine(new O.I().Get());
WriteLine(new O().X);
public sealed class O
{
    public int X = 5;
    public sealed class I
    {
        public int Y = 9;
        public int Get() => X + Y;
    }
}
