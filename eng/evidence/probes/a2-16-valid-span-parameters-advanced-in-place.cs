Vec<int> v = [5, 3, 9, 1, 7, 2];
Sort(v.AsSpan());
foreach (var x in v) WriteLine(x);
Vec<byte> t = [49, 50, 44, 51, 44, 52, 53];
WriteLine(Total(t.AsReadOnlySpan()));

static void Sort(Span<int> s)
{
    while (s.Length > 1)
    {
        int p = Partition(s);
        Sort(s[..p]);
        s = s[(p + 1)..];
    }
}

static int Partition(Span<int> s)
{
    int last = s[^1];
    int k = 0;
    for (int i = 0; i < s.Length - 1; i++)
    {
        if (s[i] < last)
        {
            int a = s[i];
            s[i] = s[k];
            s[k] = a;
            k++;
        }
    }
    s[^1] = s[k];
    s[k] = last;
    return k;
}

static int Total(ReadOnlySpan<byte> s)
{
    int total = 0;
    while (!s.IsEmpty)
    {
        int n = 0;
        while (n < s.Length && s[n] != 44) n++;
        ReadOnlySpan<byte> head = s[..n];
        s = n < s.Length ? s[(n + 1)..] : default;
        total += Number(head);
    }
    return total;
}

static int Number(ReadOnlySpan<byte> s)
{
    int n = 0;
    do
    {
        n = n * 10 + s[0] - 48;
        s = s[1..];
    } while (s.Length > 0);
    return n;
}
