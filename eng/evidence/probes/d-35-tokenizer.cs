// A small calculator: struct tokens, a class parser, recursion, Result errors.
Run("1 + 2 * 3"); Run("(4 - 1) * -5"); Run("7 / 0"); Run("2 * (3 + "); Run("9 $ 1");
static void Run(string src)
{
    var p = new Parser(src.AsUtf8().Length);
    if (p.Expr(src).IsErr(out var v, out var e)) { Write("error "); WriteLine((int)e.Error); return; }
    if (p.Pos != src.AsUtf8().Length) { WriteLine("trailing"); return; }
    WriteLine(v);
}
enum Why { Unexpected = 1, DivideByZero, End }
class Parser(int length)
{
    public int Pos = 0;
    [Mut] private byte Peek(string s)
    {
        var t = s.AsUtf8();
        while (Pos < length && t[Pos] == (byte)' ') Pos++;
        return Pos < length ? t[Pos] : (byte)0;
    }
    [Mut] public Result<int, Why> Expr(string s)
    {
        if (Term(s).IsErr(out var left, out var e)) return e;
        while (true)
        {
            byte op = Peek(s);
            if (op != (byte)'+' && op != (byte)'-') return Ok(left);
            Pos++;
            if (Term(s).IsErr(out var right, out var e2)) return e2;
            left = op == (byte)'+' ? left + right : left - right;
        }
    }
    [Mut] private Result<int, Why> Term(string s)
    {
        if (Atom(s).IsErr(out var left, out var e)) return e;
        while (true)
        {
            byte op = Peek(s);
            if (op != (byte)'*' && op != (byte)'/') return Ok(left);
            Pos++;
            if (Atom(s).IsErr(out var right, out var e2)) return e2;
            if (op == (byte)'/' && right == 0) return Err(Why.DivideByZero);
            left = op == (byte)'*' ? left * right : left / right;
        }
    }
    [Mut] private Result<int, Why> Atom(string s)
    {
        byte c = Peek(s);
        if (c == 0) return Err(Why.End);
        if (c == (byte)'-') { Pos++; if (Atom(s).IsErr(out var inner, out var e)) return e; return Ok(-inner); }
        if (c == (byte)'(')
        {
            Pos++;
            if (Expr(s).IsErr(out var v, out var e)) return e;
            if (Peek(s) != (byte)')') return Err(Why.End);
            Pos++;
            return Ok(v);
        }
        int n = 0, start = Pos;
        var t = s.AsUtf8();
        while (Pos < length && t[Pos] >= (byte)'0' && t[Pos] <= (byte)'9') { n = n * 10 + (t[Pos] - '0'); Pos++; }
        if (Pos == start) return Err(Why.Unexpected);
        return Ok(n);
    }
}
