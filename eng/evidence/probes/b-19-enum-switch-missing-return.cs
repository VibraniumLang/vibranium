WriteLine(F(E.A));
WriteLine(F((E)7));
static int F(E e)
{
    switch (e)
    {
        case E.A: return 1;
        case E.B: return 2;
    }
}
public enum E { A, B }
