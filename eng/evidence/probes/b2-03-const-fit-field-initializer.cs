var h = new H();
WriteLine(h.B);
public sealed class H
{
    public byte B = (1 << 31) >> 31;
}
