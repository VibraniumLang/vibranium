char c = Char(0xFFFF);
WriteLine(Kind(c));
WriteLine(Kind('a'));
WriteLine(Kind(Char(0x8000)));
ushort u = (ushort)Char(0x9000);
WriteLine(u > 0x8000);
Mode m = (Mode)Id(-1);
WriteLine((int)m);
WriteLine(Name(m));
WriteLine(Name(Mode.Write));
m++;
WriteLine((int)m);
WriteLine(m == Mode.Read);
Mode big = (Mode)Id(int.MaxValue);
big++;
WriteLine((int)big);
WriteLine(Mode.Write > Mode.Read);
WriteLine((long)(Mode)Id(-5));

static int Kind(char ch)
{
    switch (ch)
    {
        case '\uFFFF': return 1;
        case 'a': return 2;
        case '\u8000': return 3;
        default: return 0;
    }
}
static int Name(Mode m) => m switch
{
    Mode.Read => 10,
    Mode.Write => 20,
    _ => 99,
};
static char Char(int v) => (char)v;
static int Id(int v) => v;

public enum Mode { Read = 0, Write = 1 }
