WriteLine(F(true));
WriteLine(F(false));

static int F(bool some)
{
    return Make(some) switch
    {
        Some<Vec<int>>(var v) => Take(v),
        NoneType => 0,
        var x => x.IsSome ? 1 : 2,
    };
}

static int Take(Vec<int> v) => v.Count;

static Option<Vec<int>> Make(bool some)
{
    if (!some) return None;
    Vec<int> t = [1, 2, 3];
    return Some(Move(t));
}
