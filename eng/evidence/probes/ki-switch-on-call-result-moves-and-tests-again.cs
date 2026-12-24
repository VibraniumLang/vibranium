WriteLine(Make() switch { Some<Vec<int>>(var v) => Take(v), NoneType => 0, var x => x.IsSome ? 1 : 2 });
static Option<Vec<int>> Make() { Vec<int> v = [1]; return Some(v); }
static int Take(Vec<int> v) => v.Count;
