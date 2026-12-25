bool c = true;
Make().A += c ? 1 : 2;
WriteLine(1);
static H Make() => new H();
public sealed class H { public Acc A = new Acc(); }
public sealed class Acc { public int Sum; [Mut] public void operator +=(int x) { Sum += x; } }
