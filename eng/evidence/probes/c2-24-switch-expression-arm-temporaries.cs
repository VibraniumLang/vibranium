for (int k = 0; k < 4; k++)
{
    var s = k switch
    {
        0 => Text("zero"),
        1 => Join(Text("o"), Text("ne")),
        2 => Pick(k, Text("keep"), Text("drop")),
        _ => new StringBuf(0),
    };
    WriteLine(in s);
    WriteLine(s.Length);
}
var chosen = Choose(true);
WriteLine(chosen.Count);
chosen = Choose(false);
WriteLine(chosen.Count);

static StringBuf Text(string t)
{
    var s = new StringBuf(4);
    s += t;
    return s;
}
static StringBuf Join(StringBuf a, StringBuf b)
{
    a.Append(b.AsUtf8());
    return a;
}
static StringBuf Pick(int k, StringBuf a, StringBuf b) => k % 2 == 0 ? a : b;
static Vec<int> Choose(bool big)
{
    var small = new Vec<int>(1);
    small.Push(1);
    var large = new Vec<int>(3);
    large.Push(1);
    large.Push(2);
    large.Push(3);
    return big ? large : small;
}
