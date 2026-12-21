using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Utf8StringCs.Analyzer;

internal static class Utf8LiteralSyntax
{
    public const string Namespace = "Utf8StringCs";
    public const string InterceptorsClassName = "__Utf8LiteralInterceptors";
    public const string ToUtf8StringMethodName = "ToUtf8String";
    public const string Utf8StringMetadataName = "Utf8StringCs.Utf8String";
    public const string Utf8StringExtensionsMetadataName = "Utf8StringCs.Utf8StringExtensions";
    public const string FromPackedLiteralMethodName = "FromPackedLiteral";

    public static bool IsToUtf8StringFromBytes(IMethodSymbol method, INamedTypeSymbol? utf8StringExtensions)
    {
        return IsToUtf8String(method, utf8StringExtensions, SpecialType.System_Byte);
    }

    public static bool IsToUtf8StringFromChars(IMethodSymbol method, INamedTypeSymbol? utf8StringExtensions)
    {
        return IsToUtf8String(method, utf8StringExtensions, SpecialType.System_Char);
    }

    private static bool IsToUtf8String(IMethodSymbol method, INamedTypeSymbol? utf8StringExtensions, SpecialType elementType)
    {
        var original = method.ReducedFrom ?? method;
        return utf8StringExtensions is not null
            && original.Name == ToUtf8StringMethodName
            && SymbolEqualityComparer.Default.Equals(original.ContainingType, utf8StringExtensions)
            && original.Parameters.Length == 1
            && original.Parameters[0].Type is INamedTypeSymbol
            {
                Name: "ReadOnlySpan",
                ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true },
                TypeArguments.Length: 1,
            } parameterType
            && parameterType.TypeArguments[0].SpecialType == elementType;
    }

    public static bool IsStringLiteralOperation(IOperation operation)
    {
        return operation switch
        {
            ILiteralOperation { ConstantValue: { HasValue: true, Value: string } } literal =>
                literal.Syntax.IsKind(SyntaxKind.StringLiteralExpression),
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, OperatorMethod: null, Type.SpecialType: SpecialType.System_String } binary =>
                IsStringLiteralOperation(binary.LeftOperand) && IsStringLiteralOperation(binary.RightOperand),
            _ => false,
        };
    }

    public static IArgumentOperation? GetArgument(IInvocationOperation invocation, int ordinal)
    {
        foreach (var argument in invocation.Arguments)
        {
            if (argument.Parameter?.Ordinal == ordinal)
            {
                return argument;
            }
        }
        return null;
    }

    public static bool IsUtf8LiteralOperation(IOperation operation)
    {
        return operation switch
        {
            IUtf8StringOperation => true,
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, OperatorMethod: null } binary =>
                IsUtf8LiteralOperation(binary.LeftOperand) && IsUtf8LiteralOperation(binary.RightOperand),
            _ => false,
        };
    }

    public static bool IsInterceptor(IMethodSymbol method)
    {
        var original = method.ReducedFrom ?? method;
        return IsGeneratedClass(original.ContainingType, InterceptorsClassName);
    }

    public static bool IsInInterceptorsClass(ISymbol? symbol)
    {
        var type = symbol as INamedTypeSymbol ?? symbol?.ContainingType;
        while (type?.ContainingType is not null)
        {
            type = type.ContainingType;
        }
        return IsGeneratedClass(type, InterceptorsClassName);
    }

    private static bool IsGeneratedClass(INamedTypeSymbol? type, string name)
    {
        return type is not null
            && type.Name == name
            && type.ContainingType is null
            && type.ContainingNamespace is { ContainingNamespace.IsGlobalNamespace: true } ns
            && ns.Name == Namespace;
    }

    public static bool IsToUtf8StringCallCandidate(SyntaxNode node)
    {
        if (node is not InvocationExpressionSyntax invocation)
        {
            return false;
        }
        return invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText == ToUtf8StringMethodName,
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText == ToUtf8StringMethodName,
            _ => false,
        };
    }

    public static bool TryGetLiteralOfToUtf8StringCall(SyntaxNode node, out string value)
    {
        value = "";
        if (node is not InvocationExpressionSyntax invocation)
        {
            return false;
        }
        var arguments = invocation.ArgumentList.Arguments;
        switch (invocation.Expression)
        {
            case MemberAccessExpressionSyntax memberAccess when memberAccess.Name.Identifier.ValueText == ToUtf8StringMethodName:
                if (arguments.Count == 0)
                {
                    return TryGetValue(memberAccess.Expression, out value);
                }
                if (arguments.Count == 1)
                {
                    return TryGetValue(arguments[0].Expression, out value);
                }
                return false;
            case IdentifierNameSyntax identifier when identifier.Identifier.ValueText == ToUtf8StringMethodName:
                if (arguments.Count == 1)
                {
                    return TryGetValue(arguments[0].Expression, out value);
                }
                return false;
            default:
                return false;
        }
    }

    public static bool TryGetValue(SyntaxNode? node, out string value)
    {
        switch (node)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return TryGetValue(parenthesized.Expression, out value);
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.Utf8StringLiteralExpression):
                value = literal.Token.ValueText;
                return true;
            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
                if (TryGetValue(binary.Left, out var left) && TryGetValue(binary.Right, out var right))
                {
                    value = left + right;
                    return true;
                }
                break;
        }
        value = "";
        return false;
    }

    public static bool IsWellFormedUtf16(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]))
            {
                if (i + 1 >= value.Length || char.IsLowSurrogate(value[i + 1]) == false)
                {
                    return false;
                }
                i++;
            }
            else if (char.IsLowSurrogate(value[i]))
            {
                return false;
            }
        }
        return true;
    }

    public static int CountRunes(string value)
    {
        var count = 0;
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
            }
            count++;
        }
        return count;
    }
}
