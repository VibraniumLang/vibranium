Vec<int> v = [1, 2, 3, 4];
v[I(0)] += V(10);
WriteLine(v[0]);
int i = 1;
v[i++] += i;
WriteLine(v[1]);
WriteLine(i);
int j = 2;
v[j] = v[j++] * 10 + j;
WriteLine(v[2]);
WriteLine(j);
int m = 5;
m = m++ + ++m;
WriteLine(m);
var c = new Cell(1);
c.N += Touch(in c);
WriteLine(c.N);
v[I(3)]++;
WriteLine(v[3]);

static int I(int i)
{
    WriteLine("I");
    return i;
}
static int V(int x)
{
    WriteLine("V");
    return x;
}
static int Touch(in Cell c) => c.N * 10;

public sealed class Cell(int n)
{
    public int N = n;
}
