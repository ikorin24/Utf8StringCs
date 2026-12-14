using System;

namespace Utf8StringCs
{
    partial struct Utf8String
    {
        public override bool Equals(object? obj) => obj is Utf8String str && Equals(str);

        public bool Equals(Utf8String other) => Equals(this, other);

        public bool Equals(ReadOnlySpan<byte> other) => Equals(this, other);

        public static bool Equals(Utf8String a, Utf8String b)
        {
            if (a._inner == b._inner)
            {
                return true;
            }
            return Equals(a, b.AsSpan());
        }

        public static bool Equals(Utf8String a, ReadOnlySpan<byte> b)
        {
            return a.AsSpan().SequenceEqual(b);
        }

        // TODO: StringComparison overload

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.AddBytes(AsSpan());
            return hash.ToHashCode();
        }

        public static bool operator ==(Utf8String left, Utf8String right) => left.Equals(right);
        public static bool operator !=(Utf8String left, Utf8String right) => !(left == right);
        public static bool operator ==(Utf8String left, ReadOnlySpan<byte> right) => left.Equals(right);
        public static bool operator !=(Utf8String left, ReadOnlySpan<byte> right) => !(left == right);
        public static bool operator ==(ReadOnlySpan<byte> left, Utf8String right) => right.Equals(left);
        public static bool operator !=(ReadOnlySpan<byte> left, Utf8String right) => !(left == right);
    }
}
