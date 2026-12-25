Vec<int> v = [1, 2, 3, 4];
Span<int> s = v[Cut(ref v)..];
WriteLine(s.Length);

static int Cut(ref Vec<int> v)
{
    v = [9];
    return 0;
}
