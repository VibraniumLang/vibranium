// A function nobody calls still has to be valid.
WriteLine(1);
static int Unused(Vec<int> v) { Eat(v); return v.Count; }
static void Eat(Vec<int> v) { }
