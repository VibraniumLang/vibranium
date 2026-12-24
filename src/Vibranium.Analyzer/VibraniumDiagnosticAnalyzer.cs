using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using Vibranium.Compiler.Core;
using Vibranium.Frontend.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Vibranium.Analyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class VibraniumDiagnosticAnalyzer : DiagnosticAnalyzer
{
    // The test tools in eng/ match this to tell a crashed checker from a rejection.
    public const string InternalErrorPrefix = "Internal compiler error in the Vibranium analyzer:";

    public static readonly DiagnosticDescriptor UnsupportedRule = CreateRule(
        VibraniumDiagnosticIds.Unsupported,
        "Unsupported C# construct in Vibranium",
        "Vibranium.Language");

    public static readonly DiagnosticDescriptor UseAfterMoveRule = CreateRule(
        VibraniumDiagnosticIds.UseAfterMove,
        "Use of moved or uninitialized value",
        "Vibranium.Ownership");

    public static readonly DiagnosticDescriptor OverlappingCallBorrowsRule = CreateRule(
        VibraniumDiagnosticIds.OverlappingCallBorrows,
        "Overlapping borrows in a single call",
        "Vibranium.Borrowing");

    public static readonly DiagnosticDescriptor ConflictWithActiveBorrowRule = CreateRule(
        VibraniumDiagnosticIds.ConflictWithActiveBorrow,
        "Mutation, move, or scope exit conflicts with active borrow",
        "Vibranium.Borrowing");

    public static readonly DiagnosticDescriptor MutateThroughSharedBorrowRule = CreateRule(
        VibraniumDiagnosticIds.MutateThroughSharedBorrow,
        "Mutation through shared borrow",
        "Vibranium.Borrowing");

    public static readonly DiagnosticDescriptor IllegalFieldOrElementMoveRule = CreateRule(
        VibraniumDiagnosticIds.IllegalFieldOrElementMove,
        "Illegal move out of field, indexed element, or borrowed place",
        "Vibranium.Ownership");

    public static readonly DiagnosticDescriptor LinearResourceViolationRule = CreateRule(
        VibraniumDiagnosticIds.LinearResourceViolation,
        "Linear IDisposable resource violation",
        "Vibranium.Resources");

    public static readonly DiagnosticDescriptor EscapingBorrowRule = CreateRule(
        VibraniumDiagnosticIds.EscapingBorrow,
        "Returned reference or view escapes local or by-value owner",
        "Vibranium.Borrowing");

    public static readonly DiagnosticDescriptor NullOrZeroUnsafeRule = CreateRule(
        VibraniumDiagnosticIds.NullOrZeroUnsafe,
        "Forbidden null, nullable, or non-zero-safe initialization",
        "Vibranium.Safety");

    private static readonly Dictionary<string, DiagnosticDescriptor> RulesById = new(StringComparer.Ordinal)
    {
        [VibraniumDiagnosticIds.Unsupported] = UnsupportedRule,
        [VibraniumDiagnosticIds.UseAfterMove] = UseAfterMoveRule,
        [VibraniumDiagnosticIds.OverlappingCallBorrows] = OverlappingCallBorrowsRule,
        [VibraniumDiagnosticIds.ConflictWithActiveBorrow] = ConflictWithActiveBorrowRule,
        [VibraniumDiagnosticIds.MutateThroughSharedBorrow] = MutateThroughSharedBorrowRule,
        [VibraniumDiagnosticIds.IllegalFieldOrElementMove] = IllegalFieldOrElementMoveRule,
        [VibraniumDiagnosticIds.LinearResourceViolation] = LinearResourceViolationRule,
        [VibraniumDiagnosticIds.EscapingBorrow] = EscapingBorrowRule,
        [VibraniumDiagnosticIds.NullOrZeroUnsafe] = NullOrZeroUnsafeRule,
    };

    private static DiagnosticDescriptor CreateRule(string id, string title, string category) =>
        new(
            id: id,
            title: title,
            messageFormat: "{0}",
            category: category,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            // VIB diagnostics are mandatory compiler boundaries surfaced through
            // an analyzer. NotConfigurable blocks pragma/editorconfig/NoWarn;
            // Compiler also blocks SuppressMessageAttribute source suppression.
            customTags: new[] { WellKnownDiagnosticTags.NotConfigurable, WellKnownDiagnosticTags.Compiler });

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(
            UnsupportedRule,
            UseAfterMoveRule,
            OverlappingCallBorrowsRule,
            ConflictWithActiveBorrowRule,
            MutateThroughSharedBorrowRule,
            IllegalFieldOrElementMoveRule,
            LinearResourceViolationRule,
            EscapingBorrowRule,
            NullOrZeroUnsafeRule);

    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationAction(AnalyzeCompilation);
    }

    private static void AnalyzeCompilation(CompilationAnalysisContext context)
    {
        if (context.Compilation is not CSharpCompilation csharpCompilation)
        {
            return;
        }

        context.CancellationToken.ThrowIfCancellationRequested();

        foreach (var diagnostic in Analyze(csharpCompilation, Check, context.CancellationToken))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            context.ReportDiagnostic(diagnostic);
        }
    }

    // A crashed checker must not leave a program accepted: the host only warns (AD0001) about an analyzer that
    // throws. The whole list is built before anything is reported, so a failure replaces any partial result.
    internal static ImmutableArray<Diagnostic> Analyze(
        CSharpCompilation compilation,
        Func<CSharpCompilation, VibraniumCheckResult> check,
        CancellationToken cancellationToken)
    {
        try
        {
            var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
            foreach (var diag in check(compilation).Diagnostics)
            {
                if (!RulesById.TryGetValue(diag.Id, out var descriptor))
                {
                    descriptor = UnsupportedRule;
                }

                var location = ResolveLocation(compilation, diag.Span);
                diagnostics.Add(Diagnostic.Create(descriptor, location, diag.Message));
            }

            return diagnostics.ToImmutable();
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return ImmutableArray.Create(Diagnostic.Create(
                UnsupportedRule,
                Location.None,
                $"{InternalErrorPrefix} {ex.GetType().Name}; please report it."));
        }
    }

    private static VibraniumCheckResult Check(CSharpCompilation compilation)
    {
        if (VibraniumFrontend.HasRegisteredTrustedTrees(compilation))
        {
            return VibraniumFrontend.CompileAndCheck(compilation);
        }

        var trustedManagedAdapterTrees = new HashSet<SyntaxTree>();
        var trustedSysCatalogTrees = new HashSet<SyntaxTree>();
        if (string.Equals(compilation.AssemblyName, "Vibranium.Std", StringComparison.Ordinal))
        {
            foreach (var tree in compilation.SyntaxTrees)
            {
                if (VibraniumFrontend.IsOfficialStdSysManagedTreeStructure(tree))
                {
                    trustedManagedAdapterTrees.Add(tree);
                }
                else if (VibraniumFrontend.IsOfficialStdSysCatalogTreeStructure(tree))
                {
                    trustedSysCatalogTrees.Add(tree);
                }
            }
        }

        return VibraniumFrontend.CompileAndCheck(
            compilation,
            trustedManagedAdapterTrees,
            trustedSysCatalogTrees,
            officialStdTrees: null);
    }

    private static Location ResolveLocation(CSharpCompilation compilation, VibraniumSpan span)
    {
        SyntaxTree? matchedTree = null;
        foreach (var tree in compilation.SyntaxTrees)
        {
            if (string.Equals(tree.FilePath ?? string.Empty, span.FilePath ?? string.Empty, StringComparison.Ordinal))
            {
                if (span.Start >= 0 && span.Start + span.Length <= tree.Length)
                {
                    matchedTree = tree;
                    break;
                }
                matchedTree ??= tree;
            }
        }

        if (matchedTree is null)
        {
            return Location.None;
        }

        int treeLen = matchedTree.Length;
        int start = Math.Max(0, Math.Min(span.Start, treeLen));
        int length = Math.Max(0, Math.Min(span.Length, treeLen - start));
        return Location.Create(matchedTree, new TextSpan(start, length));
    }
}
