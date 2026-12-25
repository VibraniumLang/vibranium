// Local functions hide the names that `using static` brings in.
WriteLine(1);
Write("a", 2);
Prelude.WriteLine(Move(20));
Prelude.WriteLine(Some(4));
Prelude.WriteLine(ReadLine());
static void WriteLine(int x) => Prelude.WriteLine(x + 100);
static void Write(string s, int times) { for (int i = 0; i < times; i++) Prelude.Write(s); Prelude.WriteLine(); }
static int Move(int x) => x / 2;
static int Some(int x) => x * 3;
static int ReadLine() => 5;
