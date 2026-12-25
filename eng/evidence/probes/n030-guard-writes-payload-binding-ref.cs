Option<int> o = Some(1);
WriteLine(o switch { Some<int>(var n) when Bump(ref n) => n, _ => -1 });
static bool Bump(ref int x) { x += 1; return true; }
