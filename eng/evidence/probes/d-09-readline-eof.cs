// Input ends at once, or gives lines: an ordinary read loop must end and not hang.
int lines = 0;
while (true)
{
    if (ReadLine().IsErr(out var got, out var e)) { WriteLine(e.Error.KindName()); return 1; }
    if (got.IsNone(out var line)) break;
    lines++;
    WriteLine(in line);
}
WriteLine(lines);
var again = new StringBuf();
WriteLine(TryReadLine(ref again).UnwrapOr(true));
return 0;
