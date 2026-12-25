// Everyday control flow: do/while, nested break/continue, for with two counters, ternaries, compound assignments.
int total = 0;
for (int i = 0, j = 10; i < j; i++, j--) { if (i % 2 == 0) continue; total += i * j; }
int n = 27, steps = 0;
do { n = n % 2 == 0 ? n / 2 : 3 * n + 1; steps++; } while (n != 1);
WriteLine(total); WriteLine(steps);
int found = -1;
for (int a = 1; a < 50 && found < 0; a++)
{
    for (int b = a; b < 50; b++)
    {
        int c2 = a * a + b * b, c = b;
        while (c * c < c2) c++;
        if (c * c == c2 && a + b + c > 60) { found = a * 10000 + b * 100 + c; break; }
    }
}
WriteLine(found);
uint h = 2166136261;
foreach (var ch in "hash me"u8) { h ^= ch; h *= 16777619; }
WriteLine(h);
long big = 1L << 40; big |= 5; big &= ~1L; big >>= 2; big >>>= 1;
WriteLine(big);
byte wrap = 250; wrap += 10; WriteLine(wrap);
var bits = 0b1010_1010 ^ 0xFF; WriteLine(bits);
