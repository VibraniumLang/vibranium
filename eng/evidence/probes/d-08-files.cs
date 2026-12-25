// A normal session with files: write, append, read back, read a directory, a missing file and a bad path.
if (File.WriteAllText("/tmp/vib-audit-d-08.txt", "one\r\ntwo\n").IsErr(out _, out _)) return 1;
if (File.AppendAllText("/tmp/vib-audit-d-08.txt", "three"u8).IsErr(out _, out _)) return 2;
if (File.ReadAllText("/tmp/vib-audit-d-08.txt").IsErr(out var text, out _)) return 3;
WriteLine(text.Length);
foreach (var l in text.Lines()) WriteLine(l);
{
    if (File.OpenAppend("/tmp/vib-audit-d-08.txt").IsErr(out var f, out _)) return 4;
    using var log = f;
    if (log.WriteAll("\n4").IsErr(out _, out _)) return 5;
    if (log.SyncAll().IsErr(out _, out _)) return 6;
}
if (File.OpenRead("/tmp/vib-audit-d-08.txt").IsErr(out var r, out _)) return 7;
using var input = r;
Vec<byte> buf = [0, 0, 0, 0];
int total = 0;
while (true)
{
    if (input.Read(buf.AsSpan()).IsErr(out var got, out _)) return 8;
    if (got == 0) break;
    total += got;
}
WriteLine(total);
Show("/tmp"); Show("/tmp/vib-audit-no-such-file"); Show(""); Show("/tmp/vib-audit-d-08.txt/x"); Show("a\0b"); Show("/tmp/");
WriteLine(File.Exists("/tmp")); WriteLine(File.Exists("/tmp/../tmp/./vib-audit-d-08.txt"));
WriteLine(File.Exists("/dev/null"));
return 0;
static void Show(string path)
{
    if (File.ReadAllBytes(path).IsErr(out var data, out var e)) WriteLine(e.Error.KindName()); else WriteLine(data.Count);
}
