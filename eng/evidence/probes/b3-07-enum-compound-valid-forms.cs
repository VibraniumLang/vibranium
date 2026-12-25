E e = E.C;
e -= 1;
WriteLine((int)e);
e += 1;
WriteLine((int)e);
e -= E.A;
WriteLine((int)e);
e |= E.B;
WriteLine((int)e);
e ^= E.B;
WriteLine((int)e);
e &= E.B;
WriteLine((int)e);
public enum E { A, B, C, D }
