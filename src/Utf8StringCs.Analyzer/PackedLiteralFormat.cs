using System.Globalization;
using System.Text;

namespace Utf8StringCs.Analyzer;

internal static class PackedLiteralFormat
{
    private const int HeaderLength = 4;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Pack(string value)
    {
        var bytes = StrictUtf8.GetBytes(value);
        var runeLength = Utf8LiteralSyntax.CountRunes(value);
        var chars = new char[HeaderLength + (bytes.Length + 1) / 2];
        chars[0] = (char)(bytes.Length & 0xFFFF);
        chars[1] = (char)((bytes.Length >> 16) & 0xFFFF);
        chars[2] = (char)(runeLength & 0xFFFF);
        chars[3] = (char)((runeLength >> 16) & 0xFFFF);
        for (var i = 0; i < bytes.Length; i++)
        {
            var index = HeaderLength + i / 2;
            chars[index] = (char)(chars[index] | (i % 2 == 0 ? bytes[i] : bytes[i] << 8));
        }
        return new string(chars);
    }

    public static string ToCSharpLiteral(string packed)
    {
        var sb = new StringBuilder(packed.Length * 6 + 2);
        sb.Append('"');
        foreach (var c in packed)
        {
            sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
        }
        sb.Append('"');
        return sb.ToString();
    }

    public static bool IsValid(string packed)
    {
        if (packed.Length < HeaderLength)
        {
            return false;
        }
        var byteLength = (uint)(packed[0] | (packed[1] << 16));
        var runeLength = (uint)(packed[2] | (packed[3] << 16));
        var dataLength = (uint)(packed.Length - HeaderLength);
        if ((((ulong)byteLength + 1) >> 1) != dataLength)
        {
            return false;
        }
        if ((byteLength & 1) != 0 && (packed[packed.Length - 1] >> 8) != 0)
        {
            return false;
        }
        var bytes = new byte[byteLength];
        for (var i = 0; i < bytes.Length; i++)
        {
            var c = packed[HeaderLength + i / 2];
            bytes[i] = (byte)(i % 2 == 0 ? c & 0xFF : c >> 8);
        }
        string decoded;
        try
        {
            decoded = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
        return Utf8LiteralSyntax.CountRunes(decoded) == runeLength;
    }
}
