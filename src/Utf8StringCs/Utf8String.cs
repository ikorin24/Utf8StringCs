using System;
using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Utf8StringCs;

public readonly partial struct Utf8String : IEquatable<Utf8String>
{
    // string or BufferHolder
    private readonly object? _inner;

    private const byte NullTermination = (byte)'\0';
    private static ReadOnlySpan<byte> EmptyBytes => "\0"u8;

    internal static UTF8Encoding Utf8Enc { get; } = new();

    public static Utf8String Empty => default;

    private Utf8String(BufferHolder buffer)
    {
        _inner = buffer;
    }

    private Utf8String(string packedLiteral)
    {
        _inner = packedLiteral;
    }

    public int ByteLength => _inner switch
    {
        BufferHolder buffer => buffer.ByteLength,
        string packed => PackedLiteral.ByteLength(packed),
        _ => 0,
    };

    public int RuneLength => _inner switch
    {
        BufferHolder buffer => buffer.RuneLength,
        string packed => PackedLiteral.RuneLength(packed),
        _ => 0,
    };

    public bool IsAscii => ByteLength == RuneLength;

    public static Utf8String Create(ReadOnlySpan<byte> utf8Bytes)
    {
        if (TryCreate(utf8Bytes, out var utf8String) == false)
        {
            ThrowHelper.ArgumentException(ThrowHelper.InvalidUtf8Sequence, nameof(utf8Bytes));
        }
        return utf8String;
    }

    public static Utf8String Create(ReadOnlySpan<char> utf16Value)
    {
        return new Utf8String(BufferHolder.Create(utf16Value));
    }

    public static bool TryCreate(ReadOnlySpan<byte> utf8Bytes, out Utf8String instance)
    {
        if (BufferHolder.TryCreate(utf8Bytes, out var buffer))
        {
            instance = new Utf8String(buffer);
            return true;
        }
        else
        {
            instance = default;
            return false;
        }
    }

    // This method should be only called from generated code.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Utf8String FromPackedLiteral(string packedLiteral)
    {
        PackedLiteral.Validate(packedLiteral);
        if (PackedLiteral.ByteLength(packedLiteral) == 0)
        {
            return default;
        }
        // The packed literal is packed as little endian, so it is unpacked to BufferHolder on big endian platforms.
        if (BitConverter.IsLittleEndian == false)
        {
            return new Utf8String(PackedLiteral.Unpack(packedLiteral));
        }
        return new Utf8String(packedLiteral);
    }

    public ref readonly byte ByteAt(int index)
    {
        if (_inner is BufferHolder buffer)
        {
            return ref buffer.ByteAt(index);
        }
        else if (_inner is string packed)
        {
            return ref PackedLiteral.ByteAt(packed, index);
        }
        else
        {
            Debug.Assert(_inner is null);
            ThrowHelper.ArgumentOutOfRangeException(nameof(index), index);
            return ref Unsafe.NullRef<byte>();
        }
    }

    public override string ToString()
    {
        return Utf8Enc.GetString(AsSpan());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<byte> AsSpan()
    {
        return _inner switch
        {
            BufferHolder buffer => buffer.AsSpan(),
            string packed => PackedLiteral.AsSpan(packed),
            _ => ReadOnlySpan<byte>.Empty,
        };
    }

    public ref readonly byte GetPinnableReference()
    {
        if (_inner is BufferHolder buffer)
        {
            return ref buffer.GetRef();
        }
        else if (_inner is string packed)
        {
            return ref PackedLiteral.GetRef(packed);
        }
        else
        {
            Debug.Assert(_inner is null);
            // data is always null-terminated, even if empty.
            // Don't return null reference.
            return ref MemoryMarshal.AsRef<byte>(EmptyBytes);
        }
    }

    public static Utf8String operator +(Utf8String s1, Utf8String s2)
    {
        var byteLength = s1.ByteLength + s2.ByteLength;
        var runeLength = s1.RuneLength + s2.RuneLength;
        var bytes = new byte[byteLength + 1];
        s1.AsSpan().CopyTo(bytes);
        s2.AsSpan().CopyTo(bytes.AsSpan(s1.ByteLength));
        bytes[^1] = NullTermination;
        return new Utf8String(new BufferHolder(bytes, byteLength, runeLength));
    }

    public static implicit operator ReadOnlySpan<byte>(Utf8String str) => str.AsSpan();

    private sealed class BufferHolder
    {
        private readonly byte[] _bytes;
        private readonly int _byteLength;
        private readonly int _runeLength;

        public int ByteLength => _byteLength;
        public int RuneLength => _runeLength;

        public static BufferHolder Empty { get; } = new([NullTermination], 0, 0);

        public BufferHolder(byte[] bytes, int byteLength, int runeLength)
        {
            _bytes = bytes;
            _byteLength = byteLength;
            _runeLength = runeLength;
        }

        public static BufferHolder Create(ReadOnlySpan<byte> utf8Bytes)
        {
            if (TryCreate(utf8Bytes, out var instance) == false)
            {
                ThrowHelper.ArgumentException(ThrowHelper.InvalidUtf8Sequence, nameof(utf8Bytes));
            }
            return instance;
        }

        public static BufferHolder Create(ReadOnlySpan<char> utf16Value)
        {
            if (utf16Value.IsEmpty)
            {
                return Empty;
            }
            var byteLength = Utf8Enc.GetByteCount(utf16Value);
            var bytes = new byte[byteLength + 1];
            var payload = bytes.AsSpan(0, byteLength);
            Utf8Enc.GetBytes(utf16Value, payload);
            bytes[^1] = NullTermination;
            if (CountRune(payload, out var runeLength) == false)
            {
                ThrowHelper.ArgumentException("failed to count rune length", nameof(utf16Value));
            }
            return new BufferHolder(bytes, byteLength, runeLength);
        }

        private static bool CountRune(ReadOnlySpan<byte> utf8Bytes, out int runeLength)
        {
            runeLength = 0;
            var tmp = utf8Bytes;
            while (tmp.IsEmpty == false)
            {
                var status = Rune.DecodeFromUtf8(tmp, out _, out var consumed);
                if (status == OperationStatus.Done)
                {
                    runeLength++;
                    tmp = tmp[consumed..];
                }
                else
                {
                    return false;
                }
            }
            return true;
        }

        public static bool TryCreate(ReadOnlySpan<byte> utf8Bytes, [MaybeNullWhen(false)] out BufferHolder instance)
        {
            if (utf8Bytes.IsEmpty)
            {
                instance = Empty;
                return true;
            }
            if (CountRune(utf8Bytes, out var runeLength) == false)
            {
                instance = null;
                return false;
            }
            var data = new byte[utf8Bytes.Length + 1];
            utf8Bytes.CopyTo(data);
            data[^1] = NullTermination;
            instance = new BufferHolder(data, utf8Bytes.Length, runeLength);
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref readonly byte ByteAt(int index)
        {
            if ((uint)index >= (uint)_byteLength)
            {
                ThrowHelper.ArgumentOutOfRangeException(nameof(index), index);
            }
            return ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_bytes), index);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ReadOnlySpan<byte> AsSpan()
        {
            return MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetArrayDataReference(_bytes), _byteLength);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref readonly byte GetRef()
        {
            return ref MemoryMarshal.GetArrayDataReference(_bytes);
        }
    }

    private static class PackedLiteral
    {
        // Packed UTF-8 literal format
        //
        // A UTF-8 byte sequence is packed into a UTF-16 string literal.
        // Each index below is a char (2 bytes) index of the string.
        //
        //   index | content
        //   ------+------------------------------------------------------
        //     0   | byte length, low 16 bits
        //     1   | byte length, high 16 bits
        //     2   | rune length, low 16 bits
        //     3   | rune length, high 16 bits
        //     4.. | UTF-8 bytes, two bytes per char in little-endian order
        //         | (the first byte in the low 8 bits, the second byte in the high 8 bits)
        //
        // The number of data chars is (byte length + 1) / 2.
        //
        // Null termination:
        //   - even byte length: the '\0' char that the runtime appends to every string
        //   - odd byte length: the high 8 bits of the last char, which must be 0
        //
        // Example: "hello"u8 (68 65 6C 6C 6F)
        //
        //   "\u0005\u0000\u0005\u0000\u6568\u6C6C\u006F"
        //    |<byte_len> |<rune_len> | "he"| "ll"| "o\0"
        //
        // An empty literal is represented as default(Utf8String), not as a packed string.
        // On big-endian platforms, the data is unpacked into a byte[] instead.

        private const int HeaderLength = 4;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Validate(string packed)
        {
            ArgumentNullException.ThrowIfNull(packed);
            if (packed.Length < HeaderLength)
            {
                ThrowHelper.ArgumentException(ThrowHelper.InvalidPackedLiteral, nameof(packed));
            }
            var byteLength = (uint)ByteLength(packed);
            var runeLength = (uint)RuneLength(packed);
            var dataLength = (uint)(packed.Length - HeaderLength);
            if ((((ulong)byteLength + 1) >> 1) != dataLength
                || runeLength > byteLength
                || ((byteLength & 1) != 0 && (packed[^1] >> 8) != 0))
            {
                ThrowHelper.ArgumentException(ThrowHelper.InvalidPackedLiteral, nameof(packed));
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ByteLength(string packed) => ReadInt32(packed, 0);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int RuneLength(string packed) => ReadInt32(packed, 2);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ref readonly byte ByteAt(string packed, int index)
        {
            if ((uint)index >= (uint)ByteLength(packed))
            {
                ThrowHelper.ArgumentOutOfRangeException(nameof(index), index);
            }
            return ref Unsafe.Add(ref Unsafe.AsRef(in GetRef(packed)), index);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ReadOnlySpan<byte> AsSpan(string packed)
        {
            return MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in GetRef(packed)), ByteLength(packed));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ref readonly byte GetRef(string packed)
        {
            return ref Unsafe.As<char, byte>(ref Unsafe.Add(ref Unsafe.AsRef(in packed.GetPinnableReference()), HeaderLength));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static BufferHolder Unpack(string packed)
        {
            var byteLength = ByteLength(packed);
            var bytes = new byte[byteLength + 1];
            for (var i = 0; i < byteLength; i++)
            {
                var c = packed[HeaderLength + (i >> 1)];
                bytes[i] = (byte)((i & 1) == 0 ? c : c >> 8);
            }
            bytes[^1] = NullTermination;
            return new BufferHolder(bytes, byteLength, RuneLength(packed));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int ReadInt32(string packed, int index)
        {
            ref var low = ref Unsafe.Add(ref Unsafe.AsRef(in packed.GetPinnableReference()), index);
            return low | (Unsafe.Add(ref low, 1) << 16);
        }
    }
}

public static class Utf8StringExtensions
{
    public static Utf8String ToUtf8String(this ReadOnlySpan<char> value)
    {
        return Utf8String.Create(value);
    }

    public static Utf8String ToUtf8String(this ReadOnlySpan<byte> utf8Bytes)
    {
        return Utf8String.Create(utf8Bytes);
    }
}
