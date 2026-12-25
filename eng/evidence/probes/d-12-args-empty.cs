if (Env.Args().IsErr(out var args2, out _)) return 1;
WriteLine(args2.Count);
foreach (var a in args2) WriteLine(a);
if (args2.Count > 0) WriteLine(args2[^1]);
return 0;
