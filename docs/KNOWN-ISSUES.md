# Known issues in Vibranium v0.2

This page lists what can surprise you when you use v0.2, and what to do about it. [`SPEC.md`](SPEC.md) defines the language, and [`ROADMAP.md`](ROADMAP.md) lists the features v0.2 leaves out on purpose.

`vib` is the Stage-0 compiler. `vib-stage2` is the self-hosted compiler. Please report any program that a compiler accepts and that then gives a wrong result, any `Internal compiler error` message, and any `panic:` from `vib-stage2` itself that is not an implementation limit.

## Building and running

- **Interrupted builds.** The compilers link into a private path named `.vib-...` beside the output and rename the binary at the end. If the compiler is killed, that path can stay behind; delete it. If the last step fails or is interrupted, the file you asked for with `--emit-ll` can be new while the binary is missing or old. Build again.
- **Failed links.** `vib build -o dir/app` creates `dir` before it links. If the link fails, `vib` leaves the empty directory.
- **`vib run -o app`.** `vib` starts the program by the name you gave. With a relative name, .NET looks beside the compiler's own executable first, so it can start another file called `app`. Use an absolute path, or `vib build` and then `./app`. `vib-stage2 run` ignores `-o`.
- **Very large or deeply nested sources.** Beyond the [supported sizes](SPEC.md#55-implementation-limits) a compiler can run out of stack or memory, and the system then ends it without a message. It can also take very long. Split the source.
- **No version information.** `Vibranium.App.props` turns off the generated assembly attributes, because v0.2 supports no assembly-level attributes. The .NET build of a program therefore has no version or target-framework attribute.

## Analyzer

- **One project per program.** A type from another project that you reference is `VIB000`, because the Analyzer sees it as an external type. Keep a program's sources in one project.
- **An Analyzer that cannot load.** If a file that `Vibranium.Analyzer` depends on is missing or does not load, the C# compiler reports only the warning `AD0001`, and no Vibranium rule is checked. A project that imports `Vibranium.App.props` fails the build on it; in any other project, treat `AD0001` as an error. `vib check` does not depend on the Analyzer.

## Safe code that every compiler rejects

- **Returning a ref parameter through a local.** `ref int r = ref p; return ref r;` is `VIB001` when `p` is a `ref` parameter. Write `return ref p;`.
- **Fields behind a `ref`.** A borrow of one field reached through a `ref` can keep more of the struct borrowed than that field, so writing another field is `VIB003`. Finish with the first field, or copy its value, before the write.

## Code on which the compilers disagree

`vib` and `Vibranium.Analyzer` share their checker, so they agree. `vib-stage2` has its own and differs on the programs below. To stay portable, write code that both accept.

| Program | `vib` and the Analyzer | `vib-stage2` |
|---|---|---|
| Writing one field of a struct while another is borrowed, through the ref that `Option.UnwrapMut()` returns (`ref var r = ref o.UnwrapMut(); ref int a = ref r.X; r.Y = 3;`, then `a` is used) | `VIB003` | accepted |
| The same through a ref local, when the field belongs to a class, lies two fields deep or is reached through a second ref local, when the ref refers to a field of its owner, or when the assigned value is conditional | `VIB003` | accepted |
| The same when the ref comes from a call and the two fields are three levels deep (`r.A.B.Left` and `r.A.B.Right`) | accepted | `VIB003` |
| Passing one field of a struct by `ref` while another is borrowed, both through a ref local (`ref int a = ref r.X; Add(ref r.Y, ref a);`) | `VIB002` | accepted |
| Passing one field by `out` through a ref local, with a later conditional argument that reads another field (`F(out r.A, f ? s.B : 0)`, with `r` a ref to `s`) | `VIB003` | accepted |
| Writing one field through a `ref` that a call returned, when the new value re-points to another field a `ref readonly` local that the call's `[LifetimeOf]` also names (`r.B = Make((ro = ref r.A[0]) + 1);`, then `ro` is used) | `VIB003` | accepted |
| A `ref` return from a struct method that goes through three nested fields to a heap object (`ref M.In.H.Items[0]`) | accepted | `VIB007` |
| `[return: LifetimeOf("this")]` on a method of a struct that has no heap field of its own | the result is not tied to the struct | the result keeps the struct borrowed |
| Using the payload of `Some<T>`, `Ok<T>` or `Err<E>` as an explicit `in` argument (`F(in s.Value)`), as the receiver of `.AsRef()`, as a `ref readonly` local, or as the target of a property or indexer assignment | accepted | `VIB000` |
| A `static` local function that uses a type parameter of its enclosing type or method, or calls a member of its generic type by an unqualified name | accepted | `VIB000` |
| Assigning a `ReadOnlySpan<T>` parameter in a later argument of a call that also takes it by value (`F(r, r = q)`) | accepted | `VIB003` |
| Taking a view of a payload, then refilling its wrapper through `out` in a later argument (`TakeRos(s.Value.ReadOnlySlice(0, 1), Reset(out s))`) | `VIB003` | accepted; the view shows the old payload, as in .NET |
| Moving the payload that an unguarded arm of a `switch` on a call result binds, when a later arm tests or binds the result again and §3.4 of the specification therefore makes the binding a borrow (`Make() switch { Some<Vec<int>>(var v) => Take(v), NoneType => 0, var x => x.IsSome ? 1 : 2 }`) | `VIB005` | accepted |
| Changing an `Option` field through the payload binding of an `AsMut()` pattern, then reading it (`if (o.AsMut() is Some<Outer>(var b)) { _ = b.Inner.AsMut().Replace(x); WriteLine(b.Inner.IsSome); }`) | accepted | `VIB003` |
| In a generic method, re-pointing `ro` to something reached through `r` and then writing to `r`, after `ref Pair r = ref Choose<T>(ref p, in ro);` with `[return: LifetimeOf("s", "r")]` on the generic `Choose` | accepted | `VIB003` |
| A user-defined `operator +=` on a field of a call result with a conditional right side (`Make().A += c ? 1 : 2`) | `VIB005` | accepted |

When both compilers reject a program, one of them can report an extra ID.
