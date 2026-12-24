int item = 4;
WriteLine(F(in item));
[return: LifetimeOf("x" + default(string))] static ref readonly int F(in int value) => ref value;
