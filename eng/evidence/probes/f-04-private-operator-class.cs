var acc = new Acc(); acc += []; WriteLine(acc.Value);
sealed class Acc { public int Value; [Mut] public void operator +=(Span<int> s) { Value = 1; } [Mut] private void operator +=(ReadOnlySpan<int> s) { Value = 2; } }
