using System.Diagnostics.CodeAnalysis;

namespace Vibranium.Self;

public enum MirBinOp
{
    Add = 0,
    Sub = 1,
    Mul = 2,
    Div = 3,
    Rem = 4,
    BitAnd = 5,
    BitOr = 6,
    BitXor = 7,
    Shl = 8,
    Shr = 9,
    UShr = 10,
    Eq = 11,
    Ne = 12,
    Lt = 13,
    Le = 14,
    Gt = 15,
    Ge = 16,
}

public enum MirUnOp
{
    Neg = 0,
    Not = 1,
    BitNot = 2,
}

public enum MirIntrinsic
{
    IoWriteInt64 = 0,
    IoWriteUInt64 = 1,
    IoWriteBool = 2,
    IoWriteStr = 3,
    IoWriteLineInt64 = 4,
    IoWriteLineUInt64 = 5,
    IoWriteLineBool = 6,
    IoWriteLineStr = 7,
    IoWriteLineEmpty = 8,
    StdioWriteOut = 9,
    StdioWriteErr = 10,
    Panic = 11,
    OptionAsRef = 12,
    OptionAsMut = 13,
    OptionTake = 14,
    OptionReplace = 15,
    OptionUnwrap = 16,
    OptionUnwrapOr = 17,
    OptionUnwrapMut = 18,
    OptionIsSome = 19,
    OptionMutSet = 20,
    OptionMutTake = 21,
    OptionMutReplace = 22,
    OptionMutAsRef = 23,
    ResultUnwrap = 24,
    ResultUnwrapOr = 25,
    ResultIsOk = 26,
    VecNewWithCapacity = 27,
    VecFromLiteral = 28,
    VecCount = 29,
    VecCapacity = 30,
    VecPush = 31,
    VecPop = 32,
    VecClear = 33,
    VecTruncate = 34,
    VecReserve = 35,
    VecExtend = 36,
    VecResize = 37,
    VecIndexRef = 38,
    VecSliceMut = 39,
    VecReadOnlySlice = 40,
    VecAsSpan = 41,
    VecAsReadOnlySpan = 42,
    SpanLength = 43,
    SpanIndexRef = 44,
    SpanSlice = 45,
    SpanToReadOnly = 46,
    StringAsUtf8 = 47,
    Utf8ViewFromSpan = 48,
    Utf8ViewBytes = 49,
    Utf8Scan = 50,
    OptionExpect = 51,
    ResultExpect = 52,
}

public static class MirBorrowProjections
{
    // These intrinsics create references/views; none invokes user code or mutates
    // the referenced storage. Their preparation belongs to the consuming operand.
    public static bool FromPlace(MirIntrinsic intrinsic) =>
        intrinsic == MirIntrinsic.OptionAsRef || intrinsic == MirIntrinsic.OptionAsMut ||
        intrinsic == MirIntrinsic.OptionUnwrapMut || intrinsic == MirIntrinsic.OptionMutAsRef ||
        intrinsic == MirIntrinsic.VecIndexRef || intrinsic == MirIntrinsic.VecSliceMut ||
        intrinsic == MirIntrinsic.VecReadOnlySlice || intrinsic == MirIntrinsic.VecAsSpan ||
        intrinsic == MirIntrinsic.VecAsReadOnlySpan ||
        intrinsic == MirIntrinsic.Utf8ViewFromSpan || intrinsic == MirIntrinsic.Utf8ViewBytes;

    public static bool FromValue(MirIntrinsic intrinsic) =>
        intrinsic == MirIntrinsic.SpanIndexRef || intrinsic == MirIntrinsic.SpanSlice ||
        intrinsic == MirIntrinsic.SpanToReadOnly;
}

// The place a reference carrier's first BindRef binds (reservation and guard carriers have exactly one), or -1.
public static class MirBindRefs
{
    public static int BoundPlace(int carrier, in MirFunc fn, in MirModuleArena mir, out int flags)
    {
        for (int b = 0; b < fn.BlockCount; b++)
        {
            MirBlock blk = mir.Blocks[fn.BlockStart + b];
            for (int k = 0; k < blk.InstCount; k++)
            {
                MirInst inst = mir.Insts[blk.InstStart + k];
                if (inst.Op == MirOp.BindRef && inst.A == carrier)
                {
                    flags = inst.Flags;
                    return inst.B;
                }
            }
        }
        flags = 0;
        return -1;
    }

    // N131: an `out` argument reserved before later arguments (`*t`, t an IsOutReservation temp) whose reserved
    // place is a whole local; the init pass and the emitter write that local exactly like a lone `out` argument.
    public static int OutReservedWholePlace(int placeId, in MirFunc fn, in MirModuleArena mir)
    {
        MirPlace place = mir.Places[placeId];
        if (place.ProjCount != 1 || mir.Projs[place.ProjStart].Kind != MirProjKinds.Deref ||
            (mir.Locals[fn.LocalStart + place.LocalId].Flags & MirLocalFlags.IsOutReservation) == 0) return -1;
        int reserved = BoundPlace(place.LocalId, in fn, in mir, out _);
        return reserved >= 0 && mir.Places[reserved].ProjCount == 0 ? reserved : -1;
    }
}

public static class MirLocalFlags
{
    public const int IsParam = 1 << 0;
    public const int IsScoped = 1 << 1;
    public const int IsUsingVar = 1 << 2;
    public const int IsRefLocal = 1 << 3;
    public const int IsRefMut = 1 << 4;
    public const int IsPatternBind = 1 << 5;
    public const int IsTemp = 1 << 6;
    public const int IsUnscopedRefRecv = 1 << 7;
    public const int IsCtorFieldSlot = 1 << 8;
    public const int IsBorrowedBind = 1 << 9;
    public const int IsSharedBind = 1 << 10;
    public const int IsForeachRef = 1 << 11;
    // The hidden enumeration view retains its loan until lexical ScopeExit.
    public const int IsForeachLoan = 1 << 12;
    // A source operand loan retained until its invocation or assignment activates.
    public const int IsCallOperandLoan = 1 << 13;
    // A synthetic ref carrier constrained by a source evaluation window,
    // not a pointer slot used by the generated program.
    public const int IsAnalysisBorrow = 1 << 14;
    public const int IsSwitchGuardBorrow = 1 << 15;
    public const int IsRepointLoanSnapshot = 1 << 16;
    // Borrow window on a moved !Copy intrinsic receiver: writes conflict (VIB003), while uses of the moved place report only VIB001.
    public const int IsMovedReceiverWindow = 1 << 17;
    public const int IsOutReservation = 1 << 18;
}

public readonly struct MirLocal
{
    public readonly int NameId;
    public readonly int TypeId;
    public readonly PassMode Mode;
    public readonly int Flags;
    public readonly int TokIdx;
    // Function-local staged instruction identity of the terminal invocation/store.
    public readonly int CallActivationId;
    // N105: the place a two-phase reservation temp reserved (Roslyn Reservation, BorrowAndMoveAnalyzer.cs:3528).
    // 0: none; p + 1 (> 0): reserved place p; -(p + 1) (< 0): an element of place p (the Index ends the field path).
    public readonly int Reservation;

    public int ReservedPlace => Reservation > 0 ? Reservation - 1 : (Reservation < 0 ? -Reservation - 1 : -1);
    public bool ReservesElement => Reservation < 0;

    public MirLocal(int nameId, int typeId, PassMode mode, int flags, int tokIdx)
    {
        NameId = nameId;
        TypeId = typeId;
        Mode = mode;
        Flags = flags;
        TokIdx = tokIdx;
        CallActivationId = -1;
        Reservation = 0;
    }

    public MirLocal(int nameId, int typeId, PassMode mode, int flags, int tokIdx, int callActivationId)
    {
        NameId = nameId;
        TypeId = typeId;
        Mode = mode;
        Flags = flags;
        TokIdx = tokIdx;
        CallActivationId = callActivationId;
        Reservation = 0;
    }

    public MirLocal(int nameId, int typeId, PassMode mode, int flags, int tokIdx, int callActivationId, int reservation)
    {
        NameId = nameId;
        TypeId = typeId;
        Mode = mode;
        Flags = flags;
        TokIdx = tokIdx;
        CallActivationId = callActivationId;
        Reservation = reservation;
    }

    public MirLocal WithReservation(int placeId, bool element) =>
        new MirLocal(NameId, TypeId, Mode, Flags, TokIdx, CallActivationId, element ? -(placeId + 1) : placeId + 1);
}

public static class MirProjKinds
{
    public const int Deref = 1;
    public const int Field = 2;
    public const int Index = 3;
}

public readonly struct MirProj
{
    public readonly int Kind;
    public readonly int FieldIdx;
    public readonly int ResultTypeId;
    public readonly int IndexOpId;
    public readonly int Flags; // 1 = ThroughClassHeap, 2 = IsReadOnlyField

    public MirProj(int kind, int fieldIdx, int resultTypeId, int indexOpId, int flags)
    {
        Kind = kind;
        FieldIdx = fieldIdx;
        ResultTypeId = resultTypeId;
        IndexOpId = indexOpId;
        Flags = flags;
    }
}

public readonly struct MirPlace
{
    public readonly int LocalId;
    public readonly int ProjStart;
    public readonly int ProjCount;
    public readonly int TypeId;

    public MirPlace(int localId, int projStart, int projCount, int typeId)
    {
        LocalId = localId;
        ProjStart = projStart;
        ProjCount = projCount;
        TypeId = typeId;
    }
}

public static class MirOpKinds
{
    public const int CopyOrMove = 1;
    public const int BoolConst = 2;
    public const int IntConst = 3;
    public const int FloatConst = 4;
    public const int StrConst = 5;
    public const int Utf8Const = 6;
    public const int ZeroDefault = 7;
}

public readonly struct MirOperand
{
    public readonly int Kind;
    public readonly int PlaceOrLitIdx;
    public readonly long IntVal;
    public readonly int TypeId;
    public readonly int TokIdx;
    public readonly int SourceStartTokIdx;

    public MirOperand(int kind, int placeOrLitIdx, long intVal, int typeId, int tokIdx)
    {
        Kind = kind;
        PlaceOrLitIdx = placeOrLitIdx;
        IntVal = intVal;
        TypeId = typeId;
        TokIdx = tokIdx;
        SourceStartTokIdx = tokIdx;
    }

    public MirOperand(int kind, int placeOrLitIdx, long intVal, int typeId, int tokIdx, int sourceStartTokIdx)
    {
        Kind = kind;
        PlaceOrLitIdx = placeOrLitIdx;
        IntVal = intVal;
        TypeId = typeId;
        TokIdx = tokIdx;
        SourceStartTokIdx = sourceStartTokIdx >= 0 ? sourceStartTokIdx : tokIdx;
    }
}

public readonly struct MirCallArg
{
    public readonly PassMode Mode;
    public readonly int OperandOrPlaceId;
    public readonly int TokIdx;
    // N90: an analysis-only window over the wrapper whose payload this argument reads in place, held until the call; -1 none.
    public readonly int Hold;

    public MirCallArg(PassMode mode, int operandOrPlaceId, int tokIdx)
    {
        Mode = mode;
        OperandOrPlaceId = operandOrPlaceId;
        TokIdx = tokIdx;
        Hold = -1;
    }

    public MirCallArg(PassMode mode, int operandOrPlaceId, int tokIdx, int hold)
    {
        Mode = mode;
        OperandOrPlaceId = operandOrPlaceId;
        TokIdx = tokIdx;
        Hold = hold;
    }
}

public enum MirOp
{
    AssignUse = 1,
    AssignBin = 2,
    AssignUn = 3,
    AssignCast = 4,
    AllocClass = 5,
    ConstructStruct = 6,
    MakeSomeWrap = 7,
    MakeOkWrap = 8,
    MakeErrWrap = 9,
    LiftOptionSome = 10,
    LiftOptionNone = 11,
    LiftResultOk = 12,
    LiftResultErr = 13,
    UnwrapWrap = 14,
    StackSpan = 15,
    BindRef = 16,
    Call = 17,
    Intrinsic = 18,
    DisposeResource = 19,
    ScopeExit = 20,
    KeepBorrowAlive = 21, // A = reference carrier local ID (liveness only)
    SnapshotRefLoan = 22, // A = analysis-only carrier local ID, B = source ref local ID
}

public readonly struct MirInst
{
    public const int BindRefMutableCallArgument = 16;

    public readonly MirOp Op;
    public readonly int DestPlaceId;
    public readonly int RefDestLocalId;
    // 1 = RefDestIsMut / BindRefIsMut; 2 = IsTwoPhaseBorrow; 4 = BindRef assignment-target snapshot;
    // 8 = AssignUse non-consuming Span argument reborrow; 16 = BindRefMutableCallArgument (ref/out reservation).
    public readonly int Flags;
    public readonly int TypeId;
    public readonly int A;
    public readonly int B;
    public readonly int C;
    public readonly int D;
    public readonly int TokIdx;

    public MirInst(
        MirOp op,
        int destPlaceId,
        int refDestLocalId,
        int flags,
        int typeId,
        int a,
        int b,
        int c,
        int d,
        int tokIdx)
    {
        Op = op;
        DestPlaceId = destPlaceId;
        RefDestLocalId = refDestLocalId;
        Flags = flags;
        TypeId = typeId;
        A = a;
        B = b;
        C = c;
        D = d;
        TokIdx = tokIdx;
    }
}

public enum MirTermKind
{
    Unset = 0,
    Goto = 1,
    Branch = 2,
    MatchOption = 3,
    MatchResult = 4,
    GuardResultIsErr = 5,
    GuardOptionIsNone = 6,
    Return = 7,
    Unreachable = 8,
}

public readonly struct MirTerm
{
    public readonly MirTermKind Kind;
    public readonly int A;
    public readonly int B;
    public readonly int C;
    public readonly int D;
    public readonly int E;
    public readonly int Flags; // 1 = PlaceScrutinee (0 = RvalueOperand), 2 = IsMutableCursor, 4 = IsViewCursor
    public readonly int TokIdx;

    public MirTerm(MirTermKind kind, int a, int b, int c, int d, int e, int flags, int tokIdx)
    {
        Kind = kind;
        A = a;
        B = b;
        C = c;
        D = d;
        E = e;
        Flags = flags;
        TokIdx = tokIdx;
    }
}

public struct MirBlock
{
    public int InstStart;
    public int InstCount;
    public MirTerm Term;

    public MirBlock(int instStart, int instCount, MirTerm term)
    {
        InstStart = instStart;
        InstCount = instCount;
        Term = term;
    }
}

public readonly struct MirParamSig
{
    public readonly int NameId;
    public readonly int TypeId;
    public readonly PassMode Mode;
    public readonly int Flags; // 1 = IsScoped, 2 = IsUnscopedRefRecv

    public MirParamSig(int nameId, int typeId, PassMode mode, int flags)
    {
        NameId = nameId;
        TypeId = typeId;
        Mode = mode;
        Flags = flags;
    }
}

public struct FuncInstance
{
    public int FuncDeclId;
    public int OwnerTypeId; // -1 if global/top-level/local
    public int MethodTypeArgStart;
    public int MethodTypeArgCount;
    public int ParamSigStart;
    public int ParamSigCount;
    public int ReturnTypeId;
    public int Flags; // DeclFlags: ReturnsByRef, ReturnRefMut, IsInternalHelper, IsTopLevelMain
    public int NativeSymLitIdx; // >= 0 if [Native("__vib_sys_*")]
    public int MirFuncIdx; // >= 0 once lowered

    public FuncInstance(
        int funcDeclId,
        int ownerTypeId,
        int methodTypeArgStart,
        int methodTypeArgCount,
        int paramSigStart,
        int paramSigCount,
        int returnTypeId,
        int flags,
        int nativeSymLitIdx)
    {
        FuncDeclId = funcDeclId;
        OwnerTypeId = ownerTypeId;
        MethodTypeArgStart = methodTypeArgStart;
        MethodTypeArgCount = methodTypeArgCount;
        ParamSigStart = paramSigStart;
        ParamSigCount = paramSigCount;
        ReturnTypeId = returnTypeId;
        Flags = flags;
        NativeSymLitIdx = nativeSymLitIdx;
        MirFuncIdx = -1;
    }
}

public struct MirFunc
{
    public int FuncInstId;
    public int LocalStart;
    public int LocalCount;
    public int BlockStart;
    public int BlockCount;
    public int StackSpanCount;
    public int TokIdx;

    public MirFunc(int funcInstId, int localStart, int localCount, int blockStart, int blockCount, int stackSpanCount, int tokIdx)
    {
        FuncInstId = funcInstId;
        LocalStart = localStart;
        LocalCount = localCount;
        BlockStart = blockStart;
        BlockCount = blockCount;
        StackSpanCount = stackSpanCount;
        TokIdx = tokIdx;
    }
}

public struct MirModuleArena
{
    public Vec<MirParamSig> ParamSigs;
    public Vec<int> MethodTypeArgs;
    public Vec<FuncInstance> FuncInstances;
    private StrMap<int> _instByKey;

    public Vec<MirLocal> Locals;
    public Vec<MirProj> Projs;
    public Vec<MirPlace> Places;
    public Vec<MirOperand> Operands;
    public Vec<MirCallArg> CallArgs;
    public Vec<int> ExtraLists;
    // Only intrinsic one-place lists, so the 20-bit start in MirInst.D counts nothing else.
    public Vec<int> PlaceLists;
    public Vec<MirInst> Insts;
    public Vec<MirBlock> Blocks;
    public Vec<MirFunc> Funcs;

    public int EntryFuncInstId;
    public bool UsesStdNative;

    public MirModuleArena(int capacity)
    {
        ParamSigs = new Vec<MirParamSig>(capacity);
        MethodTypeArgs = new Vec<int>(64);
        FuncInstances = new Vec<FuncInstance>(capacity);
        _instByKey = new StrMap<int>(capacity);

        Locals = new Vec<MirLocal>(capacity * 4);
        Projs = new Vec<MirProj>(capacity * 2);
        Places = new Vec<MirPlace>(capacity * 4);
        Operands = new Vec<MirOperand>(capacity * 8);
        CallArgs = new Vec<MirCallArg>(capacity * 4);
        ExtraLists = new Vec<int>(capacity * 2);
        PlaceLists = new Vec<int>(capacity);
        Insts = new Vec<MirInst>(capacity * 8);
        Blocks = new Vec<MirBlock>(capacity * 2);
        Funcs = new Vec<MirFunc>(capacity);

        EntryFuncInstId = -1;
        UsesStdNative = false;
    }

    public readonly int FindFuncInstance(ReadOnlySpan<byte> key) => _instByKey.Find(key);

    [UnscopedRef]
    public readonly ReadOnlySpan<byte> GetFuncKey(int funcInstId) => _instByKey.KeyAt(funcInstId);

    public int RegisterFuncInstance(ReadOnlySpan<byte> key, FuncInstance inst)
    {
        int existing = _instByKey.Find(key);
        if (existing >= 0)
        {
            return existing;
        }
        int id = FuncInstances.Count;
        FuncInstances.Push(inst);
        _instByKey.Set(key, id);
        return id;
    }

    public int AddPlaceLocal(int localId, int typeId)
    {
        int id = Places.Count;
        Places.Push(new MirPlace(localId, 0, 0, typeId));
        return id;
    }

    public int AddPlace(int localId, ReadOnlySpan<MirProj> projs, int resultTypeId)
    {
        int pStart = Projs.Count;
        Projs.Extend(projs);
        int id = Places.Count;
        Places.Push(new MirPlace(localId, pStart, projs.Length, resultTypeId));
        return id;
    }

    public int AddOperand(MirOperand op)
    {
        int id = Operands.Count;
        Operands.Push(op);
        return id;
    }

    public int PushIdList(ReadOnlySpan<int> ids)
    {
        int s = ExtraLists.Count;
        ExtraLists.Extend(ids);
        return s;
    }

    // An intrinsic's one-place list, packed as count << 20 | start into PlaceLists.
    public int PushPlace(int place)
    {
        int start = PlaceLists.Count;
        if (start > 0xFFFFF) ImplementationLimits.ProgramTooLarge();
        PlaceLists.Push(place);
        return (1 << 20) | start;
    }
}
