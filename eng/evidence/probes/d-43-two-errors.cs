// Two unrelated mistakes in two functions: both should be reported by every compiler.
return 0;
static int First() { var a = new Node(1); var b = a; return a.V; }
static ReadOnlySpan<int> Second() { Vec<int> v = [1]; return v.AsReadOnlySpan(); }
class Node(int v) { public int V = v; }
