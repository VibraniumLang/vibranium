// KNOWN-ISSUES calls this a lost change. The copy shares its buffer with the original: growing the copy must not free
// the original's buffer, and both must not be freed at the end.
var sb = Some(new StringBuf(2));
sb.Value.Append("this text is much longer than the two bytes that were reserved");
WriteLine(sb.Value.Length);
var kept = new StringBuf(2); kept += "ab";
var full = Some(Move(kept));
for (int i = 0; i < 5; i++) full.Value.Append("cdefghijklmnopqrstuvwxyz");
WriteLine(full.Value.Length);
Write(full.Value.AsUtf8()); WriteLine();
var holder = Ok(new Bag(1));
holder.Value.Items.Add(5); holder.Value.Items.Add(6); holder.Value.Items.Add(7);
WriteLine(holder.Value.Items.Count);
WriteLine(holder.Value.Items[0]);
struct Bag(int first) { public Vec<int> Items = [first]; }
