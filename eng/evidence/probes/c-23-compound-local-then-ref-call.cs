int k = 0;
k += K(ref k);
WriteLine(k);

static int K(ref int k)
{
    k = 100;
    return 1;
}
