Vec<int> x = [1, 2, 3];
WriteLine(Cut(x.AsSpan()));
static int Cut(Span<int> cur)
{
    Span<int> head = cur;
    cur = head[1..];
    head[0] = 9;
    return cur[0];
}
