F(1);
static class K { public static void G(uint x) { } public static void G(ulong x) { } }
static void F(int x) { K.G(x); }
