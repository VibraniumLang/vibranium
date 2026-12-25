bool c = false;
var r = GetI(out int y) switch { 2 when (c ? 2 : y) > 5 => 2147483648, _ => 2 };
WriteLine(r);
static int GetI(out int v) { v = 16777217; return 2; }
