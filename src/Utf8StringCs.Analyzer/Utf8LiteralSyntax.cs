using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Utf8StringCs.Analyzer;

internal static class Utf8LiteralSyntax
{
    public const string Namespace = "Utf8StringCs";
    public const string LiteralClassName = "__Utf8Literal";
    public const string AsUtf8LiteralMethodName = "AsUtf8Literal";
    public const string Utf8StringMetadataName = "Utf8StringCs.Utf8String";
    public const string FromPackedLiteralMethodName = "FromPackedLiteral";

    public static bool IsAsUtf8LiteralCallCandidate(SyntaxNode node)
    {
        if (node is not InvocationExpressionSyntax invocation)
        {
            return false;
        }
        return invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText == AsUtf8LiteralMethodName,
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText == AsUtf8LiteralMethodName,
            _ => false,
        };
    }

    public static bool TryGetLiteralOfAsUtf8LiteralCall(SyntaxNode node, out string value)
    {
        value = "";
        if (node is not InvocationExpressionSyntax invocation)
        {
            return false;
        }
        var arguments = invocation.ArgumentList.Arguments;
        switch (invocation.Expression)
        {
            case MemberAccessExpressionSyntax memberAccess when memberAccess.Name.Identifier.ValueText == AsUtf8LiteralMethodName:
                if (arguments.Count == 0)
                {
                    return TryGetValue(memberAccess.Expression, out value);
                }
                if (arguments.Count == 1)
                {
                    return TryGetValue(arguments[0].Expression, out value);
                }
                return false;
            case IdentifierNameSyntax identifier when identifier.Identifier.ValueText == AsUtf8LiteralMethodName:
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
