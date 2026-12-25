#pragma warning disable VIB001, VIB003
var a = new Node(1); var b = a;
WriteLine(a.V);
WriteLine(b.V);
class Node(int v) { public int V = v; }
