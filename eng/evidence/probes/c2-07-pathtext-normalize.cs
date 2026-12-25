Show("a/./b//c");
Show("/../a/b/../c");
Show("a/../../b");
Show("../a/..");
Show("/");
Show(".");
Show("./");
Show("a/");
Show("");
Show("//x");
Show("/a/b/c/../../..");
Show("x/y/../../..");
Show("h\u00e9/./\u00e9");
Show("a\0b");

static void Show(string p)
{
    var sb = new StringBuf(8);
    bool ok = PathText.Normalize(p, ref sb);
    Write(ok);
    Write(" ");
    WriteLine(in sb);
}
