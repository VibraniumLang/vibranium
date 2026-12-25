WriteLine(G(new P()));
static int F<T>(T a) where T : IDisposable => 1;
static int G<T>(T a) => F(a);
struct P { }
