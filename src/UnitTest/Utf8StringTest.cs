using System;
using System.Runtime.CompilerServices;
using Utf8StringCs;

namespace UnitTest
{
    public class Utf8StringTest
    {
        public static TheoryData<Utf8String> EmptyCases => new()
        {
            { default(Utf8String) },
            { Utf8String.Empty },
            { Utf8String.Create(""u8) },
        };

        [Fact]
        public void StructSize()
        {
            Assert.Equal(IntPtr.Size, Unsafe.SizeOf<Utf8String>());
        }

        [Theory]
        [MemberData(nameof(EmptyCases))]
        public void Empty(Utf8String s)
        {
            Assert.Equal(0, s.ByteLength);
            Assert.Equal(0, s.RuneLength);
            Assert.True(s.AsSpan().SequenceEqual([]));

            Assert.Equal(s, default);
            Assert.Equal(s, Utf8String.Empty);
            Assert.Equal(s, (ReadOnlySpan<byte>)[]);
            Assert.Equal(s, Utf8String.Create(""u8));
            Assert.Equal(s, ""u8);
            Assert.Equal(s, ""u8.AsUtf8Literal());

            Assert.True(s == default);
            Assert.True(s == Utf8String.Empty);
            Assert.True(s == []);
            Assert.True(s == Utf8String.Create(""u8));
            Assert.True(s == ""u8);
            Assert.True(s == ""u8.AsUtf8Literal());

            Assert.True(s.Equals(default));
            Assert.True(s.Equals(Utf8String.Empty));
            Assert.True(s.Equals([]));
            Assert.True(s.Equals(Utf8String.Create(""u8)));
            Assert.True(s.Equals(""u8));
            Assert.True(s.Equals(""u8.AsUtf8Literal()));

            unsafe
            {
                fixed (byte* p = s)
                {
                    // The pointer is not null even if the Utf8String is empty,
                    // and it must be null-terminated.
                    Assert.NotNull(p);
                    Assert.Equal((byte)'\0', p[s.ByteLength]);
                }
            }

            Assert.Equal("", s.ToString());
            Assert.Equal("".ToUtf8String(), s);

            Assert.Throws<ArgumentOutOfRangeException>(() => s.ByteAt(0));
        }
    }
}
