// SPEC 3.2.2: ^k and a..b on a user type with Length and Slice.
var w = new Window(10, 6);
WriteLine(w[^1]); WriteLine(w[1..3].Length); WriteLine(w[1..^1].First); WriteLine(w[..].Length); WriteLine(w[^2..].First);
readonly struct Window(int first, int length)
{
    public readonly int First = first;
    public int Length => length;
    public int this[int i] => First + i;
    public Window Slice(int start, int count) => new Window(First + start, count);
}
