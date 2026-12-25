var interner = new Interner(4);
var sb = new StringBuf(8);
long idSum = 0;
for (int i = 0; i < 6000; i++)
{
    sb.Clear();
    sb += "w";
    sb.Append(i % 2500);
    if (i % 5 == 0) sb += "\u00e9";
    idSum += interner.Intern(sb.AsUtf8());
}
WriteLine(interner.Count);
WriteLine(idSum);
int a = interner.Intern("w7");
int b = interner.Intern("w7"u8);
WriteLine(a == b);
WriteLine(interner.Text(a));
WriteLine(interner.Text(0));
WriteLine(interner.Text(interner.Count - 1));
int e = interner.Intern("");
WriteLine(interner.Text(e).Length);
WriteLine(interner.Intern("") == e);
long lenSum = 0;
for (int id = 0; id < interner.Count; id++) lenSum += interner.Text(id).Length;
WriteLine(lenSum);
