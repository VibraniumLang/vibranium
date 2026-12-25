Vec<int> v = [1, 2, 3];
WriteLine(v.AsSpan(1).Length);
WriteLine("abc".AsUtf8(1).Length);
WriteLine("abc".Slice(1, 2, 3).Length);
