using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Vibranium.Compiler.Core;

namespace Vibranium.Frontend.Roslyn;

internal sealed partial class SyntaxAndSymbolGatekeeper
{
    private enum NamedTypePermission
    {
        Anywhere,
        LinearClassBaseOrAlias,
        AttributeAlias,
    }

    private Dictionary<INamedTypeSymbol, NamedTypePermission>? _namedTypePermissions;
    private HashSet<SyntaxTree>? _authenticatedStdBuildTrees;

    // Metadata names bootstrap a set of actual bound symbols; admission is never
    // a comparison against the user's spelling (including using aliases).
    private static readonly string[] UserCoreTypeNames =
    [
        "Vibranium.Err`1",
        "Vibranium.Io",
        "Vibranium.NoneType",
        "Vibranium.Ok`1",
        "Vibranium.OptionExtensions",
        "Vibranium.OptionMut`1",
        "Vibranium.OptionRef`1",
        "Vibranium.Option`1",
        "Vibranium.Prelude",
        "Vibranium.Result`2",
        "Vibranium.Some`1",
        "Vibranium.Stdio",
        "Vibranium.StringUtf8Extensions",
        "Vibranium.Unit",
        "Vibranium.Utf8ArgEnumerator",
        "Vibranium.Utf8Lines",
        "Vibranium.Utf8SpanExtensions",
        "Vibranium.Vec`1",
        "Vibranium.VibraniumRuntime",
    ];

    private static readonly string[] UserStdTypeNames =
    [
        "Vibranium.Std.ArgList",
        "Vibranium.Std.ByteSpanExtensions",
        "Vibranium.Std.Bytes",
        "Vibranium.Std.Command",
        "Vibranium.Std.ConsoleIo",
        "Vibranium.Std.Env",
        "Vibranium.Std.File",
        "Vibranium.Std.Fs",
        "Vibranium.Std.IntMap`1",
        "Vibranium.Std.Interner",
        "Vibranium.Std.IoError",
        "Vibranium.Std.IoErrorKind",
        "Vibranium.Std.IoOp",
        "Vibranium.Std.Ipv4Address",
        "Vibranium.Std.Ipv4EndPoint",
        "Vibranium.Std.PathText",
        "Vibranium.Std.Process",
        "Vibranium.Std.StrMap`1",
        "Vibranium.Std.StringBuf",
        "Vibranium.Std.TcpListener",
        "Vibranium.Std.TcpStream",
        "Vibranium.Std.Utf8",
    ];

    private bool IsTrustedStdDefinition(INamedTypeSymbol definition) =>
        !definition.DeclaringSyntaxReferences.IsEmpty &&
        definition.DeclaringSyntaxReferences.All(reference => IsTrustedStdTree(reference.SyntaxTree));

    private Dictionary<INamedTypeSymbol, NamedTypePermission> BuildNamedTypePermissions()
    {
        var allowed = new Dictionary<INamedTypeSymbol, NamedTypePermission>(SymbolEqualityComparer.Default);
        foreach (var specialType in new[]
        {
            SpecialType.System_Void, SpecialType.System_Boolean, SpecialType.System_Char,
            SpecialType.System_SByte, SpecialType.System_Byte, SpecialType.System_Int16, SpecialType.System_UInt16,
            SpecialType.System_Int32, SpecialType.System_UInt32, SpecialType.System_Int64, SpecialType.System_UInt64,
            SpecialType.System_IntPtr, SpecialType.System_UIntPtr, SpecialType.System_Single, SpecialType.System_Double,
            SpecialType.System_String,
        })
        {
            Add(_compilation.GetSpecialType(specialType));
        }
        Add(_compilation.GetSpecialType(SpecialType.System_IDisposable), NamedTypePermission.LinearClassBaseOrAlias);

        // Bind the approved metadata types in their framework assemblies, not
        // via a compilation-wide name lookup which can resolve a source shadow.
        var framework = _compilation.GetSpecialType(SpecialType.System_Object).ContainingAssembly;
        Add(framework?.GetTypeByMetadataName("System.Span`1"));
        Add(framework?.GetTypeByMetadataName("System.ReadOnlySpan`1"));
        Add(framework?.GetTypeByMetadataName("System.MemoryExtensions"));
        Add(framework?.GetTypeByMetadataName("System.Diagnostics.CodeAnalysis.UnscopedRefAttribute"), NamedTypePermission.AttributeAlias);

        foreach (var assembly in _compilation.SourceModule.ReferencedAssemblySymbols)
        {
            switch (assembly.Identity.Name)
            {
                case "System.Console":
                    Add(assembly.GetTypeByMetadataName("System.Console"));
                    break;
                case "System.Memory":
                    Add(assembly.GetTypeByMetadataName("System.MemoryExtensions"));
                    break;
                case "Vibranium.Core":
                    foreach (string name in UserCoreTypeNames) Add(assembly.GetTypeByMetadataName(name));
                    Add(assembly.GetTypeByMetadataName("Vibranium.MutAttribute"), NamedTypePermission.AttributeAlias);
                    Add(assembly.GetTypeByMetadataName("Vibranium.LifetimeOfAttribute"), NamedTypePermission.AttributeAlias);
                    // NativeAttribute is deliberately absent: it is not user-visible, so an alias
                    // targeting it is rejected at the directive like any off-list type.
                    break;
                case "Vibranium.Std":
                    foreach (string name in UserStdTypeNames) Add(assembly.GetTypeByMetadataName(name));
                    break;
            }
        }
        // Stage0 compiles authenticated Std sources together with application
        // sources. Find the very same allowed definitions in that spelling-free lane.
        foreach (string name in UserStdTypeNames)
        {
            if (_compilation.Assembly.GetTypeByMetadataName(name) is { } sourceType && IsTrustedStdDefinition(sourceType))
                Add(sourceType);
        }
        return allowed;

        void Add(INamedTypeSymbol? type, NamedTypePermission permission = NamedTypePermission.Anywhere)
        {
            if (type is not null && type.TypeKind != TypeKind.Error)
                allowed[type.OriginalDefinition] = permission;
        }
    }

    private void CheckNamedTypeUse(SyntaxNode node, SemanticModel model)
    {
        if (node is not (NameSyntax or PredefinedTypeSyntax or MemberAccessExpressionSyntax)) return;

        // Check the bound qualified reference once, not its final name again.
        // Its qualifier and each generic type argument are visited separately.
        if (node.Parent is QualifiedNameSyntax qualified && qualified.Right == node ||
            node.Parent is AliasQualifiedNameSyntax aliasQualified && (aliasQualified.Name == node || aliasQualified.Alias == node) ||
            node.Parent is MemberAccessExpressionSyntax member && member.Name == node ||
            node.Parent is AttributeSyntax attribute && attribute.Name == node)
        {
            return;
        }

        // A contextual 'var' and the compiler's Index/Range intermediates in
        // indexing are not source type references. A real name 'var' is.
        ISymbol? symbol = node switch
        {
            IdentifierNameSyntax identifier when identifier.IsVar => BindVarName(identifier, model),
            PredefinedTypeSyntax predefined => model.GetTypeInfo(predefined).Type,
            _ => model.GetSymbolInfo(node).Symbol,
        };
        if (symbol is IAliasSymbol alias) symbol = alias.Target;

        switch (symbol)
        {
            case INamedTypeSymbol type:
                CheckNamedType(type, node);
                break;
            // A named constant/static member may be used without spelling its
            // owner (e.g. via 'using static'). A reference to a metadata value
            // can also expose an external carrier without naming it explicitly.
            case IFieldSymbol field when field.DeclaringSyntaxReferences.IsEmpty:
                if (field.IsStatic) CheckNamedType(field.ContainingType, node);
                CheckMetadataValueType(field.Type, node);
                break;
            case IPropertySymbol property when property.DeclaringSyntaxReferences.IsEmpty:
                if (property.IsStatic) CheckNamedType(property.ContainingType, node);
                CheckMetadataValueType(property.Type, node);
                break;
        }
    }

    private static ISymbol? BindVarName(IdentifierNameSyntax identifier, SemanticModel model)
    {
        if (model.GetAliasInfo(identifier) is { } alias) return alias.Target;
        var symbol = model.GetSymbolInfo(identifier).Symbol;
        if (symbol is not INamedTypeSymbol type) return symbol;

        // For contextual var Roslyn can report the inferred type. Only a type
        // actually visible by the written name denotes a type use here.
        var name = identifier.Identifier.ValueText;
        if (type.Name != name) return null;
        foreach (var visible in model.LookupNamespacesAndTypes(identifier.SpanStart, name: name))
        {
            if (SymbolEqualityComparer.Default.Equals(visible, type)) return type;
        }
        return null;
    }

    private void CheckMetadataValueType(ITypeSymbol type, SyntaxNode node)
    {
        switch (type)
        {
            case INamedTypeSymbol named:
                CheckNamedType(named, node);
                foreach (var argument in named.TypeArguments) CheckMetadataValueType(argument, node);
                break;
            case IArrayTypeSymbol array:
                CheckMetadataValueType(array.ElementType, node);
                break;
        }
    }

    private void CheckNamedType(INamedTypeSymbol type, SyntaxNode node)
    {
        var definition = type.OriginalDefinition;
        if (definition.TypeKind == TypeKind.Error) return;
        // The SDK bootstrap is compiled into the caller's assembly, but it is
        // authenticated runtime source, not a user-declared type.
        // In the SDK Std self-build, only the adapter and catalog are registered
        // as trusted trees. The audited T1 source also uses Sys internally.
        bool trustedUse = IsTrustedStdTree(node.SyntaxTree) ||
            (_isBuildingVibraniumStdItself &&
             (_authenticatedStdBuildTrees ??= new HashSet<SyntaxTree>(_compilation.SyntaxTrees.Where(TrustedRuntimeSources.IsStd)))
             .Contains(node.SyntaxTree));
        if (SymbolEqualityComparer.Default.Equals(definition.ContainingAssembly, _compilation.Assembly) &&
            !VibraniumSymbolHelpers.IsEmbeddedOrCompilerSynthesizedType(definition) &&
            (trustedUse || !IsTrustedStdDefinition(definition)))
            return;
        // This is an app surface restriction, not a change to library implementation.
        if (trustedUse && definition.ContainingAssembly?.Identity.Name is "Vibranium.Core" or "Vibranium.Std")
            return;

        var permissions = _namedTypePermissions ??= BuildNamedTypePermissions();
        if (permissions.TryGetValue(definition, out var permission) && permission switch
        {
            NamedTypePermission.Anywhere => true,
            // A direct using alias declares a name, not a use of IDisposable.
            // Each later reference binds to the target and is still checked here.
            // Keep the declaration gate's canonical VIB000 for structs.
            NamedTypePermission.LinearClassBaseOrAlias => node.Parent is
                UsingDirectiveSyntax { Alias: not null } or
                SimpleBaseTypeSyntax { Parent: BaseListSyntax { Parent: ClassDeclarationSyntax or StructDeclarationSyntax } },
            NamedTypePermission.AttributeAlias => node.Parent is UsingDirectiveSyntax { Alias: not null },
            _ => false,
        })
        {
            return;
        }

        Emit(VibraniumDiagnosticIds.Unsupported,
            $"Type '{definition.ToDisplayString()}' is not supported in this position in Vibranium.",
            VibraniumSymbolHelpers.ToVibraniumSpan(node));
    }
}
