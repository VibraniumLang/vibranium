var root = Build(9);
WriteLine(Count(in root));
var comb = new Quad(0);
var cur = comb.Spine(200000);
WriteLine(cur);

static Quad Build(int depth)
{
    var q = new Quad(depth);
    if (depth == 0) return q;
    q.A = Some(Build(depth - 1));
    q.B = Some(Build(depth - 1));
    q.C = Some(Build(depth - 1));
    q.D = Some(Build(depth - 1));
    return q;
}
static long Count(in Quad q)
{
    long n = 1;
    if (q.A is Some<Quad>(var a)) n += Count(in a);
    if (q.B is Some<Quad>(var b)) n += Count(in b);
    if (q.C is Some<Quad>(var c)) n += Count(in c);
    if (q.D is Some<Quad>(var d)) n += Count(in d);
    return n;
}

public sealed class Quad(int v)
{
    public int V = v;
    public Option<Quad> A = None;
    public Option<Quad> B = None;
    public Option<Quad> C = None;
    public Option<Quad> D = None;
    [Mut]
    public int Spine(int length)
    {
        Option<Quad> spine = None;
        for (int i = 0; i < length; i++)
        {
            var q = new Quad(i);
            q.A = Some(new Quad(-1));
            q.B = Some(new Quad(-2));
            q.C = Some(new Quad(-3));
            q.D = spine.Take();
            spine = Some(q);
        }
        D = spine;
        return length * 4 + 1;
    }
}
