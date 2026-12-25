Console.Write((sbyte)-1); Console.Write(' ' == 'x'); Console.WriteLine();
Console.WriteLine((byte)200); Console.WriteLine((short)-300); Console.WriteLine((ushort)65535);
Console.WriteLine(uint.MaxValue); Console.WriteLine(ulong.MaxValue); Console.WriteLine(long.MinValue);
Console.WriteLine("caf\u00e9 \U0001F600 \x41\e[0m"); Console.WriteLine("a\0b".AsUtf8().Length);
Console.WriteLine("""raw "quoted" text"""); Console.WriteLine(@"C:\dir ""x""");
Console.WriteLine("""
    two
      lines
    """);
Stdio.WriteErr("err\n"); Stdio.WriteOut("out\n"u8);
WriteLine('a' + 1); WriteLine((char)66 == 'B');
