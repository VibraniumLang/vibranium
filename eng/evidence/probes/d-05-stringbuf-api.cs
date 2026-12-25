var s = new StringBuf();
s += "n="; s.Append(42); s.Append(" "); s.Append(-9_000_000_000L); s.Append(' ' == 32);
s.AppendLine(); s.AppendLine("second"); s += "third"u8;
WriteLine(s.Length); Write(in s); WriteLine();
WriteLine(s[0]); WriteLine(s[^1]); WriteLine(s[..2]); WriteLine(s.Slice(2, 2));
foreach (var line in s.Lines()) { Write("["); Write(line); WriteLine("]"); }
WriteLine(s.TryAppend("ok")); WriteLine(s.TryAppend([0xFF])); WriteLine(s.Length);
s.AppendHex(255, 4); s.AppendRune(0x1F600); s.AppendAscii((byte)'!');
WriteLine(in s);
s.Truncate(3); WriteLine(in s); s.Clear(); WriteLine(s.Length);
s.Append(int.MinValue); s += " "; s.Append(long.MinValue);
WriteLine(in s);
