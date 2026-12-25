using Vibranium.Self;

if (Env.Args().IsErr(out var cliArgs, out _))
{
    Stdio.WriteErr("vib: failed to read command-line arguments\n"u8);
    return 2;
}

if (cliArgs.Count < 1)
{
    PrintUsage();
    return 2;
}

ReadOnlySpan<byte> cmd = cliArgs.Get(0);
if (Bytes.Eq(cmd, "--help"u8) || Bytes.Eq(cmd, "-h"u8) || Bytes.Eq(cmd, "help"u8))
{
    PrintUsage();
    return 0;
}
if (Bytes.Eq(cmd, "--version"u8) || Bytes.Eq(cmd, "version"u8))
{
    Stdio.WriteOut("vib 0.2.0-selfhost\n"u8);
    return 0;
}

int mode; // 0 = check, 1 = emit-ll, 2 = build, 3 = run
if (Bytes.Eq(cmd, "check"u8)) mode = 0;
else if (Bytes.Eq(cmd, "emit-ll"u8)) mode = 1;
else if (Bytes.Eq(cmd, "build"u8)) mode = 2;
else if (Bytes.Eq(cmd, "run"u8)) mode = 3;
else
{
    Stdio.WriteErr("vib: unknown command '"u8);
    Stdio.WriteErr(cmd);
    Stdio.WriteErr("'\n"u8);
    PrintUsage();
    return 2;
}

var cliPool = new BytePool(1024);
var inputs = new Vec<ByteSlice>(8);
var runAppArgs = new Vec<ByteSlice>(8);

ByteSlice outPath = new ByteSlice(0, 0);
bool hasOutPath = false;
ByteSlice emitLlPath = new ByteSlice(0, 0);
bool hasEmitLlPath = false;
ByteSlice sysrootPath = new ByteSlice(0, 0);
ByteSlice ccPath = cliPool.Add("/usr/bin/clang-18"u8);
ByteSlice optFlag = cliPool.Add("-O2"u8);
bool asan = false;
bool includeStd = true;

int i = 1;
while (i < cliArgs.Count)
{
    ReadOnlySpan<byte> a = cliArgs.Get(i);
    if (Bytes.Eq(a, "--"u8))
    {
        i += 1;
        while (i < cliArgs.Count)
        {
            runAppArgs.Push(cliPool.Add(cliArgs.Get(i)));
            i += 1;
        }
        break;
    }
    if (Bytes.Eq(a, "-o"u8) || Bytes.Eq(a, "--output"u8))
    {
        if (i + 1 >= cliArgs.Count)
        {
            Stdio.WriteErr("vib: missing argument after '-o'\n"u8);
            return 2;
        }
        outPath = cliPool.Add(cliArgs.Get(i + 1));
        hasOutPath = true;
        i += 2;
        continue;
    }
    if (Bytes.Eq(a, "--emit-ll"u8))
    {
        if (i + 1 >= cliArgs.Count)
        {
            Stdio.WriteErr("vib: missing argument after '--emit-ll'\n"u8);
            return 2;
        }
        emitLlPath = cliPool.Add(cliArgs.Get(i + 1));
        hasEmitLlPath = true;
        i += 2;
        continue;
    }
    if (Bytes.Eq(a, "--sysroot"u8))
    {
        if (i + 1 >= cliArgs.Count)
        {
            Stdio.WriteErr("vib: missing argument after '--sysroot'\n"u8);
            return 2;
        }
        sysrootPath = cliPool.Add(cliArgs.Get(i + 1));
        i += 2;
        continue;
    }
    if (Bytes.Eq(a, "--cc"u8))
    {
        if (i + 1 >= cliArgs.Count)
        {
            Stdio.WriteErr("vib: missing argument after '--cc'\n"u8);
            return 2;
        }
        ccPath = cliPool.Add(cliArgs.Get(i + 1));
        i += 2;
        continue;
    }
    if (Bytes.Eq(a, "-O0"u8) || Bytes.Eq(a, "-O1"u8) || Bytes.Eq(a, "-O2"u8) || Bytes.Eq(a, "-O3"u8))
    {
        optFlag = cliPool.Add(a);
        i += 1;
        continue;
    }
    if (Bytes.Eq(a, "--asan"u8))
    {
        asan = true;
        i += 1;
        continue;
    }
    if (Bytes.Eq(a, "--no-std"u8))
    {
        includeStd = false;
        i += 1;
        continue;
    }
    if (a.Length > 0 && a[0] == (byte)'-')
    {
        Stdio.WriteErr("vib: unrecognized option '"u8);
        Stdio.WriteErr(a);
        Stdio.WriteErr("'\n"u8);
        return 2;
    }

    inputs.Push(cliPool.Add(a));
    i += 1;
}

if (inputs.Count == 0)
{
    Stdio.WriteErr("vib: missing input <manifest|dir|file.cs>\n"u8);
    return 2;
}

if (hasEmitLlPath && mode != 2)
{
    Stdio.WriteErr("vib: --emit-ll only applies to 'build' (for the IR alone, use 'emit-ll -o out.ll')\n"u8);
    return 2;
}
var requested = new StringBuf(128);
if (hasOutPath) requested.Append(cliPool.Get(outPath));
else if (mode == 2) DeriveDefaultExePath(cliPool.Get(inputs[0]), ref requested);
if (hasEmitLlPath && NamesTheSameFile(requested.AsUtf8(), cliPool.Get(emitLlPath)))
{
    Stdio.WriteErr("vib: --emit-ll names the same file as the output binary: '"u8);
    Stdio.WriteErr(cliPool.Get(emitLlPath));
    Stdio.WriteErr("'\n"u8);
    return 2;
}

// Phase 0: Load manifest closure / source inputs
var sources = new SourceTable(64);
var bundle = new ManifestBundle(0);
var loadErr = new StringBuf(128);
if (!ManifestLoader.LoadInputs(
    in inputs,
    in cliPool,
    cliPool.Get(sysrootPath),
    includeStd,
    ref sources,
    ref bundle,
    ref loadErr))
{
    Stdio.WriteErr(loadErr.AsUtf8());
    Stdio.WriteErr("\n"u8);
    return 1;
}

// An output that is one of the inputs would destroy it, so it is refused before any work.
if (mode != 0)
{
    if (requested.Length > 0)
    {
        int refusedBinary = CheckAgainstInputs(requested.AsUtf8(), in inputs, in cliPool, in sources, in bundle);
        if (refusedBinary != 0) return refusedBinary;
    }
    if (hasEmitLlPath)
    {
        int refusedIr = CheckAgainstInputs(cliPool.Get(emitLlPath), in inputs, in cliPool, in sources, in bundle);
        if (refusedIr != 0) return refusedIr;
    }
}

// Phase 1: Lexing
var diags = new DiagnosticBag(32);
var names = new Interner(512);
var tokens = new TokenArena(16384);
Lexer.LexAll(ref sources, ref names, ref tokens, ref diags);

// Phase 2: Parsing -> AST arena
var ast = new AstArena(4096);
Parser.ParseAll(in sources, in tokens, ref names, ref ast, ref diags);

if (diags.HasErrors)
{
    var diagText = new StringBuf(512);
    diags.FormatAll(in sources, ref diagText);
    Stdio.WriteErr(diagText.AsUtf8());
    return 1;
}

// Phase 3: Type & declaration binding + gatekeeper checks
bool compilingStdItself = bundle.IsLibraryOnly && bundle.HasStdUnit;
var bctx = new BinderCtx(ref names, compilingStdItself, bundle.HasStdUnit);
var types = new TypeTable(256);
var mir = new MirModuleArena(256);

DeclBinder.BindDeclarations(ref ast, in tokens, ref names, ref bctx, ref types, ref mir, ref diags);

// Phase 4: Lower reachable functions to CFG MIR + check open-generic functions
FuncLowerer.LowerAllReachable(in ast, in tokens, ref names, ref bctx, ref types, ref mir, ref diags);
DeclBinder.ValidateSpanElementTypes(in ast, in tokens, in types, in mir, ref diags);

// An application needs an entry point for every command (C# CS5001), as Stage-0
// compiles it as an executable for check, emit-ll, build and run alike. `check`
// and `emit-ll` still report the ownership diagnostics of the declared code.
bool missingEntryPoint = !bundle.IsLibraryOnly && mir.EntryFuncInstId < 0 && !diags.HasErrors;
if (missingEntryPoint && (mode == 2 || mode == 3))
{
    Stdio.WriteErr("error VIB000: Program does not contain a static 'Main' method or top-level statements suitable for an entry point.\n"u8);
    return 1;
}

// Phase 5: Ownership, move, definite-init, borrow, escape, and linear resource solver
OwnershipChecker.CheckModule(in ast, in tokens, in names, in types, in mir, ref diags);
if (missingEntryPoint)
{
    // A program-level diagnostic: it has no source location (`vib: error ...`).
    diags.Report(VibCodes.Unsupported, -1, 0, 0, "Program does not contain a static 'Main' method or top-level statements suitable for an entry point (CS5001)."u8);
}

if (diags.HasErrors)
{
    var diagText = new StringBuf(512);
    diags.FormatAll(in sources, ref diagText);
    Stdio.WriteErr(diagText.AsUtf8());
    return 1;
}

if (mode == 0)
{
    return 0;
}

// Phase 6: Emit textual LLVM 18 IR
var rawIr = new StringBuf(131072);
var collision = new StringBuf(64);
LlvmEmitter.EmitModule(in ast, in tokens, in names, in types, in mir, in bundle, ref rawIr, ref collision);
if (collision.Length > 0)
{
    // Written and exited as a panic would be, before any output.
    Stdio.WriteErr("panic: Implementation limit: two functions or types get the same shortened symbol name "u8);
    Stdio.WriteErr(collision.AsUtf8());
    Stdio.WriteErr(" in vib-self in Vibranium v0.2 (each generic instance counts as one); rename a type or method involved.\n"u8);
    return 101;
}

var finalIr = new StringBuf(asan ? rawIr.Length + 256 : 0);
if (asan)
{
    ApplyAsanAttributes(rawIr.AsUtf8(), ref finalIr);
}

ReadOnlySpan<byte> irBytes = asan ? finalIr.AsUtf8() : rawIr.AsUtf8();

if (mode == 1)
{
    if (hasOutPath)
    {
        if (Fs.WriteAllBytes(cliPool.Get(outPath), irBytes).IsErr(out _, out var ioErr))
        {
            ReportIoError("failed to write LLVM IR output"u8, ioErr.Error);
            return 1;
        }
    }
    else
    {
        Stdio.WriteOut(irBytes);
    }
    return 0;
}

// Mode 2 (`build`) or Mode 3 (`run`): compile `.ll` -> native ELF binary via `clang-18`.
// Nothing public appears before clang succeeds: the IR and the binary are made in a private directory.
var binPathBuf = new StringBuf(128);

if (mode == 2)
{
    // One spelling for the destination check, the private directory and the rename, normalized as `Fs` does it.
    if (!PathText.Normalize(requested.AsUtf8(), ref binPathBuf))
    {
        Stdio.WriteErr("vib: invalid output path\n"u8);
        return 1;
    }
    if (!IsReplaceable(binPathBuf.AsUtf8())) return 1;
}
else
{
    // `vib run`: the binary stays in its private directory under `/tmp` (starts with `/`, required by `Command`)
    binPathBuf.Append("/tmp/vib_run"u8);
}

var stageDir = new StringBuf(128);
if (!ReserveStageDirectory(binPathBuf.AsUtf8(), ref stageDir)) return 1;

var llPathBuf = new StringBuf(128);
llPathBuf.Append(stageDir.AsUtf8());
llPathBuf.Append("/out.ll"u8);
var stagedBinBuf = new StringBuf(128);
stagedBinBuf.Append(stageDir.AsUtf8());
stagedBinBuf.Append("/out.bin"u8);

// A compiler given by name is looked up on the PATH, which `env` does; an absolute path is started as it is.
ReadOnlySpan<byte> cc = cliPool.Get(ccPath);
bool searchCc = cc.Length == 0 || cc[0] != (byte)'/';
var ccProgram = new StringBuf(64);
if (searchCc) ccProgram.Append("/usr/bin/env"u8);
else ccProgram.Append(cc);

// Messages name the compiler as it was asked for.
ReadOnlySpan<byte> ccName = Bytes.Eq(cc, "/usr/bin/clang-18"u8) ? "clang-18"u8 : cc;

var clangCmd = new Command(ccProgram.AsUtf8());
if (searchCc)
{
    clangCmd.Arg("--"u8);
    clangCmd.Arg(cc);
}
clangCmd.Arg("-Wno-override-module"u8);
clangCmd.Arg(cliPool.Get(optFlag));
if (asan)
{
    clangCmd.Arg("-fsanitize=address,leak"u8);
    clangCmd.Arg("-fno-omit-frame-pointer"u8);
}
clangCmd.Arg(llPathBuf.AsUtf8());
clangCmd.Arg("-o"u8);
clangCmd.Arg(stagedBinBuf.AsUtf8());

// Every path from here on reaches the removal of the private directory.
int status = LinkStaged(llPathBuf.AsUtf8(), irBytes, in clangCmd, ccName, searchCc, stagedBinBuf.AsUtf8());

if (status == 0 && mode == 2)
{
    // Publish the requested IR first and the binary last, so that a failed step never leaves a new binary.
    if (hasEmitLlPath)
    {
        if (Fs.WriteAllBytes(cliPool.Get(emitLlPath), irBytes).IsErr(out _, out var emitErr))
        {
            ReportIoError("failed to write LLVM IR output"u8, emitErr.Error);
            status = 1;
        }
    }
    if (status == 0 && !MoveFile(stagedBinBuf.AsUtf8(), binPathBuf.AsUtf8()))
    {
        Stdio.WriteErr("vib: failed to move the binary to its output path\n"u8);
        status = 1;
    }
}
else if (status == 0)
{
    // Execute built binary for `vib run`. Ctrl-C can strand the private directory, so the IR goes first.
    RemoveScratch(llPathBuf.AsUtf8());
    var runCmd = new Command(stagedBinBuf.AsUtf8());
    for (int a = 0; a < runAppArgs.Count; a++)
    {
        runCmd.Arg(cliPool.Get(runAppArgs[a]));
    }

    var runRes = Process.Run(in runCmd);
    if (runRes.IsErr(out int appExitCode, out var runErr))
    {
        ReportIoError("failed to execute compiled program"u8, runErr.Error);
        status = 1;
    }
    else
    {
        status = appExitCode;
    }
}

RemoveScratch(stageDir.AsUtf8());
return status;

// Reserves `<parent>/.vib-<nonce>`, a new owner-only directory on the binary's filesystem, short even beside a long
// name. A relative one starts with `./`, so clang can't read a path inside it as an option.
static bool ReserveStageDirectory(ReadOnlySpan<byte> binPath, ref StringBuf stageDir)
{
    var nonce = new Vec<byte>();
    nonce.Resize(16, 0);
    if (File.OpenRead("/dev/urandom"u8).IsErr(out var opened, out var openErr))
    {
        ReportIoError("failed to open /dev/urandom"u8, openErr.Error);
        return false;
    }
    using var random = opened;
    if (random.Read(nonce.AsSpan()).IsErr(out int got, out var readErr))
    {
        ReportIoError("failed to read /dev/urandom"u8, readErr.Error);
        return false;
    }
    if (got != 16)
    {
        Stdio.WriteErr("vib: short read from /dev/urandom\n"u8);
        return false;
    }
    if (binPath[0] != (byte)'/') stageDir.Append("./"u8);
    stageDir.Append(binPath.Slice(0, Bytes.LastIndexOfByte(binPath, (byte)'/') + 1));
    stageDir.Append(".vib-"u8);
    for (int k = 0; k < nonce.Count; k++)
    {
        stageDir.AppendHex((long)nonce[k], 2);
    }

    // Without `-p`, an existing name fails, and a failed reservation is never removed.
    var mkdir = new Command("/bin/mkdir"u8);
    mkdir.Arg("-m"u8);
    mkdir.Arg("700"u8);
    mkdir.Arg("--"u8);
    mkdir.Arg(stageDir.AsUtf8());
    if (Succeeds(in mkdir)) return true;
    Stdio.WriteErr("vib: failed to create a private build directory\n"u8);
    return false;
}

// Writes the IR into the private directory and links it there: 0 with a nonempty binary, else clang's status or 1.
static int LinkStaged(
    ReadOnlySpan<byte> llPath,
    ReadOnlySpan<byte> irBytes,
    in Command clangCmd,
    ReadOnlySpan<byte> cc,
    bool searchCc,
    ReadOnlySpan<byte> stagedBin)
{
    if (Fs.WriteAllBytes(llPath, irBytes).IsErr(out _, out var writeLlErr))
    {
        ReportIoError("failed to write temporary LLVM IR"u8, writeLlErr.Error);
        return 1;
    }

    var clangRes = Process.Run(in clangCmd);
    if (clangRes.IsErr(out int clangRc, out var spawnErr))
    {
        var invoke = new StringBuf(64);
        invoke.Append("failed to invoke "u8);
        invoke.Append(cc);
        ReportIoError(invoke.AsUtf8(), spawnErr.Error);
        return 1;
    }
    // 127 is `env` saying that it found no such program.
    if (searchCc && clangRc == 127)
    {
        Stdio.WriteErr("vib: failed to invoke "u8);
        Stdio.WriteErr(cc);
        Stdio.WriteErr(" (NotFound)\n"u8);
        return 1;
    }
    if (clangRc != 0)
    {
        Stdio.WriteErr("vib: "u8);
        Stdio.WriteErr(cc);
        Stdio.WriteErr(" exited with code "u8);
        var rcBuf = new StringBuf(16);
        rcBuf.AppendInt(clangRc);
        rcBuf.AppendLine();
        Stdio.WriteErr(rcBuf.AsUtf8());
        return clangRc;
    }
    if (!TestPath("-s"u8, stagedBin))
    {
        Stdio.WriteErr("vib: "u8);
        Stdio.WriteErr(cc);
        Stdio.WriteErr(" exited with code 0 but wrote no binary\n"u8);
        return 1;
    }
    return 0;
}

// Publishing renames over the binary, so a binary path that exists must be a regular file or a link to one,
// never a node such as /dev/null. The IR is written in place, so its path is not restricted.
static bool IsReplaceable(ReadOnlySpan<byte> path)
{
    if (TestPath("-f"u8, path)) return true;
    if (!TestPath("-e"u8, path) && !TestPath("-L"u8, path)) return true;
    Stdio.WriteErr("vib: output path '"u8);
    Stdio.WriteErr(path);
    Stdio.WriteErr("' exists and is not a regular file\n"u8);
    return false;
}

static bool TestPath(ReadOnlySpan<byte> op, ReadOnlySpan<byte> path)
{
    var test = new Command("/usr/bin/test"u8);
    test.Arg(op);
    test.Arg(path);
    return Succeeds(in test);
}

// A rename within one filesystem: the output is the old file or the whole new binary, never a part.
static bool MoveFile(ReadOnlySpan<byte> source, ReadOnlySpan<byte> target)
{
    var mv = new Command("/bin/mv"u8);
    mv.Arg("-fT"u8);
    mv.Arg("--"u8);
    mv.Arg(source);
    mv.Arg(target);
    return Succeeds(in mv);
}

static void RemoveScratch(ReadOnlySpan<byte> path)
{
    var rm = new Command("/bin/rm"u8);
    rm.Arg("-rf"u8);
    rm.Arg("--"u8);
    rm.Arg(path);
    _ = Succeeds(in rm);
}

static bool Succeeds(in Command tool)
{
    return ExitOf(in tool) == 0;
}

// -1 where the program could not be run.
static int ExitOf(in Command tool)
{
    var result = Process.Run(in tool);
    if (result.IsErr(out int code, out _)) return -1;
    return code;
}

// The same file where both exist, else the same name in the same directory.
static bool NamesTheSameFile(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
{
    var firstPath = new StringBuf(128);
    var secondPath = new StringBuf(128);
    // A path that can't be normalized can't be written either.
    if (!PathText.Normalize(first, ref firstPath)) return false;
    if (!PathText.Normalize(second, ref secondPath)) return false;
    var same = new Command("/bin/sh"u8);
    same.Arg("-c"u8);
    same.Arg("[ \"$1\" = \"$2\" ] && exit 3; [ \"$1\" -ef \"$2\" ] && exit 3; case $1 in */*) a=${1%/*}/ ;; *) a=./ ;; esac; case $2 in */*) b=${2%/*}/ ;; *) b=./ ;; esac; [ \"${1##*/}\" = \"${2##*/}\" ] && [ \"$a\" -ef \"$b\" ] && exit 3; exit 0"u8);
    same.Arg("sh"u8);
    same.Arg(firstPath.AsUtf8());
    same.Arg(secondPath.AsUtf8());
    return ExitOf(in same) == 3;
}

// The binary is named after the first input: `.cs`, `.manifest` and `.csproj` are dropped, and `vib.manifest` or a
// directory gives the directory's name. Where that name is a directory, `.out` is added.
static void DeriveDefaultExePath(ReadOnlySpan<byte> firstInput, ref StringBuf outBin)
{
    int length = firstInput.Length;
    while (length > 1 && firstInput[length - 1] == (byte)'/') length -= 1;
    ReadOnlySpan<byte> input = firstInput.Slice(0, length);
    int slash = Bytes.LastIndexOfByte(input, (byte)'/');
    ReadOnlySpan<byte> baseName = input.Slice(slash + 1, length - slash - 1);
    if (Bytes.Eq(baseName, "vib.manifest"u8))
    {
        if (slash < 0) AppendDirectoryName("."u8, ref outBin);
        else AppendDirectoryName(input.Slice(0, slash + 1), ref outBin);
    }
    else if (baseName.Length == 0 || Bytes.Eq(baseName, "."u8) || Bytes.Eq(baseName, ".."u8))
    {
        AppendDirectoryName(input, ref outBin);
    }
    else
    {
        outBin.Append(baseName.Slice(0, baseName.Length - SourceSuffixLength(baseName)));
    }

    if (outBin.Length == 0) outBin.Append("a.out"u8);
    else if (TestPath("-d"u8, outBin.AsUtf8())) outBin.Append(".out"u8);
}

static int SourceSuffixLength(ReadOnlySpan<byte> name)
{
    if (name.Length > 3 && ManifestLoader.EndsWith(name, ".cs"u8)) return 3;
    if (name.Length > 7 && ManifestLoader.EndsWith(name, ".csproj"u8)) return 7;
    if (name.Length > 9 && ManifestLoader.EndsWith(name, ".manifest"u8)) return 9;
    return 0;
}

// Appends the directory's own name, or nothing where it has none. `.` and `..` don't say it, so the shell is asked,
// which answers through a file in a private directory.
static void AppendDirectoryName(ReadOnlySpan<byte> directory, ref StringBuf outName)
{
    int length = directory.Length;
    while (length > 1 && directory[length - 1] == (byte)'/') length -= 1;
    ReadOnlySpan<byte> trimmed = directory.Slice(0, length);
    int slash = Bytes.LastIndexOfByte(trimmed, (byte)'/');
    ReadOnlySpan<byte> last = trimmed.Slice(slash + 1, length - slash - 1);
    if (!Bytes.Eq(last, "."u8) && !Bytes.Eq(last, ".."u8))
    {
        outName.Append(last);
        return;
    }

    var scratch = new StringBuf(128);
    if (!ReserveStageDirectory("/tmp/name"u8, ref scratch)) return;
    var answer = new StringBuf(128);
    answer.Append(scratch.AsUtf8());
    answer.Append("/pwd"u8);
    var shell = new Command("/bin/sh"u8);
    shell.Arg("-c"u8);
    shell.Arg("unset CDPATH; cd -- \"$1\" && pwd -P > \"$2\""u8);
    shell.Arg("sh"u8);
    shell.Arg(directory);
    shell.Arg(answer.AsUtf8());
    if (Succeeds(in shell)) AppendLastName(answer.AsUtf8(), ref outName);
    RemoveScratch(scratch.AsUtf8());
}

static void AppendLastName(ReadOnlySpan<byte> answer, ref StringBuf outName)
{
    if (Fs.ReadAllBytes(answer, 8192).IsErr(out var bytes, out _)) return;
    ReadOnlySpan<byte> text = bytes.AsReadOnlySpan();
    int length = text.Length;
    if (length > 0 && text[length - 1] == (byte)'\n') length -= 1;
    int slash = Bytes.LastIndexOfByte(text.Slice(0, length), (byte)'/');
    outName.Append(text.Slice(slash + 1, length - slash - 1));
}

// Whether writing `output` would write one of the inputs, however either is spelled: the shell's `-ef` compares
// the files themselves, links followed. A directory input also stands for the project file and manifest in it.
static int CheckAgainstInputs(
    ReadOnlySpan<byte> output,
    in Vec<ByteSlice> inputs,
    in BytePool cliPool,
    in SourceTable sources,
    in ManifestBundle bundle)
{
    var path = new StringBuf(128);
    // A path that can't be normalized can't be written either.
    if (!PathText.Normalize(output, ref path)) return 0;
    var same = new Command("/bin/sh"u8);
    same.Arg("-c"u8);
    same.Arg("out=$1; shift; for f; do [ \"$out\" -ef \"$f\" ] && exit 3; if [ -d \"$f\" ]; then for p in \"$f\"/*.csproj \"$f\"/vib.manifest; do [ \"$out\" -ef \"$p\" ] && exit 3; done; fi; done; exit 0"u8);
    same.Arg("sh"u8);
    same.Arg(path.AsUtf8());
    for (int k = 0; k < inputs.Count; k++)
    {
        // A directory written with a trailing `/` cannot be normalized and goes as it is.
        if (PathText.Normalize(cliPool.Get(inputs[k]), ref path)) same.Arg(path.AsUtf8());
        else same.Arg(cliPool.Get(inputs[k]));
    }
    for (int k = 0; k < sources.Files.Count; k++) same.Arg(sources.GetPath(k));
    for (int k = 0; k < bundle.ReadFiles.Count; k++) same.Arg(bundle.ReadPool.Get(bundle.ReadFiles[k]));
    // Exit 3 is a match, 0 none, anything else a failure.
    int compared = ExitOf(in same);
    if (compared == 0) return 0;
    if (compared == 3)
    {
        Stdio.WriteErr("vib: output path '"u8);
        Stdio.WriteErr(output);
        Stdio.WriteErr("' is one of the program's inputs\n"u8);
        return 2;
    }
    Stdio.WriteErr("vib error: could not compare output path '"u8);
    Stdio.WriteErr(output);
    Stdio.WriteErr("' with the program's inputs\n"u8);
    return 1;
}

static void ApplyAsanAttributes(ReadOnlySpan<byte> src, ref StringBuf dst)
{
    ReadOnlySpan<byte> pCold = ") noreturn cold nounwind {"u8;
    ReadOnlySpan<byte> pNounwind = ") nounwind {"u8;
    ReadOnlySpan<byte> pAttr2 = ") #2 {"u8;
    ReadOnlySpan<byte> pDefAttr2 = "attributes #2 = { nounwind }"u8;

    // Rewrite only IR declarations, never spellings embedded in a byte constant or quoted symbol.
    int start = 0;
    while (start < src.Length)
    {
        int end = start;
        while (end < src.Length && src[end] != (byte)'\n') end += 1;
        ReadOnlySpan<byte> line = src.Slice(start, end - start);
        bool hasCr = line.Length > 0 && line[line.Length - 1] == (byte)'\r';
        ReadOnlySpan<byte> core = hasCr ? line.Slice(0, line.Length - 1) : line;
        if (Bytes.Eq(core, pDefAttr2))
        {
            dst.Append("attributes #1 = { nounwind sanitize_address }\nattributes #3 = { noreturn cold nounwind sanitize_address }"u8);
        }
        else if (!MatchesAt(core, 0, "define "u8))
        {
            dst.Append(core);
        }
        else if (core.Length >= pCold.Length && MatchesAt(core, core.Length - pCold.Length, pCold))
        {
            dst.Append(core.Slice(0, core.Length - pCold.Length));
            dst.Append(") #3 {"u8);
        }
        else if (core.Length >= pNounwind.Length && MatchesAt(core, core.Length - pNounwind.Length, pNounwind))
        {
            dst.Append(core.Slice(0, core.Length - pNounwind.Length));
            dst.Append(") #1 {"u8);
        }
        else if (core.Length >= pAttr2.Length && MatchesAt(core, core.Length - pAttr2.Length, pAttr2))
        {
            dst.Append(core.Slice(0, core.Length - pAttr2.Length));
            dst.Append(") #1 {"u8);
        }
        else
        {
            dst.Append(core);
        }
        if (hasCr) dst.AppendAscii((byte)'\r');
        if (end < src.Length) dst.AppendAscii((byte)'\n');
        start = end + 1;
    }
}

static bool MatchesAt(ReadOnlySpan<byte> text, int pos, ReadOnlySpan<byte> pat)
{
    if (pos + pat.Length > text.Length) return false;
    return Bytes.Eq(text.Slice(pos, pat.Length), pat);
}

static void ReportIoError(ReadOnlySpan<byte> context, IoError err)
{
    var sb = new StringBuf(96);
    sb.Append("vib: "u8);
    sb.Append(context);
    sb.Append(" ("u8);
    sb.Append(err.KindName());
    sb.Append(")\n"u8);
    Stdio.WriteErr(sb.AsUtf8());
}

static void PrintUsage()
{
    Stdio.WriteErr("Usage: vib <check|emit-ll|build|run> <manifest|dir|file.cs...> [-o out] [--emit-ll out.ll] [-O0..-O3] [--cc clang] [--sysroot dir] [--asan] [--no-std] [-- args...]\n"u8);
}
