const double NaNConst = 0.0 / 0.0;
double z = Zero();
double n = z / z;
WriteLine(n < 1.0);
WriteLine(n >= 1.0);
WriteLine(!(n < 1.0));
WriteLine(n == n);
WriteLine(n != n);
WriteLine(n == NaNConst);
WriteLine(n is NaNConst);
WriteLine(n is not NaNConst);
double negZero = -z;
WriteLine(negZero == 0.0);
WriteLine(negZero is 0.0);
WriteLine(Classify(n));
WriteLine(Classify(0.0));
WriteLine(Classify(negZero));
WriteLine(Classify(2.5));
float fn = (float)n;
WriteLine(fn != fn);
WriteLine(fn > 0f || fn <= 0f);
double inf = 1.0 / z;
WriteLine(inf > double.MaxValue);
WriteLine(-inf < double.MinValue);
WriteLine(inf - inf != inf - inf);

static double Zero() => 0.0;
static int Classify(double d)
{
    switch (d)
    {
        case 0.0: return 0;
        case NaNConst: return 99;
        case 2.5: return 25;
        default: return -1;
    }
}
