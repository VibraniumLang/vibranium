Write("before ");
var echo = new Command("/bin/echo");
echo.Arg("a b"); echo.Arg(""); echo.Arg("caf\u00e9"u8);
WriteLine(Process.Run(in echo).UnwrapOr(-1));
var no = new Command("/bin/false");
WriteLine(Process.Run(in no).UnwrapOr(-1));
var sh = new Command("/bin/sh"); sh.Arg("-c"); sh.Arg("exit 300");
WriteLine(Process.Run(in sh).UnwrapOr(-1));
var kill = new Command("/bin/sh"); kill.Arg("-c"); kill.Arg("kill -9 $$");
WriteLine(Process.Run(in kill).UnwrapOr(-1));
Show(new Command("/no/such/program")); Show(new Command("echo")); Show(new Command("/tmp")); Show(new Command(""));
static void Show(Command c)
{
    if (Process.Run(in c).IsErr(out var code, out var e)) WriteLine(e.Error.KindName()); else WriteLine(code);
}
