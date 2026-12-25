// This file has a BOM and Windows line endings; text inside literals keeps them.
/* block
   comment */
#region work
string verbatim = @"a
b";
string raw = """
    c
    d
    """;
WriteLine(verbatim.AsUtf8().Length);
WriteLine(raw.AsUtf8().Length);
#endregion
int count = 0;
foreach (var l in "x\r\ny\rz\n\nend".AsUtf8().Lines()) { count++; WriteLine(l.Length); }
WriteLine(count);
