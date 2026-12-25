"""The catalog of seeded bugs: small edits that each plant one realistic compiler bug.

The conformance tool was tuned on these bugs, or widened after a rehearsal showed which of them it missed, the U bugs
included. Catching them shows that the tool still finds what it was taught; it is no estimate of what it finds among
bugs it has not seen, which only fresh.py gives. The first 36 are the ones docs/CONFORMANCE.md 6.15 to 6.21 names and
nine added beside them; the U bugs were written from the compiler code and docs/SPEC.md. A bug that is missed stays in
the list and counts as missed. narrow says when few programs can show a bug. If a compiler change moves an edited line,
repair the edit so that it plants the same bug; seed-bug.py refuses an edit whose text is not found exactly once, and
seeded-plan.txt pins this file's SHA-256.
"""

ANALYSIS = "src/Vibranium.Analysis/BorrowAndMoveAnalyzer.cs"
GATE = "src/Vibranium.Frontend.Roslyn/SyntaxAndSymbolGatekeeper.cs"
SUBSET = "src/Vibranium.Frontend.Roslyn/SyntaxAndSymbolGatekeeper.Subset.cs"
CUTS = "src/Vibranium.Frontend.Roslyn/SubsetDeclarationCuts.cs"
LOWERER = "src/Vibranium.Frontend.Roslyn/CfgMirLowerer.cs"
ANALYZER = "src/Vibranium.Analyzer/VibraniumDiagnosticAnalyzer.cs"
STAGE0_LLVM = "src/Vibranium.Backend.Llvm/Llvm18Emitter.cs"
SELF_CHECK = "src/vib-self/Check/OwnershipChecker.cs"
SELF_LEXER = "src/vib-self/Lex/Lexer.cs"
SELF_LLVM = "src/vib-self/Llvm/LlvmEmitter.cs"
RUNTIME = "src/Vibranium.Core/Native/x86_64-linux-gnu/vib_rt.ll"
SYMBOLS = "src/Vibranium.Frontend.Roslyn/VibraniumSymbolHelpers.cs"
EXPRESSIONS = "src/Vibranium.Frontend.Roslyn/CfgMirLowerer.Expressions.cs"
SELF_LOWERER = "src/vib-self/Lower/FuncLowerer.cs"
SELF_PARSER = "src/vib-self/Parse/Parser.cs"

BUGS = []


def bug(bug_id, layer, title, *edits, narrow=""):
    BUGS.append({"id": bug_id, "layer": layer, "title": title, "edits": edits, "narrow": narrow})


# --- the ownership and borrow analysis that Stage-0 and the Analyzer share ---

S2 = (ANALYSIS,
      "                        (retained ? operandPaths : movedPaths).Any(loan.Path.Overlaps);",
      "                        retained && operandPaths.Any(loan.Path.Overlaps);")
S6 = (ANALYSIS,
      "if (!isBorrowedNonStackLocal && loan.Kind == LoanKind.PlaceBorrow && loan.Path is not null && loan.Path.Overlaps(exitingPath))",
      "if (!isBorrowedNonStackLocal && loan.Kind == LoanKind.PlaceBorrow && loan.IsActiveExclusive && loan.Path is not null && loan.Path.Overlaps(exitingPath))")
CREATE = (ANALYSIS,
          "                        (isExclusive || loan.IsActiveExclusive))",
          "                        loan.IsActiveExclusive)")

bug("S1-use-after-move", "analysis", "a moved local still counts as initialized",
    (ANALYSIS,
     "            if (cur.Kind == LocalInitKind.Initialized)\n            {\n                return;\n            }\n\n            if (cur.Kind != LocalInitKind.Moved && local.Type is MirType.StructType structType)",
     "            if (cur.Kind is LocalInitKind.Initialized or LocalInitKind.Moved)\n            {\n                return;\n            }\n\n            if (cur.Kind != LocalInitKind.Moved && local.Type is MirType.StructType structType)"))
bug("S2-move-while-borrowed", "analysis", "a move conflicts only with borrows of the same call", S2)
bug("S3-escape-stack-view", "analysis", "returning a view of stack storage is not VIB007",
    (ANALYSIS,
     "if (loan.Kind is LoanKind.SnapshotOrigin or LoanKind.ReservedOverlap) continue;",
     "if (loan.Kind is LoanKind.SnapshotOrigin or LoanKind.ReservedOverlap or LoanKind.LocalStack) continue;"))
bug("S4-mutate-through-shared", "analysis", "assigning to a borrowed pattern binding is accepted",
    (ANALYSIS,
     "                    CheckWrittenDestination(a.Target, a.Span, emitDiagnostics);\n",
     "                    if (emitDiagnostics && IsMutatingThroughSharedBorrow(a.Target, isIndirectOrMethodReceiver: false))\n                    {\n                        Emit(VibraniumDiagnosticIds.MutateThroughSharedBorrow, \"Cannot mutate through a shared borrow.\", a.Span);\n                    }\n"))
bug("S5-mutate-while-borrowed", "analysis", "a write conflicts only with mutable borrows",
    (ANALYSIS,
     "                    if (loan.Kind == LoanKind.PlaceBorrow && loan.Path is not null &&\n                        (!isRebindingByValueViewParam ||",
     "                    if (loan.Kind == LoanKind.PlaceBorrow && loan.IsActiveExclusive && loan.Path is not null &&\n                        (!isRebindingByValueViewParam ||"))
bug("S6-scope-exit-while-borrowed", "analysis", "a local may leave its scope under a live shared borrow", S6)
bug("L1-linear-scope-exit", "analysis", "a linear resource left undisposed at the end of its scope is accepted",
    (ANALYSIS,
     "                            if (emitDiagnostics)\n                            {\n                                var local = _fn.Locals[id];",
     "                            if (emitDiagnostics && _fn.Locals[id].IsUsingVar)\n                            {\n                                var local = _fn.Locals[id];"))

# --- the Roslyn front end that Stage-0 and the Analyzer share ---

bug("F1-goto-accepted", "frontend", "only goto case and goto default are rejected, labels are accepted",
    (GATE, "case GotoStatementSyntax gotoStmt:", "case GotoStatementSyntax gotoStmt when gotoStmt.CaseOrDefaultKeyword.RawKind != 0:"),
    (SUBSET, "SyntaxKind.SlicePattern or SyntaxKind.LabeledStatement or", "SyntaxKind.SlicePattern or"),
    (SUBSET, "SyntaxKind.EmptyStatement or SyntaxKind.BreakStatement or", "SyntaxKind.EmptyStatement or SyntaxKind.LabeledStatement or SyntaxKind.BreakStatement or"))
bug("F2-preprocessor-cut-off", "frontend", "only #define and #undef are cut, not the conditional directives",
    (CUTS,
     "directive.Kind() is SyntaxKind.IfDirectiveTrivia or\n                    SyntaxKind.ElifDirectiveTrivia or SyntaxKind.ElseDirectiveTrivia or SyntaxKind.EndIfDirectiveTrivia or\n                    SyntaxKind.DefineDirectiveTrivia",
     "directive.Kind() is SyntaxKind.DefineDirectiveTrivia"))
bug("F4-stage0-drop-nonunion-label", "frontend", "a not or or label of a switch statement over a union is never taken",
    (LOWERER,
     "            if (swapTargets)\n            {\n                (trueTarget, falseTarget) = (falseTarget, trueTarget);\n            }",
     "            if (swapTargets)\n            {\n                (trueTarget, falseTarget) = (falseTarget, trueTarget);\n            }\n            if (isPat.Pattern is INegatedPatternOperation or IBinaryPatternOperation && FindSwitchForPattern(isPat.Pattern.Syntax) is SwitchStatementSyntax)\n            {\n                trueTarget = falseTarget;\n            }"))

# --- the Analyzer alone ---

bug("A1-analyzer-drops-vib007", "analyzer", "the Analyzer does not report VIB007",
    (ANALYZER,
     "            foreach (var diag in check(compilation).Diagnostics)\n            {",
     "            foreach (var diag in check(compilation).Diagnostics)\n            {\n                if (diag.Id == VibraniumDiagnosticIds.EscapingBorrow) continue;"))
bug("A2-analyzer-vib006-id", "analyzer", "the Analyzer reports VIB006 as VIB000",
    (ANALYZER, "        [VibraniumDiagnosticIds.LinearResourceViolation] = LinearResourceViolationRule,\n", ""))

# --- the self-hosted checker and front end ---

X2 = (SELF_CHECK,
      "                if (LoansOverlap(in active, in directTarget, in mir))",
      "                if (!isMove && LoansOverlap(in active, in directTarget, in mir))")
X3 = (SELF_CHECK,
      "if (isBorrowCarrier[exitingLocalId] == 0 && active.Kind == LoanKinds.Place && active.RootLocalId == exitingLocalId)",
      "if (isBorrowCarrier[exitingLocalId] == 0 && active.IsActiveMut != 0 && active.Kind == LoanKinds.Place && active.RootLocalId == exitingLocalId)")
X5 = (SELF_CHECK,
      "            if (!isExclusive && active.IsActiveMut == 0) continue;",
      "            if (active.IsActiveMut == 0) continue;")

bug("X1-self-use-after-move", "self-checker", "self does not report a use of a moved value",
    (SELF_CHECK,
     "if (!emitDiags || slotId < 0 || state[slotId] == InitOk) return;",
     "if (!emitDiags || slotId < 0 || state[slotId] == InitOk || state[slotId] == InitMoved) return;"))
bug("X2-self-move-while-borrowed", "self-checker", "self accepts a move of a borrowed local", X2)
bug("X3-self-scope-exit", "self-checker", "self lets a local leave its scope under a live shared borrow", X3)
bug("X4-self-escape", "self-checker", "self accepts returning a view of stack storage",
    (SELF_CHECK,
     "            if (ln.Kind == LoanKinds.StackSpan)\n            {\n                diags.ReportTok(VibCodes.EscapingBorrow, tok, \"Cannot return a reference or view backed by stack-allocated storage.\"u8);\n                return;\n            }",
     "            if (ln.Kind == LoanKinds.StackSpan) continue;"))
bug("X5-self-borrow-while-borrowed", "self-checker", "self accepts a mutable borrow under a live shared borrow", X5)
bug("X6-self-overlapping-arguments", "self-checker", "self reports VIB002 only for two mutable arguments",
    (SELF_CHECK, "if (si.IsMut == 0 && sj.IsMut == 0) continue;", "if (si.IsMut == 0 || sj.IsMut == 0) continue;"))
bug("X7-self-mutate-in-parameter", "self-checker", "self accepts mutation through an in parameter",
    (SELF_CHECK,
     "        bool rootIsSharedRef =\n            root.Mode == PassMode.In ||\n            ((root.Flags",
     "        bool rootIsSharedRef =\n            ((root.Flags"))
bug("XV1-self-overwrite-keeps-old-loans", "self-checker", "a reassigned view keeps the borrows of its old value",
    (SELF_CHECK,
     "            if (curLoans[r].CarrierId != carrierId)",
     "            if (curLoans[r].CarrierId != carrierId || curLoans[r].LoanVal.Kind == LoanKinds.Place)"))
bug("XF1-self-preprocessor-cut-off", "self-frontend", "self cuts only #define and #undef, not the conditional directives",
    (SELF_LEXER,
     "        if (Bytes.Eq(kw, \"if\"u8) || Bytes.Eq(kw, \"elif\"u8) || Bytes.Eq(kw, \"else\"u8) ||\n            Bytes.Eq(kw, \"endif\"u8) || Bytes.Eq(kw, \"define\"u8) || Bytes.Eq(kw, \"undef\"u8))",
     "        if (Bytes.Eq(kw, \"define\"u8) || Bytes.Eq(kw, \"undef\"u8))"))

# --- Stage-0's LLVM back end ---

bug("B1-stage0-shift-mask", "stage0-backend", "the shift count is not masked",
    (STAGE0_LLVM, "EmitInst($\"{res} = {shiftOp} {lhsLlvm} {lhs}, {masked}\");", "EmitInst($\"{res} = {shiftOp} {lhsLlvm} {lhs}, {matchedRhs}\");"))
bug("B2-stage0-arith-shift", "stage0-backend", "a signed right shift is arithmetic only for long",
    (STAGE0_LLVM, "MirBinaryOp.Shr => isUnsigned ? \"lshr\" : \"ashr\",", "MirBinaryOp.Shr => isUnsigned || lhsBits < 64 ? \"lshr\" : \"ashr\","))
bug("B3-stage0-div-zero", "stage0-backend", "no check for division by zero",
    (STAGE0_LLVM, "                EmitPanicIfTrue(isZero, \"attempt to divide by zero\");\n", ""))
bug("B4-stage0-vec-growth", "stage0-backend", "the first allocation of a Vec has the size for its old capacity",
    (STAGE0_LLVM, "EmitInst($\"{nextCap64} = zext i32 {nextCap} to i64\");", "EmitInst($\"{nextCap64} = zext i32 {nonZeroGrown} to i64\");"))
bug("B5-stage0-widening-sign", "stage0-backend", "a widening conversion takes its signedness from the target type",
    (STAGE0_LLVM, "string extOp = MirType.IsUnsignedInteger(srcType) ? \"zext\" : \"sext\";", "string extOp = MirType.IsUnsignedInteger(cast.TargetType) ? \"zext\" : \"sext\";"))
bug("D1-stage0-overwrite-leak", "stage0-backend", "assigning to an owning local does not free its old value",
    (STAGE0_LLVM,
     "        if (directLocal.DropFlagName is not null)\n        {\n            EmitDropLocalIfLive(directLocal);\n        }\n\n",
     ""))

# --- the self-hosted LLVM back end ---

bug("XB1-self-shift-mask", "self-backend", "self does not mask the shift count",
    (SELF_LLVM,
     "                body.Append(fs.Text(lhs));\n                body.Append(\", \"u8);\n                body.Append(fs.Text(masked));",
     "                body.Append(fs.Text(lhs));\n                body.Append(\", \"u8);\n                body.Append(fs.Text(matchedRhs));"))
bug("XB2-self-float-to-unsigned", "self-backend", "self converts a float to an unsigned integer as if it were signed",
    (SELF_LLVM,
     "ReadOnlySpan<byte> satKind = types.IsUnsignedInteger(dstTypeId) ? \"fptoui\"u8 : \"fptosi\"u8;",
     "ReadOnlySpan<byte> satKind = types.IsUnsignedInteger(srcTypeId) ? \"fptoui\"u8 : \"fptosi\"u8;"))
bug("XB3-self-bounds-off-by-one", "self-backend", "self's bounds check lets index == length through",
    (SELF_LLVM,
     "        body.Append(fs.Text(oob));\n        body.Append(\" = icmp uge i32 \"u8);\n        body.Append(fs.Text(idxI32));",
     "        body.Append(fs.Text(oob));\n        body.Append(\" = icmp ugt i32 \"u8);\n        body.Append(fs.Text(idxI32));"))
bug("XD1-self-option-payload-leak", "self-backend", "dropping an Option does not drop its payload",
    (SELF_LLVM, "                    EmitDropFieldWithWorklist(ti.A, \"%val_ptr\"u8, in ast, in names, in types, ref ectx, ref sb);\n", ""))

# --- the native runtime both compilers link ---

bug("R1-runtime-print-neg-one", "runtime", "-1 is printed as an unsigned number",
    (RUNTIME, "  %is_neg = icmp slt i64 %val, 0\n", "  %is_neg = icmp slt i64 %val, -1\n"))
bug("R2-runtime-reserve-short", "runtime", "reserving more than twice the capacity allocates too little",
    (RUNTIME,
     "@llvm.umul.with.overflow.i64(i64 %newcap, i64 %elem)\n  %bytes = extractvalue { i64, i1 } %mul, 0",
     "@llvm.umul.with.overflow.i64(i64 %grown, i64 %elem)\n  %bytes = extractvalue { i64, i1 } %mul, 0"))

# --- the same check weakened on both sides, so that every compiler accepts the same unsafe program ---

bug("SX2-shared-move-while-borrowed", "analysis+self-checker", "S2 and X2 together", S2, X2)
bug("SX5-shared-mutate-while-borrowed", "analysis+self-checker", "a mutable borrow under a live shared borrow is accepted everywhere", CREATE, X5)
bug("SX6-shared-scope-exit", "analysis+self-checker", "S6 and X3 together", S6, X3)

# --- from the compiler code and SPEC: Stage-0 and the analysis it shares with the Analyzer ---

bug("U1-mut-receiver-overlap", "analysis", "a [Mut] receiver does not count as exclusive among the borrows of one call",
    (ANALYSIS,
     "                    bool excl = arg.PassKind is MirPassKind.Ref or MirPassKind.Out or MirPassKind.ImplicitThisMut;\n                    var paths = ExpandEffectivePaths(arg.BorrowPlace, prov);",
     "                    bool excl = arg.PassKind is MirPassKind.Ref or MirPassKind.Out;\n                    var paths = ExpandEffectivePaths(arg.BorrowPlace, prov);"))
bug("U2-move-borrowed-binding", "analysis", "a non-Copy value can be moved out of a borrowed pattern binding",
    (ANALYSIS,
     " or MirPassKind.ImplicitThisShared or MirPassKind.ImplicitThisMut ||\n                _isBorrowedPatternBinding[lid];",
     " or MirPassKind.ImplicitThisShared or MirPassKind.ImplicitThisMut;"))
bug("U3-string-zero-safe", "frontend", "string counts as zero-safe, so it can be left null by default",
    (SYMBOLS,
     "            case SpecialType.System_Double:\n                return true;\n            case SpecialType.System_String:\n",
     "            case SpecialType.System_Double:\n            case SpecialType.System_String:\n                return true;\n"))
bug("U4-stage0-property-postfix", "stage0-lowering", "++ and -- on a property give the new value for the postfix form and the old one for the prefix form",
    (EXPRESSIONS,
     "int propRetId = (!wantResult || !incDec.IsPostfix) ? propNewTemp : propOldTemp;",
     "int propRetId = (!wantResult || incDec.IsPostfix) ? propNewTemp : propOldTemp;"))
bug("U5-stage0-long-min", "stage0-backend", "the MIN / -1 check of long division tests the int minimum",
    (STAGE0_LLVM, "\"i64\" => \"-9223372036854775808\",", "\"i64\" => \"-2147483648\","))
bug("U6-stage0-slice-length", "stage0-backend", "a slice length is checked against the whole length, not against what is left after the start",
    (STAGE0_LLVM, "EmitInst($\"{bad2} = icmp ugt i32 {sliceLen}, {rem}\");", "EmitInst($\"{bad2} = icmp ugt i32 {sliceLen}, {totalLen}\");"))

# --- the Analyzer alone ---

bug("U7-analyzer-one-per-location", "analyzer", "the Analyzer reports one diagnostic per source location and drops a second rule at the same place",
    (ANALYZER,
     "            foreach (var diag in check(compilation).Diagnostics)\n            {",
     "            var reported = new HashSet<(string?, int)>();\n            foreach (var diag in check(compilation).Diagnostics)\n            {\n                if (!reported.Add((diag.Span.FilePath, diag.Span.Start))) continue;"))
bug("U8-analyzer-location", "analyzer", "the Analyzer reports a diagnostic at the end of its span",
    (ANALYZER,
     "return Location.Create(matchedTree, new TextSpan(start, length));",
     "return Location.Create(matchedTree, new TextSpan(start + length, 0));"),
    narrow="shows only where the position of a diagnostic is checked, at the VIB000 of a cut form")

# --- the self-hosted compiler ---

bug("U9-self-remainder-overflow", "self-backend", "self checks MIN by -1 for division but not for the remainder",
    (SELF_LLVM,
     "                EmitPanicIfTrue(isOvf, \"arithmetic overflow\"u8, ref ectx, ref fs, ref body);\n",
     "                if (op == MirBinOp.Div)\n                {\n                    EmitPanicIfTrue(isOvf, \"arithmetic overflow\"u8, ref ectx, ref fs, ref body);\n                }\n"))
bug("U10-self-field-overwrite-leak", "self-backend", "self does not drop the old value when a field or element is assigned",
    (SELF_LLVM,
     "ref body, out int dstTypeId);\n        ByteSlice projVal = EmitRvalueValue(in inst, in fn, in ast, in ta, in names, in types, in mir, ref ectx, ref fs, ref body);\n        if (RequiresCleanup(dstTypeId, in ast, in types))",
     "ref body, out int dstTypeId);\n        ByteSlice projVal = EmitRvalueValue(in inst, in fn, in ast, in ta, in names, in types, in mir, ref ectx, ref fs, ref body);\n        if (dst.ProjCount == 0 && RequiresCleanup(dstTypeId, in ast, in types))"))
bug("U11-self-reserve-not-mutating", "self-checker", "self does not count Vec.Reserve as a mutation",
    (SELF_CHECK,
     "            case MirIntrinsic.VecTruncate:\n            case MirIntrinsic.VecReserve:\n",
     "            case MirIntrinsic.VecTruncate:\n"))
bug("U12-self-linear-parameter", "self-checker", "self does not require a by-value linear parameter to be consumed",
    (SELF_CHECK, "inLin[i] = 1;", "inLin[i] = 0;"))
bug("U13-self-continue-scope-exit", "self-lowering", "continue leaves the loop body without its scope exits",
    (SELF_LOWERER,
     "                    EmitScopeExitsDownTo(lf.ContinueScopeDepth, tokIdx, ref fctx, ref mir);\n                    fctx.Terminate(",
     "                    fctx.Terminate("))
bug("U14-self-hex-escape", "self-frontend", "self reads at most two hex digits of a \\x escape",
    (SELF_LEXER,
     "                int val = 0;\n                int count = 0;\n                while (count < 4 && i < src.Length)",
     "                int val = 0;\n                int count = 0;\n                while (count < 2 && i < src.Length)"),
    narrow="shows only for a hex escape of three or four digits")
bug("U15-self-xor-precedence", "self-frontend", "self gives ^ the precedence of &",
    (SELF_PARSER, "case TokKind.Caret: return 5;", "case TokKind.Caret: return 6;"))

# --- the native runtime ---

bug("U16-runtime-crlf", "runtime", "Lines() takes the two bytes of CR LF as two line ends",
    (RUNTIME, "%next_crlf = select i1 %is_crlf, i32 %i0_p2, i32 %i0_p1", "%next_crlf = select i1 %is_crlf, i32 %i0_p1, i32 %i0_p1"))
bug("U17-runtime-remainder-sign", "runtime", "a floating-point remainder takes the sign of the divisor",
    (RUNTIME, "%sign = and i64 %xb, -9223372036854775808", "%sign = and i64 %yb, -9223372036854775808"),
    narrow="shows only for a floating-point % whose operands differ in sign")
bug("U18-runtime-resize-fill", "runtime", "Vec.Resize fills one element past the new length",
    (RUNTIME, "%more = icmp slt i32 %i, %n\n", "%more = icmp sle i32 %i, %n\n"),
    narrow="shows only when Resize grows a Vec to exactly its capacity, as a one-element overflow")
