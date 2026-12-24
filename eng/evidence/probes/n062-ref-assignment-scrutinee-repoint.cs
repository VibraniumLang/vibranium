Option<int> a = Some(1);
Option<int> c = Some(2);
ref Option<int> x = ref a;
ref Option<int> y = ref c;
WriteLine((y = ref x) switch { Some<int> when (x = ref c).IsSome => 1, Some<int>(var n) => n, NoneType => 0 });
