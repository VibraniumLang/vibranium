WriteLine(1);
static int F<T>() where T : struct => 1;
static int G<U>() => F<U>();
