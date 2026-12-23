using System;
using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Soenneker.Utils.PooledStringBuilders;

public ref partial struct PooledStringBuilder
{
    /// <summary>
    /// Appends space for the specified number of characters and returns a span for writing.
    /// </summary>
    /// <param name="length">The number of characters to reserve.</param>
    /// <returns>A span over the appended region. Empty if length is less than or equal to zero.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<char> AppendSpan(int length)
    {
        if (length <= 0)
        {
            ThrowIfDisposed(); // keep semantics: disposed still throws
            return Span<char>.Empty;
        }

        int oldPos = _pos;
        Span<char> buf = _chars;

        if (length > buf.Length - oldPos)
        {
            if (buf.IsEmpty)
                Initialize(length);
            else
                Grow(checked(oldPos + length));
            buf = _chars;
        }

        Span<char> result = buf.Slice(oldPos, length);
        _pos = oldPos + length;
        return result;
    }

    /// <summary>
    /// Appends a single character.
    /// </summary>
    /// <param name="c">The character to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(char c)
    {
        Span<char> buf = _chars;
        int i = _pos;
        if ((uint)i >= (uint)buf.Length)
        {
            if (buf.IsEmpty)
                Initialize(_defaultCapacity);
            else
                Grow(i + 1);
            buf = _chars;
        }
        buf[i] = c;
        _pos = i + 1;
    }
    /// <summary>
    /// Appends a string. Does nothing if the value is null or empty.
    /// </summary>
    /// <param name="value">The string to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(string? value)
    {
        Append(value.AsSpan());
    }

    /// <summary>
    /// Appends the characters from the specified read-only span.
    /// </summary>
    /// <param name="value">The span of characters to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(scoped ReadOnlySpan<char> value)
    {
        if (value.Length == 0)
        {
            ThrowIfDisposed();
            return;
        }

        int len = value.Length;
        Span<char> buf = _chars;

        if (len > buf.Length - _pos)
        {
            if (buf.IsEmpty)
            {
                Initialize(len);
                buf = _chars;
            }
            else
            {
                GrowAndAppend(value, appendNewline: false);
                return;
            }
        }

        value.CopyTo(buf.Slice(_pos));
        _pos += len;
    }

    /// <summary>
    /// Appends two characters.
    /// </summary>
    /// <param name="c1">The first character.</param>
    /// <param name="c2">The second character.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(char c1, char c2)
    {
        Span<char> destination = AppendSpan(2);
        destination[0] = c1;
        destination[1] = c2;
    }

    /// <summary>
    /// Appends three characters.
    /// </summary>
    /// <param name="c1">The first character.</param>
    /// <param name="c2">The second character.</param>
    /// <param name="c3">The third character.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(char c1, char c2, char c3)
    {
        Span<char> destination = AppendSpan(3);
        destination[0] = c1;
        destination[1] = c2;
        destination[2] = c3;
    }

    /// <summary>
    /// Appends a character repeated the specified number of times.
    /// </summary>
    /// <param name="c">The character to append.</param>
    /// <param name="count">The number of times to append the character. If less than or equal to zero, nothing is appended.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(char c, int count)
    {
        if (count <= 0)
        {
            ThrowIfDisposed();
            return;
        }

        int oldPos = _pos;
        Span<char> buf = _chars;

        if (count > buf.Length - oldPos)
        {
            if (buf.IsEmpty)
                Initialize(count);
            else
                Grow(checked(oldPos + count));
            buf = _chars;
        }

        buf.Slice(oldPos, count).Fill(c);
        _pos = oldPos + count;
    }

    /// <summary>
    /// Appends the string representation of a 32-bit signed integer using invariant culture.
    /// </summary>
    /// <param name="value">The value to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(int value) => AppendInteger(value, (uint)value, 11);

    /// <summary>
    /// Appends the string representation of a 32-bit unsigned integer using invariant culture.
    /// </summary>
    /// <param name="value">The value to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(uint value) => AppendInteger(value, value, 10);

    /// <summary>
    /// Appends the string representation of a 64-bit signed integer using invariant culture.
    /// </summary>
    /// <param name="value">The value to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(long value) => AppendInteger(value, (ulong)value, 20);

    /// <summary>
    /// Appends the string representation of a 64-bit unsigned integer using invariant culture.
    /// </summary>
    /// <param name="value">The value to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append(ulong value) => AppendInteger(value, value, 20);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AppendInteger<T>(T value, ulong unsignedValue, int maxChars) where T : struct, ISpanFormattable
    {
        if (unsignedValue < 100)
        {
            int number = (int)unsignedValue;
            if (number < 10)
            {
                Append((char)('0' + number));
                return;
            }

            if (_chars.Length - _pos >= 2)
            {
                WritePair(_chars, _pos, number);
                _pos += 2;
                return;
            }
        }
        else if (unsignedValue < 10000 && _chars.Length - _pos >= 4)
        {
            _pos = WriteSmall(_chars, _pos, (int)unsignedValue);
            return;
        }

        if (value is int i && i < 0 && _chars.Length - _pos >= 11)
        {
            uint magnitude = unchecked((uint)-i);
            if (magnitude < 10000)
                AppendSmallNegative((int)magnitude);
            else
                _pos += FormatNegative(_chars.Slice(_pos), magnitude);
            return;
        }

        if (value is long l && l < 0 && _chars.Length - _pos >= 20)
        {
            ulong magnitude = unchecked((ulong)-l);
            if (magnitude < 10000)
                AppendSmallNegative((int)magnitude);
            else
                _pos += FormatNegative(_chars.Slice(_pos), magnitude);
            return;
        }

        if (!value.TryFormat(_chars.Slice(_pos), out int written, default, CultureInfo.InvariantCulture))
        {
            Grow(checked(_pos + maxChars));
            value.TryFormat(_chars.Slice(_pos), out written, default, CultureInfo.InvariantCulture);
        }

        _pos += written;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int WriteSmall(Span<char> destination, int pos, int number)
    {
        if (number >= 100)
        {
            int high = number / 100;
            if (high < 10)
                destination[pos++] = (char)('0' + high);
            else
            {
                WritePair(destination, pos, high);
                pos += 2;
            }

            number -= high * 100;
        }

        WritePair(destination, pos, number);
        return pos + 2;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WritePair(Span<char> destination, int position, int value)
    {
        const string pairs =
            "0001020304050607080910111213141516171819" +
            "2021222324252627282930313233343536373839" +
            "4041424344454647484950515253545556575859" +
            "6061626364656667686970717273747576777879" +
            "8081828384858687888990919293949596979899";
        pairs.AsSpan(value * 2, 2).CopyTo(destination.Slice(position, 2));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AppendSmallNegative(int magnitude)
    {
        int pos = _pos;
        _chars[pos++] = '-';
        if (magnitude < 10)
        {
            _chars[pos] = (char)('0' + magnitude);
            _pos = pos + 1;
            return;
        }

        _pos = WriteSmall(_chars, pos, magnitude);
    }

    // The caller reserves enough room for the sign and the largest possible magnitude.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int FormatNegative<T>(Span<char> destination, T magnitude) where T : struct, ISpanFormattable
    {
        destination[0] = '-';
        magnitude.TryFormat(destination[1..], out int written, default, CultureInfo.InvariantCulture);
        return written + 1;
    }

    /// <summary>
    /// Appends the string representation of a span-formattable value.
    /// </summary>
    /// <typeparam name="T">The type of the value, must implement <see cref="ISpanFormattable"/>.</typeparam>
    /// <param name="value">The value to format and append.</param>
    /// <param name="format">The format to use.</param>
    /// <param name="provider">The format provider. Can be null for default formatting.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Append<T>(T value, scoped ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
        where T : ISpanFormattable
    {
        Span<char> buf = _chars;
        if (buf.IsEmpty)
            ThrowIfDisposed();

        if (value.TryFormat(buf.Slice(_pos), out int written, format, provider))
        {
            _pos += written;
            return;
        }

        AppendFormattedSlow(value, format, provider);
    }

    // Only used after TryFormat reports insufficient space. Skip pool buckets that cannot fit the result.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int MinimumFormatLength<T>(ReadOnlySpan<char> format)
    {
        if (typeof(T) == typeof(Guid))
        {
            if (format.IsEmpty)
                return 36;

            return format[0] switch
            {
                'n' or 'N' => 32,
                'x' or 'X' => 68,
                'p' or 'P' or 'b' or 'B' => 38,
                _ => 36
            };
        }

        if (typeof(T) == typeof(DateTimeOffset) || typeof(T) == typeof(DateTime))
        {
            if (format.Length != 1 || format[0] is not ('o' or 'O'))
                return 0;

            return typeof(T) == typeof(DateTimeOffset) ? 33 : 27;
        }

        if (typeof(T) != typeof(int) && typeof(T) != typeof(uint) && typeof(T) != typeof(long) && typeof(T) != typeof(ulong) &&
            typeof(T) != typeof(short) && typeof(T) != typeof(ushort) && typeof(T) != typeof(byte) && typeof(T) != typeof(sbyte) &&
            typeof(T) != typeof(Int128) && typeof(T) != typeof(UInt128))
            return 0;

        // Single-digit padding rarely skips a bucket. Nine precision digits fit in an int.
        if (format.Length is < 3 or > 10 || format[0] is not ('D' or 'd' or 'X' or 'x' or 'B' or 'b'))
            return 0;

        return ReadPrecision(format[1..]);
    }

    private static int ReadPrecision(ReadOnlySpan<char> digits)
    {
        int precision = 0;
        foreach (char c in digits)
        {
            if (!char.IsAsciiDigit(c))
                return 0;

            precision = precision * 10 + (c - '0');
        }

        return precision;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AppendFormattedSlow<T>(T value, scoped ReadOnlySpan<char> format, IFormatProvider? provider)
        where T : ISpanFormattable
    {
        // Keep the original storage alive for aliased formats. Copy the prefix only once, on success.
        int capacity = _chars.Length;
        long required = _buffer is null ? (long)capacity + 1 : (long)capacity * 2;
        required = Math.Max(required, (long)_pos + MinimumFormatLength<T>(format));
        while (true)
        {
            if (capacity >= Array.MaxLength)
                throw new OutOfMemoryException();

            char[] candidate = RentBuffer((int)Math.Min(required, Array.MaxLength), capacity, _buffer);
            try
            {
                if (value.TryFormat(candidate.AsSpan(_pos), out int written, format, provider))
                {
                    _chars.Slice(0, _pos).CopyTo(candidate);
                    ReplaceBuffer(candidate);
                    _pos += written;
                    return;
                }

                capacity = candidate.Length;
                required = (long)capacity * 2;
            }
            finally
            {
                if (!ReferenceEquals(candidate, _buffer))
                    ArrayPool<char>.Shared.Return(candidate);
            }
        }
    }

    /// <summary>
    /// Appends a newline character.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AppendLine() => Append('\n');

    /// <summary>
    /// Appends a character followed by a newline.
    /// </summary>
    /// <param name="c">The character to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AppendLine(char c) => Append(c, '\n');

    /// <summary>
    /// Appends a string followed by a newline.
    /// </summary>
    /// <param name="value">The string to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AppendLine(string? value) => AppendLine(value.AsSpan());

    /// <summary>
    /// Appends the characters from a span followed by a newline.
    /// </summary>
    /// <param name="value">The span of characters to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AppendLine(scoped ReadOnlySpan<char> value)
    {
        Span<char> buf = _chars;
        if (value.Length >= buf.Length - _pos)
        {
            if (buf.IsEmpty)
            {
                Initialize(checked(value.Length + 1));
                buf = _chars;
            }
            else
            {
                GrowAndAppend(value, appendNewline: true);
                return;
            }
        }

        value.CopyTo(buf.Slice(_pos));
        int newPos = _pos + value.Length + 1;
        buf[newPos - 1] = '\n';
        _pos = newPos;
    }

    /// <summary>
    /// Appends the string representation of a span-formattable value followed by a newline.
    /// </summary>
    /// <typeparam name="T">The type of the value, must implement <see cref="ISpanFormattable"/>.</typeparam>
    /// <param name="value">The value to format and append.</param>
    /// <param name="format">The format to use.</param>
    /// <param name="provider">The format provider. Can be null for default formatting.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AppendLine<T>(T value, scoped ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
        where T : ISpanFormattable
    {
        Append(value, format, provider);
        Append('\n');
    }

    /// <summary>
    /// Appends the separator character only if the builder already has content.
    /// </summary>
    /// <param name="separator">The separator character to append when the builder is not empty.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void AppendSeparatorIfNotEmpty(char separator)
    {
        ThrowIfDisposed();
        if (_pos != 0)
            Append(separator);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void GrowAndAppend(scoped ReadOnlySpan<char> value, bool appendNewline)
    {
        int newPos = checked(_pos + value.Length + (appendNewline ? 1 : 0));
        char[] buffer = GrowAndAppendCore(_chars.Slice(0, _pos), value, appendNewline, newPos, _chars.Length, _buffer);
        ReplaceBuffer(buffer);
        _pos = newPos;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static char[] GrowAndAppendCore(ReadOnlySpan<char> contents, ReadOnlySpan<char> value, bool appendNewline, int required, int capacity, char[]? previous)
    {
        char[] buffer = RentBuffer(required, capacity, previous);
        contents.CopyTo(buffer);
        value.CopyTo(buffer.AsSpan(contents.Length));
        if (appendNewline)
            buffer[required - 1] = '\n';
        return buffer;
    }

    /// <summary>Appends one command-line argument, quoting whitespace and escaping embedded quotes and trailing backslashes.</summary>
    public void AppendQuotedArgument(string value)
    {
        bool requiresQuotes = value.Length == 0;

        for (var index = 0; index < value.Length && !requiresQuotes; index++)
            requiresQuotes = char.IsWhiteSpace(value[index]) || value[index] == '"';

        if (!requiresQuotes)
        {
            Append(value);
            return;
        }

        Append('"');
        ReadOnlySpan<char> remaining = value;
        while (true)
        {
            int quote = remaining.IndexOf('"');
            ReadOnlySpan<char> segment = quote < 0 ? remaining : remaining[..quote];
            Append(segment);
            // Double only backslashes immediately before a quote or the closing delimiter.
            int trailing = segment.Length - segment.TrimEnd('\\').Length;
            if (trailing != 0)
                Append('\\', trailing);
            if (quote < 0)
                break;

            Append("\\\"");
            remaining = remaining[(quote + 1)..];
        }
        Append('"');
    }
}
