if (TcpListener.Bind("127.0.0.1", 0, 1).IsErr(out var b, out _)) return 1;
using var listener = b;
int port = listener.LocalPort().UnwrapOr(0);
WriteLine(port > 0);
if (TcpStream.Connect("127.0.0.1", port).IsErr(out var c, out _)) return 2;
using var client = c;
if (listener.Accept().IsErr(out var s, out _)) return 3;
using var server = s;
if (client.SendAll("ping\n").IsErr(out _, out _)) return 4;
if (client.ShutdownWrite().IsErr(out _, out _)) return 5;
Vec<byte> buf = new Vec<byte>();
buf.Resize(16, 0);
int total = 0;
while (true)
{
    if (server.Read(buf.AsSpan().Slice(total)).IsErr(out var n, out _)) return 6;
    if (n == 0) break;
    total += n;
}
Write(buf.ReadOnlySlice(0, total));
if (TcpListener.Bind("not an address", 1).IsErr(out var bad, out var e)) { WriteLine(e.Error.KindName()); }
else { using var _u = bad; }
if (TcpListener.Bind("127.0.0.1", port).IsErr(out var twice, out var e2)) { WriteLine(e2.Error.KindName()); }
else { using var _v = twice; }
if (TcpListener.Bind("127.0.0.1", 70000).IsErr(out var high, out var e3)) { WriteLine(e3.Error.KindName()); }
else { using var _w = high; }
return 0;
