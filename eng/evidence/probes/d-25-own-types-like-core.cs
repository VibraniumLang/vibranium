// Non-generic types whose names Vibranium.Core uses for generic ones.
var a = new Vec(3, 4);
WriteLine(a.Dot(a));
Span s = new Span(5, 2);
WriteLine(s.End);
WriteLine((int)Option.Loud);
var res = new Result(true, 8);
WriteLine(res.Code);
Vec<int> real = [1];
Option<int> none = None;
WriteLine(real.Count); WriteLine(none.IsSome);
readonly struct Vec(int x, int y) { public int X => x; public int Dot(Vec o) => x * o.X + y * y; }
readonly struct Span(int start, int length) { public int End => start + length; }
enum Option { Quiet, Loud }
readonly struct Result(bool ok, int code) { public bool Good => ok; public int Code => code; }
