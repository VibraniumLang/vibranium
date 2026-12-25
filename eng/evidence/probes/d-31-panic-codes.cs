Vec<int> v = [1, 2, 3];
int i = v.Count;
WriteLine(v[i - 1]);
var s = v.AsReadOnlySpan();
WriteLine(s.Slice(3).Length);
int zero = v.Count - 3;
if (zero == 0) VibraniumRuntime.Panic("own message");
WriteLine(1 / zero);
