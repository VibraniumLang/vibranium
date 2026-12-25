using var f = File.Create("/tmp/x").Unwrap();
F(ref f);
static void F(ref File x) { }
