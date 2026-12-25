// Resources through functions, early returns and loops.
for (int i = 0; i < 3; i++)
{
    if (Open(i).IsErr(out var got, out var why)) { Write("no "); WriteLine((int)why.Error); continue; }
    using var r = got;
    if (i == 2) break;
    WriteLine(r.Id);
}
using var kept = Pass(new Res(9));
WriteLine(kept.Id);
return Early(true);
static int Early(bool stop) { using var a = new Res(20); if (stop) return a.Id; using var b = new Res(21); return b.Id; }
static Res Pass(Res r) { Write("pass "); return r; }
static Result<Res, Why> Open(int i) { if (i == 1) return Err(Why.Busy); return Ok(new Res(i)); }
enum Why { Busy = 7 }
class Res(int id) : IDisposable { public int Id = id; public void Dispose() { Write("close "); WriteLine(Id); } }
