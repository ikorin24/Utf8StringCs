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
    private readonly IHolder? _inner;

    private const byte NullTermination = (byte)'\0';
    private static ReadOnlySpan<byte> EmptyBytes => "\0"u8;

    internal static UTF8Encoding Utf8Enc { get; } = new();

    public static Utf8String Empty => default;

    private Utf8String(BufferHolder buffer)
    {
        _inner = buffer;
    }

    private Utf8String(LiteralHolder literal)
    {
        _inner = literal;
    }

    public int ByteLength => _inner switch
    {
        BufferHolder buffer => buffer.ByteLength,
        LiteralHolder literal => literal.ByteLength,
        _ => 0,
    };

    public int RuneLength => _inner switch
    {
        BufferHolder buffer => buffer.RuneLength,
        LiteralHolder literal => literal.RuneLength,
        _ => 0,
    };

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

    // This method is only called from generated code.
    // It should not be called from user code for memory safety.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Utf8String FromLiteralUnchecked(ReadOnlySpan<byte> utf8Literal, int runeLength, Type anchor)
    {
        if (utf8Literal.IsEmpty)
        {
            return default;
        }
        return new Utf8String(new LiteralHolder(utf8Literal, runeLength, anchor));
    }

    public ref readonly byte ByteAt(int index)
    {
        if (_inner is BufferHolder buffer)
        {
            return ref buffer.ByteAt(index);
        }
        else if (_inner is LiteralHolder literal)
        {
            return ref literal.ByteAt(index);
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
            LiteralHolder literal => literal.AsSpan(),
            _ => ReadOnlySpan<byte>.Empty,
        };
    }

    public ref readonly byte GetPinnableReference()
    {
        if (_inner is BufferHolder buffer)
        {
            return ref buffer.GetRef();
        }
        else if (_inner is LiteralHolder literal)
        {
            return ref literal.GetRef();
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

    private interface IHolder
    {
    }

    private sealed class BufferHolder : IHolder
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

    private sealed class LiteralHolder : IHolder
    {
        private readonly byte* _ptr;
        private readonly int _byteLength;
        private readonly int _runeLength;
        private readonly Type _anchor;

        public int ByteLength => _byteLength;
        public int RuneLength => _runeLength;

        public unsafe LiteralHolder(ReadOnlySpan<byte> utf8Literal, int runeLength, Type anchor)
        {
            unsafe
            {
                Debug.Assert(utf8Literal.IsEmpty == false);
                _ptr = (byte*)Unsafe.AsPointer(in MemoryMarshal.AsRef<byte>(utf8Literal));
                _byteLength = utf8Literal.Length;
                _runeLength = runeLength;
                _anchor = anchor;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref readonly byte ByteAt(int index)
        {
            if ((uint)index >= (uint)_byteLength)
            {
                ThrowHelper.ArgumentOutOfRangeException(nameof(index), index);
            }
            unsafe
            {
                return ref Unsafe.Add(ref Unsafe.AsRef<byte>(_ptr), index);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ReadOnlySpan<byte> AsSpan()
        {
            unsafe
            {
                return MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef<byte>(_ptr), _byteLength);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref readonly byte GetRef()
        {
            unsafe
            {
                return ref Unsafe.AsRef<byte>(_ptr);
            }
        }
    }
}

public static class Utf8StringExtensions
{
    public static Utf8String ToUtf8String(this ReadOnlySpan<char> value)
    {
        return Utf8String.Create(value);
    }
}

internal static class ThrowHelper
{
    public const string InvalidUtf8Sequence = "invalid UTF-8 sequence";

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
