WriteLine("""
    raw "text" \n
      indented
    """);
WriteLine("""one "" two""");
WriteLine(@"multi
line");
WriteLine(@"c:\tmp\new"".txt");
WriteLine("""a""".AsUtf8().Length);
