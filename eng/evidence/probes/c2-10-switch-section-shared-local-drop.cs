long total = 0;
for (int i = 0; i < 6; i++)
{
    switch (i % 3)
    {
        case 0:
            var s = new StringBuf(2);
            s += "ab";
            total += s.Length;
            break;
        case 1:
            s = new StringBuf(3);
            s += "abc";
            s = new StringBuf(4);
            s += "abcd";
            total += s.Length * 10;
            break;
        default:
            if (i > 100)
            {
                s = new StringBuf(1);
                total += s.Length;
            }
            total += 100;
            break;
    }
}
WriteLine(total);
WriteLine(Again(0));
WriteLine(Again(1));
WriteLine(Again(2));

static int Again(int k)
{
    switch (k)
    {
        case 0:
            var v = new Vec<int>(4);
            v.Push(1);
            if (v.Count > 0) return v[0];
            break;
        case 1:
            v = new Vec<int>(2);
            v.Push(2);
            v.Push(3);
            return v.Count;
    }
    return -1;
}
