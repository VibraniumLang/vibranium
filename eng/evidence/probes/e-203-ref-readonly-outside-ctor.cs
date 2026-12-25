var h = new H();
h.Reset();
sealed class C { }
sealed class H { public readonly C N = new C(); public void Reset() { Set(ref N); } static void Set(ref C c) => c = new C(); }
