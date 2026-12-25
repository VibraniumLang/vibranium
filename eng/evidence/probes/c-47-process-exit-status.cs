var exit300 = new Command("/bin/sh");
exit300.Arg("-c");
exit300.Arg("exit 300");
WriteLine(Show(Process.Run(in exit300)));
var killed = new Command("/bin/sh");
killed.Arg("-c");
killed.Arg("kill -9 $$");
WriteLine(Show(Process.Run(in killed)));
var missing = new Command("/nonexistent/vib-probe-binary");
WriteLine(Show(Process.Run(in missing)));
var relative = new Command("sh");
WriteLine(Show(Process.Run(in relative)));

static int Show(Result<int, IoError> r)
{
    if (r.IsErr(out int code, out var err)) return -1000 - (int)err.Error.Kind;
    return code;
}
