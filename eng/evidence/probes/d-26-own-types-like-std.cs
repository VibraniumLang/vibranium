// The program's own types win over Vibranium.Std's, which arrive through a global using.
var f = new File("a.txt");
WriteLine(f.Name);
WriteLine(Env.Args());
var c = new Command(7);
WriteLine(c.Id);
WriteLine(Bytes.Eq("a", "b"));
WriteLine(Process.Run(3));
WriteLine(Utf8.IsValid("x"));
class File(string name) { public string Name => name; }
static class Env { public static int Args() => 11; }
readonly struct Command(int id) { public int Id => id; }
static class Bytes { public static bool Eq(string a, string b) => true; }
static class Process { public static int Run(int pid) => pid * 2; }
static class Utf8 { public static bool IsValid(string s) => false; }
