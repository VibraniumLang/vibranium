WriteLine(Test(1));
WriteLine(Test(2));
WriteLine(Test(3));
WriteLine(Grouped(2));
static bool Test(int x) => x is not 1 or 2;
static bool Grouped(int x) => x is not (1 or 2);
