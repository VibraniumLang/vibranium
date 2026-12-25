#!/usr/bin/env bash
# Area d command-line checks. Usage: cli.sh REPO VIB_DLL STAGE2 [vib-self.dll]
# Prints what happens; it never fails. Everything is written below one mktemp directory.
repo=$(realpath "$1"); dll=$(realpath "$2"); s2=$(realpath "$3")
box=$(mktemp -d); trap 'rm -rf "$box"' EXIT
vib() { dotnet "$dll" "$@"; }
self() { "$s2" "$@"; }
new() { rm -rf "$box/w"; mkdir -p "$box/w"; cd "$box/w" || exit 1; printf 'WriteLine("ok");\nreturn 0;\n' > Program.cs; }
t() { echo "--- $*"; "$@" </dev/null > "$box/out" 2> "$box/err"; echo "exit $?"; head -c 600 "$box/out" | sed 's/^/out: /'; head -c 1200 "$box/err" | sed 's/^/err: /'; }
sys=(--sysroot "$repo/src")

echo "== C1 vib-stage2 build of a manifest in the current directory"
new; printf 'unit app\nsource Program.cs\n' > vib.manifest; t self build vib.manifest "${sys[@]}"; head -c 4 vib.manifest | od -c; ls -la
echo "== C1b any other .manifest name"
new; printf 'unit app\nsource Program.cs\n' > app.manifest; t self build app.manifest "${sys[@]}"; head -c 4 app.manifest | od -c
echo "== C1c a project file"
new; echo '<Project Sdk="Microsoft.NET.Sdk"/>' > App.csproj; t self build App.csproj "${sys[@]}"; head -c 4 App.csproj | od -c
echo "== C2 output equal to an input"
for c in vib self; do
  new; t $c build Program.cs -o Program.cs "${sys[@]}"; head -c 4 Program.cs | od -c
  new; t $c emit-ll Program.cs -o Program.cs "${sys[@]}"; head -c 20 Program.cs; echo
  new; t $c build Program.cs -o app --emit-ll Program.cs "${sys[@]}"; head -c 20 Program.cs; echo
done
echo "== C3 a directory or project with a second, broken file"
new; echo 'static class Extra { public static int F() => missing; }' > Extra.cs; echo '<Project Sdk="Microsoft.NET.Sdk"/>' > App.csproj
for c in vib self; do t $c check . "${sys[@]}"; t $c check App.csproj "${sys[@]}"; done
echo "== C3b Program.cs needs the second file"
new; echo 'WriteLine(Extra.F());' > Program.cs; echo 'static class Extra { public static int F() => 5; }' > Extra.cs
for c in vib self; do t $c run . "${sys[@]}"; done
echo "== C3c a type in the second file hides one of Vibranium.Std"
new; echo 'WriteLine(File.Exists("/dev/null"));' > Program.cs; echo 'static class File { public static bool Exists(string p) => false; }' > Extra.cs
for c in vib self; do t $c run . "${sys[@]}"; done
echo "== C4 the path shown in a diagnostic"
new; printf 'var a = new N();\nvar b = a;\nvar c = a;\nclass N { }\n' > Program.cs; echo '<Project Sdk="Microsoft.NET.Sdk"/>' > App.csproj
for c in vib self; do t $c check Program.cs "${sys[@]}"; t $c check . "${sys[@]}"; t $c check App.csproj "${sys[@]}"; done
echo "== C5 default output beside a directory of the same name"
new; mkdir demo; mv Program.cs demo/; t self build demo "${sys[@]}"
echo "== C6 wrong arguments"
new
for c in vib self; do
  t $c; t $c --help; t $c --version; t $c chekc Program.cs; t $c build; t $c build Program.cs -o; t $c build Program.cs --nope
  t $c check missing.cs "${sys[@]}"; t $c check Program.cs --sysroot /no/such/dir; t $c build Program.cs --cc no-such-clang "${sys[@]}"
  t $c build Program.cs -o no/such/dir/app "${sys[@]}"; t $c build Program.cs --shared-noalias -o app "${sys[@]}"
done
new; echo 'WriteLine(missing);' > Program.cs; t vib chekc Program.cs
echo "== C7 outside the repository, no --sysroot"
new; for c in vib self; do t $c check Program.cs; done
echo "== C8 dotnet new console, plus Vibranium.App.props"
mkdir -p "$box/p"; cd "$box/p" || exit 1; dotnet new console -o App --no-restore > /dev/null; cd App || exit 1
python3 - "$repo" <<'P'
import sys, glob
repo = sys.argv[1]; path = glob.glob("*.csproj")[0]; text = open(path).read()
refs = "".join(f'<ProjectReference Include="{repo}/src/{n}/{n}.csproj" {x}/>' for n, x in
               (("Vibranium.Core", ""), ("Vibranium.Std", ""), ("Vibranium.Analyzer", 'OutputItemType="Analyzer" ReferenceOutputAssembly="false" ')))
open(path, "w").write(text.replace("</Project>", f'<Import Project="{repo}/Vibranium.App.props"/><ItemGroup>{refs}</ItemGroup></Project>'))
P
cat ./*.csproj
t dotnet build --disable-build-servers --nologo -v q
echo 'WriteLine(File.Exists("/dev/null"));' > Program.cs
t dotnet build --disable-build-servers --nologo -v q
sed -i 's#<ImplicitUsings>enable</ImplicitUsings>##' ./*.csproj; t dotnet build --disable-build-servers --nologo -v q
echo 'var a = new N(); var b = a; WriteLine(a.V); class N { public int V = 1; }' > Program.cs
t dotnet build --disable-build-servers --nologo -v q
echo "== C9 README's bootstrap leaves no compiler"
grep -n 'mktemp -d\|CLEANUP_WORK' "$repo/eng/bootstrap/bootstrap.sh"
echo "== C10 vib-stage2 with a clang that is not in /usr/bin"
mkdir -p "$box/bin"; ln -s "$(command -v clang-18)" "$box/bin/my-clang"; new; PATH="$box/bin:$PATH" t self build Program.cs --cc my-clang "${sys[@]}"; PATH="$box/bin:$PATH" t vib build Program.cs --cc my-clang -o app "${sys[@]}"
