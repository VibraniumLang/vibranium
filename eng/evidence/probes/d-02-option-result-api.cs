// Option/Result members of SPEC 3.5, on Copy and on owned payloads.
Option<int> a = Some(5);
Option<int> n = None;
WriteLine(a.IsSome); WriteLine(a.IsEmpty); WriteLine(n.IsEmpty);
WriteLine(a.Unwrap()); WriteLine(n.UnwrapOr(7)); WriteLine(n.UnwrapOrDefault()); WriteLine(a.Expect("no"));
ref int slot = ref a.UnwrapMut();
slot += 1;
WriteLine(a.Unwrap());
WriteLine(Half(10).Unwrap()); WriteLine(Half(3).IsOk); WriteLine(Half(3).UnwrapOr(-3)); WriteLine(Half(3).UnwrapOrDefault());
Option<Node> o = Some(new Node(1));
var old = o.Replace(Some(new Node(2)));
if (old.IsNone(out var node)) return 1;
WriteLine(node.V);
var taken = o.Take();
WriteLine(o.IsSome);
WriteLine(taken.IsSome);
o.AsMut().Set(taken);
if (o.AsRef() is Some<Node>(var r)) WriteLine(r.V);
if (!Half(8).IsErr(out var ok, out var err)) WriteLine(ok); else WriteLine((int)err.Error);
Result<Unit, Why> u = Ok();
WriteLine(u.IsOk);
return 0;
static Result<int, Why> Half(int x) { if (x % 2 != 0) return Err(Why.Odd); return Ok(x / 2); }
enum Why { Odd = 1 }
class Node(int v) { public int V = v; }
