var m = new StrMap<int>(0);
var key = new StringBuf(16);
for (int round = 0; round < 4; round++)
{
    for (int i = 0; i < 3000; i++)
    {
        key.Clear();
        key += "k\u00e9";
        key.Append(i % 1500);
        m.Set(key.AsUtf8(), i + round);
        if (i % 3 == 0) m.Remove(key.AsUtf8());
    }
}
WriteLine(m.Count);
WriteLine(m.EntryCount);
long sum = 0;
int live = 0;
for (int e = 0; e < m.EntryCount; e++)
{
    if (!m.IsLive(e)) continue;
    live++;
    sum += m.ValueAt(e) * 7 + m.KeyAt(e).Length;
}
WriteLine(live);
WriteLine(sum);
WriteLine(m.Get("k\u00e91499").UnwrapOr(-1));
WriteLine(m.Get("k\u00e9999").UnwrapOr(-1));
WriteLine(m.Contains("k\u00e9"));
m.Set("", 42);
m.Set("a\0b"u8, 43);
WriteLine(m.Get("").UnwrapOr(-1));
WriteLine(m.Get("a\0b"u8).UnwrapOr(-1));
WriteLine(m.Get("a"u8).UnwrapOr(-1));
WriteLine(m.Set("", 44).UnwrapOr(-1));
m.Clear();
WriteLine(m.Count);
WriteLine(m.Get("").IsSome);
m.Set("again", 1);
WriteLine(m.Get("again").UnwrapOr(-1));
WriteLine(m.Remove("again").UnwrapOr(-1));
WriteLine(m.Remove("again").IsSome);
WriteLine(m.Count);
