WriteLine(MakeBuf(3).Length);
WriteLine(MakeVec(4).Count + MakeVec(5).Count);
if (MakeVec(2).Count > 1) WriteLine("big");
WriteLine(Len(MakeBuf(6)));
WriteLine(MakeVec(3)[2]);
WriteLine(MakeVec(7).AsReadOnlySpan()[6]);
for (int i = 0; i < 100; i++)
{
    if (MakeVec(i + 1).Count == 50) break;
}
WriteLine(MaybeBuf(true) switch { Some<StringBuf>(var b) => b.Length, NoneType => -1 });
WriteLine(MaybeBuf(false) switch { Some<StringBuf>(var b) => b.Length, NoneType => -1 });
WriteLine(First());
var text = MakeText();
foreach (var line in text.Lines())
{
    WriteLine(line);
}

static StringBuf MakeBuf(int n)
{
    var s = new StringBuf(n);
    for (int i = 0; i < n; i++) s += "a";
    return s;
}
static Vec<int> MakeVec(int n)
{
    var v = new Vec<int>(n);
    for (int i = 0; i < n; i++) v.Push(i);
    return v;
}
static int Len(in StringBuf s) => s.Length;
static Option<StringBuf> MaybeBuf(bool some) => some ? Some(MakeBuf(2)) : None;
static int First() => MakeVec(9)[0] + MakeBuf(1).Length;
static StringBuf MakeText()
{
    var s = new StringBuf(8);
    s += "one\ntwo";
    return s;
}
