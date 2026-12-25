WriteLine(F(1));
static int F(int x)
{
    while (true)
    {
        switch (x)
        {
            case 1:
                x = 2;
                break;
            default:
                return x * 10;
        }
    }
}
