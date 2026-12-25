int k = One();
byte b = k switch { 1 => 1, _ => 2 };
WriteLine(b);
static int One() => 1;
