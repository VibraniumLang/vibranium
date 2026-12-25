int x;
if (!(T(0) || Get(out x)))
{
    WriteLine(x);
}
else
{
    WriteLine(-1);
}
static bool T(int k) => k > 0;
static bool Get(out int v)
{
    v = 7;
    return false;
}
