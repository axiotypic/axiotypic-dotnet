// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic;

/// <summary>
/// A closed interval with inclusive bounds, or an empty range.
/// </summary>
/// <remarks>
/// An empty string denotes the empty range. Otherwise parsing tries the first seven colons in order
/// and accepts the first that separates two valid bounds in ascending order. A decimal separator of
/// <c>:</c> can make the text ambiguous. Use invariant formatting for a round trip.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
[SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "The bounds and parsing rules depend on the numeric type.")]
[JsonConverter(typeof(JsonStringRangeConverterFactory))]
public readonly record struct Range<T> : ISpanFormattable, ISpanParsable<Range<T>>
    where T : INumber<T>, IMinMaxValue<T>
{
    /// <summary>
    /// Buffer size sufficient for two invariant, default-formatted 64-bit integers and their separator.
    /// Wider types, custom formats and other cultures may require more space.
    /// </summary>
    public const int MaxLength = 64;

    /// <summary>
    /// Gets the empty range. It includes no values, even when the bounds default to zero.
    /// </summary>
    public static readonly Range<T> Empty;

    /// <summary>
    /// Gets the range from <c>T.MinValue</c> to <c>T.MaxValue</c>. For floating-point types
    /// with finite limits, this excludes both infinities.
    /// </summary>
    public static readonly Range<T> Unbounded = new(T.MinValue, T.MaxValue);

    // Three colons in each ISO 8601 date and time with an offset, and the separator. The limit keeps the time to parse
    // long text in proportion to its length.
    private const int MaxColonCount = 7;

    private readonly bool _hasValue;

    /// <summary>
    /// Initializes a new <see cref="Range{T}"/> with the inclusive <paramref name="start"/> and inclusive <paramref name="end"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is greater than <paramref name="end"/>, or either bound is <c>NaN</c>.</exception>
    [JsonConstructor]
    public Range(T start, T end)
    {
        if (T.IsNaN(start))
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(start), "Range start cannot be NaN.");
        }

        if (T.IsNaN(end))
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(end), "Range end cannot be NaN.");
        }

        Guard.IsLessThanOrEqualTo(start, end);

        Start = start;
        End = end;
        _hasValue = true;
    }

    /// <summary>
    /// The inclusive start of the range of values.
    /// </summary>
    public T Start { get; }

    /// <summary>
    /// The inclusive end of the range of values.
    /// </summary>
    public T End { get; }

    /// <summary>
    /// Gets a value indicating whether this range is <see cref="Empty"/>.
    /// </summary>
    public bool IsEmpty => !_hasValue;

    /// <summary>
    /// Gets the difference between <see cref="End"/> and <see cref="Start"/>
    /// (the geometric length of the closed interval).
    /// </summary>
    /// <remarks>
    /// A non-empty integer range includes <c>Difference + 1</c> values. Convert both
    /// bounds to a wider type before subtracting if the difference may overflow.
    /// </remarks>
    /// <exception cref="OverflowException">Checked subtraction overflows <typeparamref name="T"/>.</exception>
    public T Difference => checked(End - Start);

    /// <summary>
    /// Gets the difference between <see cref="End"/> and <see cref="Start"/>.
    /// </summary>
    [Obsolete("Use " + nameof(Difference) + " instead. The name 'Length' was misleading for integer ranges: it returns End - Start, not the inclusive integer count (which is End - Start + 1).")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public T Length => Difference;

    /// <summary>
    /// Indicates if the value is within the range specified.
    /// </summary>
    /// <returns><see langword="true"/> if <paramref name="value"/> is greater than or equal to
    /// <see cref="Start"/> and less than or equal to <see cref="End"/>, otherwise
    /// <see langword="false"/>.</returns>
    public bool Includes(T value)
    {
        if (!_hasValue || T.IsNaN(value))
        {
            return false;
        }

        return Start <= value && value <= End;
    }

    /// <summary>
    /// Gets the inclusive bounds. Returns <see langword="false"/> for an empty range and sets both
    /// outputs to the default value of <typeparamref name="T"/>. Otherwise returns <see langword="true"/>.
    /// </summary>
    public bool TryGetBounds([MaybeNullWhen(false)] out T start, [MaybeNullWhen(false)] out T end)
    {
        Deconstruct(out start, out end);
        return _hasValue;
    }

    /// <summary>
    /// Deconstructs this range into its start and end values. Use <see cref="TryGetBounds"/>
    /// to distinguish an empty range from one whose bounds both have the default value.
    /// </summary>
    public void Deconstruct(out T start, out T end)
    {
        start = Start;
        end = End;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        if (!_hasValue)
        {
            return string.Empty;
        }

        Span<char> buffer = stackalloc char[128];
        if (TryFormat(buffer, out var charsWritten, format, formatProvider))
        {
            return buffer[..charsWritten].ToString();
        }

        var length = 256;
        while (true)
        {
            var rented = ArrayPool<char>.Shared.Rent(length);
            try
            {
                if (TryFormat(rented, out charsWritten, format, formatProvider))
                {
                    return rented.AsSpan(0, charsWritten).ToString();
                }

                length = checked(rented.Length * 2);
            }
            finally
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Tries to format this range into <paramref name="destination"/>.
    /// </summary>
    public bool TryFormat(Span<char> destination, out int charsWritten)
    {
        return TryFormat(destination, out charsWritten, default, default);
    }

    /// <summary>
    /// Tries to format this range into <paramref name="destination"/> using the specified <paramref name="format"/>.
    /// </summary>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format)
    {
        return TryFormat(destination, out charsWritten, format, null);
    }

    /// <inheritdoc/>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (!_hasValue)
        {
            charsWritten = 0;
            return true;
        }

        // Writing the start must not change the format used for the end.
        if (format.Overlaps(destination))
        {
            format = format.ToString();
        }

        if (!Start.TryFormat(destination, out var charsWritten1, format, provider))
        {
            charsWritten = 0;
            return false;
        }

        if (charsWritten1 >= destination.Length)
        {
            charsWritten = 0;
            return false;
        }

        destination[charsWritten1++] = ':';

        if (!End.TryFormat(destination[charsWritten1..], out var charsWritten2, format, provider))
        {
            charsWritten = 0;
            return false;
        }

        charsWritten = charsWritten1 + charsWritten2;
        return true;
    }

    /// <inheritdoc/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Range<T> result)
    {
        if (s.IsEmpty)
        {
            result = Empty;
            return true;
        }

        // The time and offset of an ISO 8601 timestamp can contain colons of their own.
        var separator = -1;

        for (var i = 0; i < MaxColonCount; i++)
        {
            var next = s[(separator + 1)..].IndexOf(':');

            if (next < 0)
            {
                break;
            }

            separator += next + 1;

            if (T.TryParse(s[..separator], provider, out var start)
                && T.TryParse(s[(separator + 1)..], provider, out var end)
                && !T.IsNaN(start) && !T.IsNaN(end) && start <= end)
            {
                result = new(start, end);
                return true;
            }
        }

        result = default;
        return false;
    }

    /// <inheritdoc/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Range<T> result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <inheritdoc/>
    public static Range<T> Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return TryParse(s, provider, out var result)
            ? result
            : ThrowHelper.ThrowFormatException<Range<T>>($"Invalid {nameof(Range)} value.");
    }

    /// <inheritdoc/>
    public static Range<T> Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Implicitly converts a tuple of <c>(start, end)</c> to a <see cref="Range{T}"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The bounds are reversed or either bound is <c>NaN</c>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator Range<T>((T start, T end) valueTuple)
    {
        return new(valueTuple.start, valueTuple.end);
    }

    /// <summary>
    /// Implicitly converts a <see cref="Range{T}"/> to a tuple of <c>(start, end)</c>.
    /// The tuple loses the distinction between an empty range and two default bounds.
    /// Use <see cref="TryGetBounds"/> to preserve it.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator (T start, T end)(Range<T> range)
    {
        return (range.Start, range.End);
    }

#pragma warning restore CA2225 // Operator overloads have named alternates
}
