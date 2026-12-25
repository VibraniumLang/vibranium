var sb = new StringBuf(8);
sb += "a\u00e9";
WriteLine(sb.Length);
sb.Truncate(2);
WriteLine(sb.Length);
