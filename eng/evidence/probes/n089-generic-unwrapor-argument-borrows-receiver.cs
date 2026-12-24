WriteLine(F<int>(Some(1), 2));
static T F<T>(Option<T> o, T d) => o.UnwrapOr(Read(ref o, d));
static T Read<T>(ref Option<T> o, T d) => d;
