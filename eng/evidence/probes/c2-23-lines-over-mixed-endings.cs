var sb = new StringBuf(16);
sb += "a\r\nb\rc\n\nd\r";
int n = 0;
foreach (var line in sb.Lines())
{
    n++;
    Write(line.Length);
    Write(" ");
}
WriteLine();
WriteLine(n);
foreach (var line in "\n\r\n"u8.Lines()) WriteLine(line.Length);
int empty = 0;
foreach (var line in ""u8.Lines()) empty++;
WriteLine(empty);
foreach (var line in "x"u8.Lines()) WriteLine(line);
var big = new StringBuf(8);
for (int i = 0; i < 1000; i++)
{
    big.Append(i);
    big += (i % 2 == 0) ? "\r\n" : "\n";
}
long sum = 0;
int count = 0;
foreach (var line in big.Lines())
{
    count++;
    if (Bytes.TryParseInt32(line, out int v)) sum += v;
}
WriteLine(count);
WriteLine(sum);
