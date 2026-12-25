// int.TryParse / long.TryParse agree with .NET's own answers for these inputs.
P("5"); P("+5"); P("-5"); P(" 12 "); P("\t7\n"); P(""); P(" "); P("-"); P("+"); P("1 2"); P("0x10"); P("1,000"); P("007");
P("2147483647"); P("2147483648"); P("-2147483648"); P("-2147483649"); P("5\0"); P("5\0\0 "); P("--1"); P("\u0665"); P("1_000");
WriteLine(long.TryParse("9223372036854775807", out long big)); WriteLine(big);
WriteLine(long.TryParse("9223372036854775808", out var over)); WriteLine(over);
static void P(string t)
{
    Write(int.TryParse(t, out var n)); Write(" "); Write(n);
    Write(" "); WriteLine(Bytes.ParseInt(t).UnwrapOr(-99));
}
