for (int k = 0; k < 4; k++)
{
    int r = Make(k) switch
    {
        Ok<StringBuf>(var s) when s.Length > 2 => s.Length,
        Ok<StringBuf> => -1,
        Err<int>(var e) => e,
    };
    WriteLine(r);
}
WriteLine(Opt(true) is Some<StringBuf>(var t) && t.Length == 3);
WriteLine(Opt(false) is Some<StringBuf>);
switch (Opt(true))
{
    case Some<StringBuf>(var u) when u.Length > 10:
        WriteLine(u.Length);
        break;
    case NoneType:
        WriteLine(0);
        break;
    default:
        WriteLine(-5);
        break;
}
int len = Opt(true) switch { Some<StringBuf>(var w) => Keep(w), NoneType => 0 };
WriteLine(len);

static Result<StringBuf, int> Make(int k)
{
    if (k == 3) return Err(77);
    var s = new StringBuf(k + 1);
    for (int i = 0; i <= k; i++) s += "s";
    return Ok(s);
}
static Option<StringBuf> Opt(bool some)
{
    if (!some) return None;
    var s = new StringBuf(3);
    s += "abc";
    return Some(s);
}
static int Keep(StringBuf s) => s.Length * 2;
