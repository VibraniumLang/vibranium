using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Vibranium.Frontend.Roslyn;

// Type-parameter substitution shared by MIR lowering and the monomorphization worklist.
internal static class GenericSubstitution
{
    internal static ImmutableDictionary<ITypeParameterSymbol, ITypeSymbol>.Builder CreateMapBuilder() =>
        ImmutableDictionary.CreateBuilder<ITypeParameterSymbol, ITypeSymbol>(TypeParameterIdentityComparer.Instance);

    internal static ITypeSymbol? SubstituteType(ITypeSymbol? type, ImmutableDictionary<ITypeParameterSymbol, ITypeSymbol> map)
    {
        if (type is null || map.IsEmpty)
        {
            return type;
        }

        if (type is ITypeParameterSymbol tp && map.TryGetValue(tp.OriginalDefinition, out var mapped))
        {
            return mapped;
        }

        if (type is INamedTypeSymbol named && named.IsGenericType)
        {
            var args = named.TypeArguments;
            var newArgs = new ITypeSymbol[args.Length];
            bool changed = false;
            for (int i = 0; i < args.Length; i++)
            {
                newArgs[i] = SubstituteType(args[i], map)!;
                if (!SymbolEqualityComparer.Default.Equals(newArgs[i], args[i]))
                {
                    changed = true;
                }
            }
            if (changed)
            {
                return named.OriginalDefinition.Construct(newArgs);
            }
        }

        return type;
    }

    internal static IMethodSymbol SubstituteMethod(IMethodSymbol method, ImmutableDictionary<ITypeParameterSymbol, ITypeSymbol> map)
    {
        if (map.IsEmpty)
        {
            return method;
        }

        IMethodSymbol result = method;
        bool ownerSubstituted = false;
        if (method.ContainingType is { IsGenericType: true } owner)
        {
            var substOwner = (INamedTypeSymbol)SubstituteType(owner, map)!;
            if (!SymbolEqualityComparer.Default.Equals(substOwner, owner))
            {
                foreach (var m in substOwner.GetMembers(method.Name).OfType<IMethodSymbol>())
                {
                    if (SymbolEqualityComparer.Default.Equals(m.OriginalDefinition, method.OriginalDefinition))
                    {
                        result = m;
                        ownerSubstituted = true;
                        break;
                    }
                }
            }
        }

        if (method.IsGenericMethod)
        {
            // The call's own type arguments are read from `method`: after an owner swap `result` is the unconstructed
            // member of the closed owner (P<int>.F<U>), whose TypeArguments are its own type parameters, not the call's.
            var tArgs = method.TypeArguments;
            var newArgs = new ITypeSymbol[tArgs.Length];
            bool changed = ownerSubstituted;
            for (int i = 0; i < tArgs.Length; i++)
            {
                newArgs[i] = SubstituteType(tArgs[i], map)!;
                if (!SymbolEqualityComparer.Default.Equals(newArgs[i], tArgs[i]))
                {
                    changed = true;
                }
            }
            if (changed)
            {
                result = (ownerSubstituted ? result : result.ConstructedFrom).Construct(newArgs);
            }
        }

        return result;
    }

    // True when the type mentions a type parameter anywhere: itself, an element or pointee, a containing type, or a type argument.
    internal static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
        IPointerTypeSymbol pointer => ContainsTypeParameter(pointer.PointedAtType),
        INamedTypeSymbol named => (named.ContainingType is { } outer && ContainsTypeParameter(outer)) || named.TypeArguments.Any(argument => ContainsTypeParameter(argument)),
        _ => false,
    };

    // A closed substitution maps at least one type parameter and every value is a fully closed type. An empty map (a
    // non-generic scope) and an identity map (T -> T, used for the open analysis) are not closed.
    internal static bool IsClosedSubstitution(ImmutableDictionary<ITypeParameterSymbol, ITypeSymbol> map)
    {
        if (map.IsEmpty)
        {
            return false;
        }

        foreach (var value in map.Values)
        {
            if (ContainsTypeParameter(value))
            {
                return false;
            }
        }

        return true;
    }
}

// Every CFG is built from a fresh SemanticModel (VibraniumFrontend.TryCreateControlFlowGraph), so the type parameters
// of a LOCAL FUNCTION are distinct symbols in the caller's CFG and in the local function's own CFG. They are compared
// by declaration site. Every other type parameter keeps SymbolEqualityComparer.Default.
internal sealed class TypeParameterIdentityComparer : IEqualityComparer<ITypeParameterSymbol>
{
    internal static readonly TypeParameterIdentityComparer Instance = new();

    public bool Equals(ITypeParameterSymbol? x, ITypeParameterSymbol? y)
    {
        if (SymbolEqualityComparer.Default.Equals(x, y))
        {
            return true;
        }

        if (x is null || y is null)
        {
            return false;
        }

        var xs = GetLocalFunctionSite(x);
        var ys = GetLocalFunctionSite(y);
        return xs is not null && ys is not null && xs.SourceTree == ys.SourceTree && xs.SourceSpan == ys.SourceSpan;
    }

    public int GetHashCode(ITypeParameterSymbol obj) =>
        GetLocalFunctionSite(obj) is { } site ? site.SourceSpan.Start : SymbolEqualityComparer.Default.GetHashCode(obj);

    // The declaration site of a local function's own type parameter, or null for any other type parameter.
    private static Location? GetLocalFunctionSite(ITypeParameterSymbol tp)
    {
        var definition = tp.OriginalDefinition;
        if (definition.TypeParameterKind != TypeParameterKind.Method ||
            definition.DeclaringMethod is not { MethodKind: MethodKind.LocalFunction })
        {
            return null;
        }

        foreach (var location in definition.Locations)
        {
            if (location.IsInSource)
            {
                return location;
            }
        }

        return null;
    }
}
