int k = One();
var c = k > 5 ? 1 : 3000000000L;
WriteLine(c);
var s = k switch { 5 => 1, _ => 3000000000L };
WriteLine(s);
var t = k > 5 ? 3000000000L : 1;
WriteLine(t + 2147483647);
static int One() => 1;
