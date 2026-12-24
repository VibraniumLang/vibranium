"""The seeded-bug catalog: small edits that each plant one realistic compiler bug.

The list was fixed on 2026-12-25, before any of these bugs was built or run, and is rebuilt from the bugs that
docs/CONFORMANCE.md 6.15 to 6.21 names (the earlier kit is lost), plus D1, L1, A2, X6, X7, XF1, B5, XB3 and XD1 for
parts no earlier bug touched: leaks, linear resources, overlapping arguments, bounds checks and conversions. A bug that
is missed stays in the list and counts as missed. If a compiler change moves an edited line, repair the edit so that it
plants the same bug; seed-bug.py refuses an edit whose text is not found exactly once.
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

BUGS = []


def bug(bug_id, layer, title, *edits):
    BUGS.append({"id": bug_id, "layer": layer, "title": title, "edits": edits})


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
     "                        (IsMutatingThroughSharedBorrow(a.Target, isIndirectOrMethodReceiver: false) ||\n                         NamesBorrowedNonCopyPatternBinding(a.Target)))",
     "                        IsMutatingThroughSharedBorrow(a.Target, isIndirectOrMethodReceiver: false))"))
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
