// README's Rust/Vibranium table and SPEC 3's, line by line.
Option<Node> head = Some(new Node(1, Some(new Node(2, None))));
Vec<int> v = [1, 2, 3]; Span<int> s = v[1..3];
s[0] = 9;
foreach (ref var x in v) x += 1;
WriteLine(v[1]);
for (var cur = head.AsMut(); cur is Some<Node>(var n); cur = n.Next.AsMut()) n.Val *= 10;
int sum = 0;
for (var cur = head.AsRef(); cur is Some<Node>(var n); cur = n.Next.AsRef()) sum += n.Val;
WriteLine(sum);
Push(ref head, 7);
WriteLine(Count(in head));
Option<int> opt = Some(4);
WriteLine(opt switch { Some<int>(var x) => x, NoneType => 0 });
WriteLine(Load("/tmp/vib-audit-absent").IsOk);
static void Push(ref Option<Node> list, int val)
{
    var cur = list.AsMut();
    while (cur is Some<Node>(var n)) cur = n.Next.AsMut();
    cur.Set(Some(new Node(val, None)));
}
static int Count(in Option<Node> list) { int c = 0; for (var cur = list.AsRef(); cur is Some<Node>(var n); cur = n.Next.AsRef()) c++; return c; }
static Result<int, IoError> Load(string p)
{
    if (File.OpenRead(p).IsErr(out var f, out var err)) return err;
    using var file = f;
    Vec<byte> b = [0];
    return file.Read(b.AsSpan());
}
class Node(int val, Option<Node> next) { public int Val = val; public Option<Node> Next = next; }
