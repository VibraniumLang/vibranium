"""The fresh seeded bugs: the only ones whose recall says something about bugs the conformance tool has not seen.

Write them after the program generator is frozen, from the compiler code and docs/SPEC.md, without reading the generator
(eng/conformance) or any seeded-bug result, and name here the generator commit they were written against. Commit the list
and pin it (fresh_sha256 in seeded-plan.txt) before that generator first runs on it. Never drop or edit a fresh bug
because it was missed; a repair after a compiler change must plant the same bug. Once the generator changes in answer to
these bugs they are no longer fresh: move them to mutations.py and write new ones.

Each bug is a call like those in mutations.py, with its file names (import mutations):

    bug("N1-name", "self-checker", "what is planted", (mutations.SELF_CHECK, "old text, found once", "new text"))

At least 20 are expected. seed-bug.py runs them with the catalog, reports their recall beside the gate and never gates
on it.

Written against commit ad92a17, without reading its generator. The comment above each bug names a program that shows it
and what goes wrong there.
"""

import mutations

MIR = "src/Vibranium.Compiler.Core/Mir.cs"
SELF_BINDER = "src/vib-self/Lower/DeclBinder.cs"
STD_RUNTIME = "src/Vibranium.Std/Native/x86_64-linux-gnu/vib_std.ll"
STRMAP = "src/Vibranium.Std/Collections/StrMap.cs"
STD_HASHES = "src/Vibranium.Frontend.Roslyn/TrustedRuntimeSources.Hashes.cs"

BUGS = []


def bug(bug_id, layer, title, *edits, narrow=""):
    BUGS.append({"id": bug_id, "layer": layer, "title": title, "edits": edits, "narrow": narrow})


# --- Stage-0's checker and lowering ---

# Span<int> s = MakeVec(7).AsSpan(); with a later use of s: the temporary Vec dies at the end of the statement, so this is
# VIB007. It is accepted, and s points into freed memory.
bug("N1-temporary-view-escape", "analysis", "a view of a temporary may be kept in a local",
    (mutations.ANALYSIS,
     "                        CheckDanglingRvalueTempLoans(dId, producedLoans, intr.Span, emitDiagnostics);\n                        // N141:",
     "                        // N141:"))

# Span<int> s = v.AsSpan(); int n = v.Count; s[0] = n; reads v under a live exclusive borrow, which is VIB003. It is
# accepted; the same program with v[0] in place of v.Count is still rejected.
bug("N2-count-under-exclusive-borrow", "analysis", "reading Count or Capacity of a Vec never conflicts with a borrow",
    (mutations.ANALYSIS,
     "                    default:\n                        // OptionIsSome, ResultIsOk, VecCount, VecCapacity, SpanLength\n",
     "                    case MirIntrinsicKind.VecCount:\n                    case MirIntrinsicKind.VecCapacity:\n                        break;\n\n                    default:\n                        // OptionIsSome, ResultIsOk, SpanLength\n"))

# var f = Open(); if (c) { f.Dispose(); } leaves f open on the other path, which is VIB006. It is accepted, and the
# resource leaks when c is false.
bug("N3-linear-join", "analysis", "a linear resource consumed on one branch counts as consumed after the join",
    (mutations.ANALYSIS,
     "                if (incoming.MayBeLiveLinear[i] && !MayBeLiveLinear[i])\n                {\n                    MayBeLiveLinear[i] = true;",
     "                if (!incoming.MayBeLiveLinear[i] && MayBeLiveLinear[i])\n                {\n                    MayBeLiveLinear[i] = false;"))

# Result<int, Box> r = Err(new Box(1)); Use(r); Use(r); with a by-value parameter: the second use is VIB001. r counts as
# Copy, so both are accepted and the two copies share one Box.
bug("N4-result-copy-ignores-error", "analysis", "Result<T, E> is Copy whenever T is, whatever E is",
    (MIR,
     "                return IsCopyCore(res.Ok, visited) && IsCopyCore(res.Err, visited);",
     "                return IsCopyCore(res.Ok, visited);"))

# static int F(int n) => n + (n = 5); C# reads the left n before the assignment, so F(1) is 6. It gives 10. n + Step(ref n)
# goes wrong the same way; a local in place of the parameter does not.
bug("N5-parameter-operand-order", "stage0-lowering", "a parameter read as a left operand is not saved before the right operand runs",
    (mutations.EXPRESSIONS,
     "                var t = MapMirType(SubstituteType(pr.Type));\n                return SnapshotCopyOperandIfNeeded(new MirOperand.CopyOrMove(place, t, span), t, span);",
     "                var t = MapMirType(SubstituteType(pr.Type));\n                return new MirOperand.CopyOrMove(place, t, span);"),
    narrow="only an operand to the right that assigns the same parameter shows it")

# class Node { public Vec<int> Items; public Node(bool b) { if (b) { Items = new Vec<int>(); } } } leaves Items null when b
# is false, which is VIB008. The constructor is accepted, or reported with another ID.
bug("N6-constructor-branch-assignment", "stage0-lowering", "a constructor field assigned on one branch counts as assigned after the join",
    (mutations.LOWERER, "                    destSet.IntersectWith(cur);", "                    destSet.UnionWith(cur);"))

# Result<int, string> r = Parse(x); int n = r.UnwrapOrDefault(); is valid: only the Ok payload must be zero-safe. It is
# rejected with VIB008, because string is not zero-safe.
bug("N7-unwrap-or-default-payload", "frontend", "Result.UnwrapOrDefault() requires a zero-safe error type instead of a zero-safe Ok type",
    (mutations.GATE,
     """                    if (!VibraniumSymbolHelpers.IsZeroSafeTypeSymbol(genericOwner.TypeArguments[0], _compilation))
                    {
                        Emit(
                            VibraniumDiagnosticIds.NullOrZeroUnsafe,
                            $"'Result<""",
     """                    if (!VibraniumSymbolHelpers.IsZeroSafeTypeSymbol(genericOwner.TypeArguments[1], _compilation))
                    {
                        Emit(
                            VibraniumDiagnosticIds.NullOrZeroUnsafe,
                            $"'Result<"""))

# --- Stage-0's LLVM back end ---

# double x = 0.0; double d = x / x; if (d != d) prints on .NET and must print natively. The comparison is false for NaN.
bug("N8-nan-not-equal", "stage0-backend", "!= on floating-point numbers is false when an operand is NaN",
    (mutations.STAGE0_LLVM,
     "MirBinaryOp.Ne => $\"fcmp une {lhsLlvm} {lhs}, {rhs}\",",
     "MirBinaryOp.Ne => $\"fcmp one {lhsLlvm} {lhs}, {rhs}\","))

# Option<Box> o = Some(new Box(1)); Box b = o.UnwrapOr(new Box(2)); keeps the first Box and must free the second, which
# leaks. A Vec fallback leaks in the same way.
bug("N9-unwrap-or-fallback-leak", "stage0-backend", "Option.UnwrapOr does not free the fallback it did not choose",
    (mutations.STAGE0_LLVM,
     "                SpillAndDropValueIfNeeded(intr.ResultType, fallbackVal);\n                string someVal = NextTemp();",
     "                string someVal = NextTemp();"))

# var cur = head.AsMut(); Option<Box> old = cur.Take(); must leave None in head. head keeps the value, so it prints as Some
# afterwards, and the box is freed twice.
bug("N10-cursor-take-keeps-value", "stage0-backend", "Take() through an OptionMut cursor leaves the value in place",
    (mutations.STAGE0_LLVM,
     """                EmitInst($"store {optLlvm} zeroinitializer, ptr {slotPtr}");
                AssignIntrinsicResult(intr, prev);
                break;
            }

            case MirIntrinsicKind.OptionMutReplace:""",
     """                AssignIntrinsicResult(intr, prev);
                break;
            }

            case MirIntrinsicKind.OptionMutReplace:"""))

# --- the Analyzer alone ---

# static Box Steal(Holder h) => h.Inner; moves a field out of a borrowed class, which is VIB005. The Analyzer shows VIB004
# in the editor, while the compiler reports VIB005.
bug("N11-analyzer-field-move-id", "analyzer", "the Analyzer reports an illegal field move under the ID of a shared-borrow mutation",
    (mutations.ANALYZER,
     "        [VibraniumDiagnosticIds.IllegalFieldOrElementMove] = IllegalFieldOrElementMoveRule,",
     "        [VibraniumDiagnosticIds.IllegalFieldOrElementMove] = MutateThroughSharedBorrowRule,"))

# Any VIB008 program, such as string s = null!; or new Box[3] with a class Box. The host throws on the undeclared rule and
# shows AD0001 in place of VIB008.
bug("N12-analyzer-undeclared-rule", "analyzer", "the Analyzer does not declare VIB008 among the rules it supports",
    (mutations.ANALYZER,
     "            EscapingBorrowRule,\n            NullOrZeroUnsafeRule);",
     "            EscapingBorrowRule);"))

# --- the self-hosted compiler ---

# A raw string of several lines, one of them indented further than the closing quotes (a JSON or code sample): the extra
# spaces belong to the text. They are dropped, so the string prints flush left.
bug("N13-self-raw-string-indent", "self-frontend", "self strips all leading white space from the lines of a raw string",
    (mutations.SELF_LEXER,
     "        int actualSkip = matchLen < indentLen ? lineLen : indentLen;",
     "        int actualSkip = matchLen < indentLen ? lineLen : wsRem - lineStart;"))

# if (x is not 1 or 2): C# reads it as (not 1) or 2, which is true for x == 2. self reads not (1 or 2), which is false.
bug("N14-self-pattern-not-precedence", "self-frontend", "self's not pattern takes in a following or",
    (mutations.SELF_PARSER,
     "            int sub = ParsePatternNot(ref ctx,",
     "            int sub = ParsePatternOr(ref ctx,"))

# static ref int Pick(ref int a, ref int b) => ref a; needs [return: LifetimeOf("a")] or is VIB007. self accepts it.
# With three borrowed parameters it still reports.
bug("N15-self-elision-two-inputs", "self-binder", "self lets a function with two borrowed inputs return a borrow without LifetimeOf",
    (SELF_BINDER,
     "            else if (returnsView && (hasImplicitThis || unannotatedBorrowedParams >= 2))",
     "            else if (returnsView && (hasImplicitThis || unannotatedBorrowedParams > 2))"))

# byte b = 1; Console.WriteLine(~b); prints -2 in C#, since ~ promotes byte to int. self computes it in eight bits and
# prints 254.
bug("N16-self-complement-promotion", "self-lowering", "self does not promote byte, short and the like to int for ~",
    (mutations.SELF_LOWERER,
     """            if (types.IntBitWidth(subType) < 32)
            {
                subOp = EmitCastToTemp(subOp, TypeIds.I32, tokIdx, ref fctx, ref mir);
                subType = TypeIds.I32;
            }
        }

        MirUnOp unOp""",
     """        }

        MirUnOp unOp"""))

# static long Sum(int i, uint u) => i + u; is a long addition in C#. self takes uint for it and rejects the program with
# VIB000. u + i still works.
bug("N17-self-int-plus-uint", "self-lowering", "self promotes a signed left operand and a uint to uint instead of long",
    (mutations.SELF_LOWERER,
     """        if (b == TypeIds.U32 && types.IsSignedInteger(a))
        {
            if (aExprId >= 0 && ClassifyByValueConversionWithCtx(aExprId, a, TypeIds.U32, in fctx, in names, in bctx, in ast, in ta, in types) >= 0)
            {
                return TypeIds.U32;
            }
            return TypeIds.I64;
        }
""", ""))

# class Counter { int n; [Mut] public void Inc() { n += 1; } public void Peek() { Inc(); } }: Peek borrows this shared, so
# the call is VIB004. self accepts it, while n += 1 written directly in Peek is still rejected.
bug("N18-self-mut-call-on-shared-this", "self-checker", "self lets an unmarked method call a [Mut] method on this",
    (mutations.SELF_CHECK,
     "        if (root.Mode == PassMode.ThisShared && (pl.ProjCount > 0 || isMethodOrRef))",
     "        if (root.Mode == PassMode.ThisShared && pl.ProjCount > 0)"))

# static Box Steal(ref Box b) => b; moves out of the caller's variable, which is VIB005. self accepts it, and caller and
# result both free the box. An in parameter is still rejected.
bug("N19-self-move-out-of-ref", "self-checker", "self lets a non-Copy value be moved out of a ref parameter",
    (mutations.SELF_CHECK,
     "            (loc.Mode == PassMode.In || loc.Mode == PassMode.Ref || loc.Mode == PassMode.Out ||\n             loc.Mode == PassMode.ThisShared",
     "            (loc.Mode == PassMode.In || loc.Mode == PassMode.Out ||\n             loc.Mode == PassMode.ThisShared"))

# byte b = 200; double d = b; gives 200. self converts it as a signed byte and gives -56. ushort from 32768 up is wrong in
# the same way; uint and ulong are right.
bug("N20-self-small-unsigned-to-float", "self-backend", "self converts byte and ushort to floating point as if they were signed",
    (mutations.SELF_LLVM,
     "            body.Append(types.IsUnsignedInteger(srcTypeId) ? \" = uitofp \"u8 : \" = sitofp \"u8);",
     "            body.Append(srcTypeId == TypeIds.U32 || srcTypeId == TypeIds.U64 ? \" = uitofp \"u8 : \" = sitofp \"u8);"))

# --- the native runtime and the library ---

# Dropping a left-deep tree (a parsed 1+2+3+... with a leaf on the right of each node) of more than 64 levels: every level
# leaves one entry waiting. When the list moves to the heap its upper half is lost, and the drop follows garbage pointers.
bug("N21-runtime-drop-list-growth", "runtime", "the list of pending drops copies half of its entries when it first grows",
    (mutations.RUNTIME, "  %old_bytes = shl i64 %cap, 4\n", "  %old_bytes = shl i64 %cap, 3\n"),
    narrow="only a drop with more than 64 objects waiting at once shows it")

# var v = new Vec<int>(); v.Resize(n, 0); with n == -1 must panic with "Vec length cannot be negative". It panics with
# "Vec capacity overflow".
bug("N22-runtime-resize-message", "runtime", "a negative Resize length panics with the capacity message",
    (mutations.RUNTIME,
     "  call void @__vib_panic(ptr @.rt.neglen, i64 29)",
     "  call void @__vib_panic(ptr @.rt.capov, i64 21)"),
    narrow="only Resize with a negative length shows it")

# File.OpenAppend(path) or File.AppendAllText(path, text) on a file that does not exist creates it. The native program gets
# a not-found error; on .NET it works.
bug("N23-std-append-create", "library", "opening a file for appending does not create it",
    (STD_RUNTIME,
     "  %flags = select i1 %isappend, i32 525633, i32 %flags0",
     "  %flags = select i1 %isappend, i32 525569, i32 %flags0"),
    narrow="only appending to a missing file shows it")

# A StrMap with keys of different lengths: remove an early key, then add until the map grows. The entries that moved down
# keep the length of the key that stood there before, so Get and Contains miss keys that are present, natively and on
# .NET alike. The second edit keeps the library's source hash right, as its generator would.
bug("N24-std-map-compaction", "library", "StrMap does not move the key lengths when it closes the gaps of removed keys",
    (STRMAP,
     "                    _start[w] = _start[r];\n                    _len[w] = _len[r];\n",
     "                    _start[w] = _start[r];\n"),
    (STD_HASHES,
     "F18784ADB4BCEA4DE1EF67AA834C9498510AE41FBBA31844148E6154B6988DEF",
     "E4556BF5316184607E0D0619BB29D989988B0CFB99AC4DD661A693D0CDACC9EB"))
