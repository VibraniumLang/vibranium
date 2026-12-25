int b = One();
WriteLine(10 + b switch { 1 => 100, _ => 200 });
WriteLine(-b switch { -1 => 1, _ => 2 });
WriteLine(2 * b switch { 1 => 5, _ => 7 });
static int One() => 1;
