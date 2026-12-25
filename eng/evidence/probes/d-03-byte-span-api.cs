// ByteSpanExtensions with string, span and byte arguments, on ReadOnlySpan<byte> and Span<byte>.
var t = "  key: value: x  ".AsUtf8();
WriteLine(t.Trim()); WriteLine(t.TrimStart().Length); WriteLine(t.TrimEnd().Length);
var k = t.Trim();
WriteLine(k.StartsWith("key")); WriteLine(k.EndsWith("x")); WriteLine(k.Contains("value")); WriteLine(k.Contains((byte)'z'));
WriteLine(k.IndexOf(": ")); WriteLine(k.IndexOf((byte)'v')); WriteLine(k.LastIndexOf((byte)':'));
WriteLine(k.IndexOf(""u8)); WriteLine(k.IndexOf("nothing"));
WriteLine(k.SequenceEqual("key: value: x")); WriteLine(k[..3].SequenceEqual("key"u8));
Vec<byte> own = [104, 105, 32];
Span<byte> m = own.AsSpan();
WriteLine(m.StartsWith("hi"u8)); WriteLine(m.IndexOf((byte)105)); WriteLine(m.Contains((byte)33));
WriteLine(Bytes.EqIgnoreAsciiCase("AbC", "aBc"));
WriteLine(Utf8.IsValid([0xC3, 0x28])); WriteLine(Utf8.IsValid("caf\u00e9"));
WriteLine(Bytes.LastIndexOfByte("a/b/c", (byte)'/'));
return 0;
