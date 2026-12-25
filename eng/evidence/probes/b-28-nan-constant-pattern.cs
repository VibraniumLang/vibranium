const double NaN = 0.0 / 0.0;
double z = Zero();
double n = z / z;
WriteLine(n is NaN);
WriteLine(n == NaN);
WriteLine(n is not NaN);
double nz = -z;
WriteLine(nz is 0.0);
switch (n)
{
    case NaN: WriteLine(1); break;
    default: WriteLine(2); break;
}
WriteLine(n switch { NaN => 10, _ => 20 });
static double Zero() => 0.0;
