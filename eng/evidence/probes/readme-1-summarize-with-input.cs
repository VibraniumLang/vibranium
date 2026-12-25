Seed();
if (Summarize("tasks.log", "summary.txt").IsErr(out var banner, out _)) return 1;
WriteLine(in banner);
return 0;

static Result<StringBuf, IoError> Summarize(string inputPath, string outputPath)
{
    if (File.ReadAllText(inputPath).IsErr(out var text, out var err)) return err;
    var counts = new StrMap<int>(8);
    int urgent = 0;
    foreach (var raw in text.Lines())
    {
        var line = raw.Trim();
        if (line.StartsWith("DONE:")) Bump(ref counts, "done");
        else if (line.StartsWith("TODO:"))
        {
            Bump(ref counts, "todo");
            if (line.EndsWith("!")) urgent++;
        }
    }

    int open = counts.Get("todo") switch { Some<int>(var n) => n, NoneType => 0 };
    var report = new StringBuf(48);
    report += "open=";
    report.Append(open);
    report += " urgent=";
    report.Append(urgent);

    if (File.Create(outputPath).IsErr(out var file, out var createErr)) return createErr;
    using var outLog = file;    // VIB006: linear handle closed exact-once at scope exit
    if (outLog.WriteAll(report[..]).IsErr(out _, out var writeErr)) return writeErr;
    return Ok(Move(report));    // explicit Move(...) transfers StringBuf ownership to caller
}

static void Bump(ref StrMap<int> m, string k) => _ = m.Set(k, m.Get(k).UnwrapOr(0) + 1);
static void Seed()
{
    using var f = File.Create("tasks.log").Unwrap();
    _ = f.WriteAll("TODO: ship!\nDONE: test\nTODO: docs\n"u8);
}
