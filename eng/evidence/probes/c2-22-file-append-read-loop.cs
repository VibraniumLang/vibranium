using (var f = File.Create("c2-22.bin").Unwrap())
{
    var big = new Vec<byte>(10000);
    big.Resize(10000, (byte)'a');
    big[9999] = (byte)'\n';
    WriteLine(f.WriteAll(big.AsReadOnlySpan()).IsOk);
    WriteLine(f.SyncAll().IsOk);
}
using (var g = File.OpenAppend("c2-22.bin").Unwrap())
{
    WriteLine(g.WriteAll("tail").IsOk);
}
var all = File.ReadAllBytes("c2-22.bin").Unwrap();
WriteLine(all.Count);
WriteLine(all[10003]);
using (var h = File.OpenRead("c2-22.bin").Unwrap())
{
    Span<byte> chunk = [0, 0, 0, 0, 0, 0, 0];
    long total = 0;
    int reads = 0;
    while (true)
    {
        var n = h.Read(chunk).Unwrap();
        if (n == 0) break;
        total += n;
        reads++;
    }
    WriteLine(total);
    WriteLine(reads > 1);
}
using (var t = File.Create("c2-22.bin").Unwrap())
{
}
WriteLine(File.ReadAllBytes("c2-22.bin").Unwrap().Count);
WriteLine(File.ReadAllBytes("c2-22.bin", -1).IsOk);
