WriteLine(Box<int>.F(3));
public static class Box<T> { public static int F(int x) { static int L(int a) => a + 1; return L(x); } }
