var a = new Acc(); a += [1]; WriteLine(a.V); struct Acc { public int V; [Mut] public void operator +=(Span<int> s) { V = 1; } [Mut] private void operator +=(ReadOnlySpan<int> s) { V = 2; } }
