int item = 4;
WriteLine(F(in item));
[return: LifetimeOf(new string[] { "x"! })] static ref readonly int F(in int value) => ref value;
