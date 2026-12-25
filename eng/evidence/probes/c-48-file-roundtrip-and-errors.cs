_ = File.WriteAllText("c48.txt", "h\u00e9\n");
_ = File.AppendAllText("c48.txt", "x");
var bytes = File.ReadAllBytes("c48.txt").Unwrap();
WriteLine(bytes.Count);
var text = File.ReadAllText("c48.txt").Unwrap();
WriteLine(text.Length);
foreach (var line in text.Lines()) WriteLine(line);
_ = File.WriteAllBytes("c48.bin", [0xFF, 0xFE, 0x41]);
WriteLine(Kind(File.ReadAllText("c48.bin")));
WriteLine(Kind(File.ReadAllText("no-such-dir/c48.txt")));
WriteLine(Kind(File.ReadAllText(".")));
WriteLine(File.Exists("."));
WriteLine(File.Exists("c48.txt"));
WriteLine(Kind(File.ReadAllText("c48.txt", 2)));

static int Kind(Result<StringBuf, IoError> r)
{
    if (r.IsErr(out var ok, out var err)) return (int)err.Error.Kind;
    return 1000 + ok.Length;
}
