// An enum called Unit is ordinary in C# and hides Vibranium.Unit.
var d = new Length(3, Unit.Inch);
WriteLine(d.Mm);
Result<Vibranium.Unit, int> r = Ok();
WriteLine(r.IsOk);
WriteLine(File.Exists("/nothing"));
enum Unit { Millimetre, Inch }
readonly struct Length(int n, Unit u) { public int Mm => u == Unit.Inch ? n * 25 : n; }
