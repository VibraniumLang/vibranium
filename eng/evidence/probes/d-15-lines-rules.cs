// The five examples of Lines() in SPEC 2.
C(""); C("a\n"); C("a\r\n"); C("\n"); C("a\n\nb"); C("a\rb"); C("\r\n\r\n"); C("a\n\r");
static void C(string t)
{
    int n = 0, len = 0;
    foreach (var l in t.Lines()) { n++; len += l.Length; }
    Write(n); Write(" "); WriteLine(len);
}
