WriteLine(F());

static int F()
{
    return Make() switch
    {
        Some<Vec<int>>(var v) when Take(v) > 100 => 1,
        Some<Vec<int>>(var w) => w.Count,
        NoneType => 0,
    };
}

static int Take(Vec<int> v) => v.Count;

static Option<Vec<int>> Make()
{
    Vec<int> t = [1, 2, 3];
    return Some(Move(t));
}
