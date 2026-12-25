const string LocalBase = ConstHolder.Greeting;
const string LocalEmpty = "";
const string Picked = ConstHolder.Banner;
const string Fallback = ConstHolder.AliasGreeting;
WriteLine(LocalBase);
WriteLine(LocalEmpty.AsUtf8().Length + "".AsUtf8().Length);
WriteLine(Picked);
WriteLine(Fallback);
WriteLine(Picked.AsUtf8().Length);
Write(ConstHolder.MultiLine);
WriteLine("");
foreach (var ln in ConstHolder.MultiLine.Lines())
{
    Write("["u8);
    Write(ln);
    WriteLine("]"u8);
}

Stdio.WriteOut(ConstHolder.TrailingNewline.AsUtf8());
public static class ConstHolder
{
    private const string Greeting = "Hello";
    public const string AliasGreeting = (Greeting);
    public const string Banner = "Hello, Vibranium!";
    public const string MultiLine = "Hello\nVibranium";
    public const string TrailingNewline = "Hello-Vibranium!\n";
}

static class Round12Runtime
{
    public static T Value<T>(T value) => value;
}