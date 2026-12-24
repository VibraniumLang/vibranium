Vec<int> v = [4];
WriteLine(Head(ref v));
static int Head(ref Vec<int> v) => v.AsSpan() switch { var s when Write(ref v) => s[0], _ => 0 };
static bool Write(ref Vec<int> v) { Vec<int> w = [7]; v = Move(w); return true; }
