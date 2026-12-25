WriteLine("\x41\x42C");
WriteLine("\x0041BC");
WriteLine(@"a""b\n");
WriteLine("""
    one
      two
    """);
WriteLine("""He said "hi" """);
WriteLine("\e".AsUtf8().Length);
WriteLine("\U0001F600".AsUtf8().Length);
WriteLine("\uD83D\uDE00".AsUtf8().Length);
