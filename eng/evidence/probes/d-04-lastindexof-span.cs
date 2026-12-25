// SPEC 3.5 names LastIndexOf<byte> among the aliased members without saying that only the byte form exists.
var k = "a: b: c"u8;
WriteLine(k.LastIndexOf(": "u8));
