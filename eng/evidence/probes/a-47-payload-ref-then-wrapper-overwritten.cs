var s = Some(new Node(5));
ref readonly Node r = ref s.Value;
s = Some(new Node(6));
Vec<int> noise = [77, 78, 79, 80];
WriteLine(r.V);
WriteLine(noise.Count);

public sealed class Node(int v) { public int V = v; }
