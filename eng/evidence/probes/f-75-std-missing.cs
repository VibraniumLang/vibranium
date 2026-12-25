var m = new StrMap<int>(8);
m.Set("a");
WriteLine(m.Get().UnwrapOr(0));
