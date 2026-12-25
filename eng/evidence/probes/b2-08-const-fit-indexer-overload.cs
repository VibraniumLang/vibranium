var t = new T();
WriteLine(t[(1 << 31) >> 31]);
public struct T
{
    public int Pad;
    public readonly long this[byte i] => i + 1000;
    public readonly long this[long i] => i;
}
