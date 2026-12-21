using System;
using Utf8StringCs;

namespace Sandbox
{
    public sealed class Program
    {
        private readonly static Utf8String Hello = "hello"u8.ToUtf8String();

        private static void Main()
        {
            Dump(Hello);

            var foo = "foo"u8.ToUtf8String();
            Dump(foo);

            var world = ", world"u8.ToUtf8String();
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
