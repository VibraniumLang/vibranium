WriteLine(F<int>(Some(3)));
static int F<T>(Option<T> o) where T : unmanaged => o is Some<T>(T x) ? 1 : 0;
