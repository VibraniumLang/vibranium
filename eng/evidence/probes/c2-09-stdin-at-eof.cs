var first = ConsoleIo.ReadLine();
WriteLine(Kind(first));
var second = ConsoleIo.ReadLine();
WriteLine(Kind(second));
var line = new StringBuf(4);
line += "stale";
var r = ConsoleIo.TryReadLine(ref line);
WriteLine(r.IsOk);
WriteLine(r.UnwrapOr(true));
WriteLine(line.Length);
var neg = ConsoleIo.TryReadLine(ref line, -1);
WriteLine(neg.IsOk);

static int Kind(Result<Option<StringBuf>, IoError> r)
{
    if (r.IsErr(out var ok, out var err)) return -(int)err.Error.Kind;
    return ok.IsSome ? 1 : 0;
}
