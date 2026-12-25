var h = new H();
WriteLine(h.N.V);
sealed class C { public int V = 1; }
sealed class H { public readonly C N; public H() { Init(out N); N.V += 1; } static void Init(out C c) => c = new C(); }
