# Known issues in Vibranium v0.2

This page lists what can surprise you when you use v0.2, and what to do about it. [`SPEC.md`](SPEC.md) defines the language, and [`ROADMAP.md`](ROADMAP.md) lists the features v0.2 leaves out on purpose.

`vib` is the Stage-0 compiler. `vib-stage2` is the self-hosted compiler. Please report any program that a compiler accepts and that then gives a wrong result, any `Internal compiler error` message, and any `panic:` from `vib-stage2` itself that is not an implementation limit. Report them in the [issue tracker](https://github.com/VibraniumLang/vibranium/issues).

## Building and running

- **Interrupted builds.** The compilers link into a private path named `.vib-...` beside the output and rename the binary at the end. If the compiler is killed, that path can stay behind; delete it. If the last step fails or is interrupted, the file you asked for with `--emit-ll` can be new while the binary is missing or old. Build again.
- **Failed links.** `vib build -o dir/app` creates `dir` before it links. If the link fails, `vib` leaves the empty directory.
- **`vib run -o app`.** `vib` starts the program by the name you gave. With a relative name, .NET looks beside the compiler's own executable first, so it can start another file called `app`. Use an absolute path, or `vib build` and then `./app`. `vib-stage2 run` ignores `-o`.
- **Very large or deeply nested sources.** Beyond the [supported sizes](SPEC.md#55-implementation-limits) a compiler can run out of stack or memory, and the system then ends it without a message and without a new binary. It can also take very long. Split the source.
- **Directives after a `/** */` comment.** `vib` and `vib-stage2` accept a directive such as `#region` after a `/** */` comment on the same line, but a plain `dotnet build` rejects it with `CS1040`. Put every directive on a line of its own.
- **No version information.** `Vibranium.App.props` turns off the generated assembly attributes, because v0.2 supports no assembly-level attributes. The .NET build of a program therefore has no version or target-framework attribute.

## Analyzer

- **One project per program.** A type from another project that you reference is `VIB000`, because the Analyzer sees it as an external type. Keep a program's sources in one project.
- **An Analyzer that cannot load.** If a file that `Vibranium.Analyzer` depends on is missing or does not load, the C# compiler reports only the warning `AD0001`, and no Vibranium rule is checked. A project that imports `Vibranium.App.props` fails the build on it; in any other project, treat `AD0001` as an error. `vib check` does not depend on the Analyzer.

## Compile errors

- **Errors come in stages.** `vib-stage2` stops after a stage that fails, so more errors can appear once you fix the first ones.
- **Where `vib-stage2` points.** For an error on a member access or a call, it points at the `.` or `(` after the expression, where `vib` points at the start of the expression. Its "Use of moved value." does not name the variable, and its messages for an unknown name or call do not name it. Its messages for `ToString()` and `Math.Max` do not say what to write instead.

## Missing from the library

- **Printing a `double`.** v0.2 cannot print a `double` or a `float`: neither `WriteLine` nor `StringBuf.Append` takes one. Print integers made from it, such as `(long)value`, or `(long)(value * 1000)` for three decimals as one number.

## Changes that are lost

- **Changing a payload through `.Value` or `.Error`.** On a `Some<T>`, `Ok<T>` or `Err<E>` whose payload is a struct of your own or a `Vibranium.Std` struct such as `StringBuf`, calling a method that is not `readonly` on the payload (`some.Value.Bump()`), or on a struct field of it (`some.Value.Items.Add(1)`), works on a copy, so the change is lost. Every compiler accepts this, although [§3.1](SPEC.md#31-receiver-mutability-defensive-copy-ban--body-verification-vib004) of the specification says `VIB004`; only a change of a `Vec<T>` payload itself (`some.Value.Add(1)`) gets it. Change a local and wrap it again: `var c = some.Value; c.Bump(); some = Some(c);`. For a payload that owns memory, such as a `StringBuf`, `.Value` also consumes the wrapper ([§3.5](SPEC.md#35-fail-closed-vibraniumcore--span-intrinsic-contract-vib000-vib001-vib005-vib006)), so the call is its last use: using the wrapper again is `VIB001`.

## Safe code that every compiler rejects

- **Returning a reference through a ref local.** A `return ref` that goes through a ref local is `VIB001`, as in `ref int r = ref p; return ref r;` with `p` a `ref` parameter. Return the source itself: `return ref p;`.
- **References into a payload.** A reference to a part of a payload, such as `ref readonly int x = ref s.Value.X;` or `ref s.Value.Value` with `s` a `Some<T>`, is refused (`VIB007` when the payload is `Copy`). Borrow the whole payload and read through it: `ref readonly P p = ref s.Value;`, then `p.X`.
- **Fields behind a `ref`.** A borrow of one field reached through a `ref` can keep more of the struct borrowed than that field, so writing another field is `VIB003`. Finish with the first field, or copy its value, before the write.
- **A view parameter given another value.** A slice taken from a `Span<T>` or `ReadOnlySpan<T>` parameter stays tied to that variable after the parameter is given another value, so using the parameter while the slice is live can be `VIB003`: `Span<int> head = s[..1]; s = b; int k = s[0]; head[0] = k;`. Put the other value in a new local instead: `Span<int> t = b;`, then read `t`.
- **A view kept while a shared cursor steps on.** With an `OptionRef<Node>` cursor, keeping a view from one node (`best = n.Items.AsReadOnlySpan();`) and then stepping (`cur = n.Next.AsRef();`) is `VIB003`. Copy what you want to keep into a `Vec<T>` of your own.

## Code on which the compilers disagree

`vib` and `Vibranium.Analyzer` share their checker, so they agree. `vib-stage2` has its own and differs on the programs below, which are the main known differences. To stay portable, write code that both accept.

| Program | `vib` and the Analyzer | `vib-stage2` |
|---|---|---|
| Writing one field of a struct while another is borrowed, through the ref that `Option.UnwrapMut()` returns (`ref var r = ref o.UnwrapMut(); ref int a = ref r.X; r.Y = 3;`, then `a` is used) | `VIB003` | accepted |
| The same through a ref local, when the field belongs to a class, lies two fields deep or is reached through a second ref local, when the ref refers to a field of its owner, or when the assigned value is conditional | `VIB003` | accepted |
| The same when the ref comes from a call and the two fields are three levels deep (`r.A.B.Left` and `r.A.B.Right`) | accepted | `VIB003` |
| Passing one field of a struct by `ref` while another is borrowed, both through a ref local (`ref int a = ref r.X; Add(ref r.Y, ref a);`) | `VIB002` | accepted |
| Passing one field by `out` through a ref local, with a later conditional argument that reads another field (`F(out r.A, f ? s.B : 0)`, with `r` a ref to `s`) | `VIB003` | accepted |
| Writing one field through a `ref` that a call returned, when computing the new value re-points a `ref readonly` local that the call's `[LifetimeOf]` also names to another field (`r.B = Make((ro = ref r.A[0]) + 1);`, then `ro` is used) | `VIB003` | accepted |
| A `ref` return from a struct method that goes through three nested fields to a heap object (`ref M.In.H.Items[0]`) | accepted | `VIB007` |
| `[return: LifetimeOf("this")]` on a method of a struct that has no heap field of its own | the result is not tied to the struct | the result keeps the struct borrowed |
| Using the payload of `Some<T>`, `Ok<T>` or `Err<E>`, or a field of a struct payload, as an explicit `in` argument (`F(in s.Value)`) or as the receiver of `.AsRef()`; or assigning to a property or indexer with a `readonly` setter on a struct payload (`s.Value.P = 1`). Leave out the `in`, or put the payload in a local first | accepted | `VIB000` |
| Your own constant or type called `Ok`, `Some`, `Err`, `None` or `NoneType`, written without a qualifier in a pattern (`case Ok:`, `code is None`, `s is Some t`). Qualify it (`case Status.Ok:`) or rename it | accepted | `VIB000` |
| `c is not C`, also with a variable (`c is not C d`), when `c` already has the class type `C`. No Vibranium value is null, so the test is always false: leave it out | accepted | `VIB000` |
| Calling a method that changes a `Vec<T>` (`Add`, `Pop`, `Clear` and the like) on the result of a property that returns the `Vec<T>` by value (`h.Items.Add(1)`). `vib` changes a temporary, so the property is unaffected; store the result in a local and use the local | accepted | `VIB000` |
| Calling `Color.M(1)` through a value `Color` of type `Color`, when a static and an instance method `M` both take that number of arguments. Rename the value | accepted | `VIB000` |
| A `static` local function that uses a type parameter of its enclosing type or method, or calls a member of its generic type by an unqualified name | accepted | `VIB000` |
| Taking a view of a payload, then refilling its wrapper through `out` in a later argument (`TakeRos(s.Value.ReadOnlySlice(0, 1), Reset(out s))`) | `VIB003` | accepted; the view shows the old payload, as in .NET |
| Moving the payload that an unguarded arm of a `switch` on a call result binds, when a later arm tests or binds the result again and §3.4 of the specification therefore makes the binding a borrow (`Make() switch { Some<Vec<int>>(var v) => Take(v), NoneType => 0, var x => x.IsSome ? 1 : 2 }`) | `VIB005` | accepted |
| In a generic method, re-pointing `ro` to something reached through `r` and then writing to `r`, after `ref Pair r = ref Choose<T>(ref p, in ro);` with `[return: LifetimeOf("s", "r")]` on the generic `Choose` | accepted | `VIB003` |
| A user-defined `operator +=` on a field of a call result with a conditional right side (`Make().A += c ? 1 : 2`) | `VIB005` | accepted |
| A `switch` expression over a value read through the `ref` indexer of a struct payload (`h.Value[0] switch { ... }`). Read it into a local first | `VIB004` | accepted |
| Keeping a view of, or a reference to, a field of the new object in a constructor (`Span<int> s = Items.AsSpan();`, `ref int r = ref Items[0];`, `foreach (ref var e in Items)`). Work on a local and store it last | `VIB007` | accepted |
| A local `OptionMut` cursor that keeps its head while it steps on and then reads the head (`var cur = list.AsMut(); OptionMut<Node> head = cur; if (head is not Some<Node>(var n)) return; cur = n.Next.AsMut(); WriteLine(n.V);`) | `VIB003` | accepted |
| `await` as the name of a local, parameter or member outside async code, which C# allows. `vib-stage2` keeps `await` reserved, so choose another name | accepted | `VIB000` |
| Reading a field of the new struct in its constructor before assigning it (`X = Y;` first). C# gives it its default value | accepted | `VIB001` |
| A public or internal member whose type is less accessible than the member (C# reports CS0050 to CS0057), when the signature names that type through `global::` or through an alias of a constructed type (`using V = Vec<Hidden>;`) | the C# error | accepted |

When both compilers reject a program, one of them can report an extra ID.
