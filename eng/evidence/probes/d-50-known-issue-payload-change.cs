// KNOWN-ISSUES says: every compiler accepts this and the change is lost; the workaround keeps it.
var some = Some(new Cnt(1));
some.Value.Bump();
WriteLine(some.Value.N);
var c = some.Value; c.Bump(); some = Some(c);
WriteLine(some.Value.N);
struct Cnt(int n) { public int N = n; public void Bump() => N++; }
