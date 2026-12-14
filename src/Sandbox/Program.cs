using System;
using Utf8StringCs;

namespace Sandbox
{
    public sealed class Program
    {
        private readonly static Utf8String Hello = "hello"u8.AsUtf8Literal();

        private static void Main()
        {
            Dump(Hello);

            var foo = "foo"u8.AsUtf8Literal();
            Dump(foo);

            var world = ", world".ToUtf8String();
            Dump(world);

            var bar = Hello + world;
            Dump(bar);
        }

        private static void Dump(Utf8String s)
        {
            Console.WriteLine($"(ByteLength: {s.ByteLength}, RuneLength: {s.RuneLength}) \"{s}\"");
        }
    }
}

// 本来は Source Generator で生成されるコード
namespace Utf8StringCs
{
    internal static class __Utf8Literal
    {
        [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static Utf8String AsUtf8Literal(this global::System.ReadOnlySpan<byte> utf8Literal)
        {
            if (global::System.MemoryExtensions.SequenceEqual(utf8Literal, "hello"u8))
            {
                return Utf8String.FromLiteralUnchecked(utf8Literal, 5, typeof(__Utf8Literal));
            }
            if (global::System.MemoryExtensions.SequenceEqual(utf8Literal, "foo"u8))
            {
                return Utf8String.FromLiteralUnchecked(utf8Literal, 3, typeof(__Utf8Literal));
            }
            return Unreachable();
        }

        [global::System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static Utf8String Unreachable()
        {
            throw new global::System.Diagnostics.UnreachableException();
        }
    }
}
