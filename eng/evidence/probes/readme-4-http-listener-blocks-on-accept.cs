if (TcpListener.Bind("127.0.0.1", 8080).IsErr(out var bound, out _)) return 1;
using var listener = bound; // disposed deterministically in LIFO order on scope exit

if (listener.Accept().IsErr(out var conn, out _)) return 1;
using var stream = conn;    // forget `using var` -> VIB006 · move `stream` away -> VIB006
_ = stream.SendAll("HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok");
return 0;
