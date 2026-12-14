using System;
using System.Diagnostics.CodeAnalysis;

namespace Utf8StringCs;

internal static class ThrowHelper
{
    public const string InvalidUtf8Sequence = "invalid UTF-8 sequence";
    public const string InvalidPackedLiteral = "invalid packed UTF-8 literal";

    [DoesNotReturn]
    public static void ArgumentException(string message, string paramName)
    {
        throw new ArgumentException(message, paramName);
    }

    [DoesNotReturn]
    public static void ArgumentOutOfRangeException(string paramName, int value)
    {
        throw new ArgumentOutOfRangeException(paramName, $"argument out of range, '{paramName}' is {value}");
    }
}
