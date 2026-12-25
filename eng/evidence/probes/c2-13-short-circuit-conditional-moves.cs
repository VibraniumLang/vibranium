for (int round = 0; round < 4; round++)
{
    bool a = round % 2 == 0;
    bool b = round >= 2;
    var v = new Vec<int>(3);
    v.Push(round);
    var w = new StringBuf(2);
    w += "w";
    long r = 0;
    if (a && Eat(v) > 0) r += 1;
    if (b || Chew(w) > 0) r += 10;
    long c = a ? Eat2(round) : 0;
    WriteLine(r + c);
}
WriteLine(Pick(true));
WriteLine(Pick(false));

static long Eat(Vec<int> v) => v.Count;
static long Chew(StringBuf s) => s.Length;
static long Eat2(int k)
{
    var tmp = new Vec<int>(1);
    tmp.Push(k);
    return tmp[0] * 100;
}
static long Pick(bool first)
{
    var x = new StringBuf(1);
    x += "xx";
    var y = new StringBuf(1);
    y += "yyy";
    long got = first ? Chew(x) : Chew(y);
    return got;
}
