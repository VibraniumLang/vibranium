var args = Env.Args().Unwrap();
WriteLine(args.Count);
int n = 0;
foreach (var a in args) n += a.Length + 1;
WriteLine(n);
WriteLine(1);
WriteLine(args[0].Length);
WriteLine(2);
