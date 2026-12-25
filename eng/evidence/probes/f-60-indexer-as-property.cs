var v = new P();
WriteLine(v.Item);
struct P { public int this[int i] => i; }
