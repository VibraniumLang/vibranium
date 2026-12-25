var p = new P();
p.Go();
WriteLine(p.Held.Obj.V);
sealed class C { public int V; [Mut] public void Bump() { V += 1; } }
struct S { public C Obj; public S(C o) { Obj = o; } }
sealed class P { public readonly S Held = new S(new C()); [Mut] public void Go() { Held.Obj.Bump(); } }
