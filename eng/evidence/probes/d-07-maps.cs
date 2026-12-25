var m = new StrMap<int>(1);
string text = "the cat the dog the end cat";
int start = 0;
var bytes = text.AsUtf8();
for (int i = 0; i <= bytes.Length; i++)
{
    if (i < bytes.Length && bytes[i] != (byte)' ') continue;
    var word = bytes.Slice(start, i - start);
    _ = m.Set(word, m.Get(word).UnwrapOr(0) + 1);
    start = i + 1;
}
_ = m.Remove("dog");
WriteLine(m.Contains("dog")); WriteLine(m.Count);
for (int e = 0; e < m.EntryCount; e++)
{
    if (!m.IsLive(e)) continue;
    Write(m.KeyAt(e)); Write("="); WriteLine(m.ValueAt(e));
}
var im = new IntMap<double>(2);
for (int i = -50; i < 50; i++) _ = im.Set(i * 1_000_000_007L, i / 2.0);
int hits = 0;
for (int i = -50; i < 50; i++) if (im.Get(i * 1_000_000_007L) is Some<double>(var d) && d == i / 2.0) hits++;
WriteLine(hits);
WriteLine(im.Remove(0).IsSome); WriteLine(im.Remove(0).IsSome); WriteLine(im.Count);
var names = new Interner(4);
int a = names.Intern("alpha"), b = names.Intern("beta"), c = names.Intern("alpha"u8);
WriteLine(a == c); WriteLine(a == b); WriteLine(names.Text(b)); WriteLine(names.Count);
