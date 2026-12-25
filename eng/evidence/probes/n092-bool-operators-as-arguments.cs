bool a = true;
bool b = false;
F(a & b);
F(a | b);
F(a ^ b);
static void F(bool x) => WriteLine(x);
