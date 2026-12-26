// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace Axiotypic;

/// <summary>
/// Specifies a range of comparable values where the lower or upper bound may be unspecified.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct UnboundedRange<T>
    where T : struct, IComparable<T>
{
    /// <summary>
    /// A range with no lower or upper bound. Floating-point NaN is still excluded.
    /// </summary>
    public static readonly UnboundedRange<T> Infinite;

    /// <summary>
    /// Initializes a <see cref="UnboundedRange{T}"/> value.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is greater than <paramref name="end"/>, or either bound is a floating-point NaN.</exception>
    [JsonConstructor]
    public UnboundedRange(T? start, T? end) : this(start, end, nameof(start), nameof(end))
    {
    }

    private UnboundedRange(T? start, T? end, string startName, string endName)
    {
        if (start is not null && IsFloatingPointNaN(start.Value))
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(startName, "Range start cannot be NaN.");
        }

        if (end is not null && IsFloatingPointNaN(end.Value))
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(endName, "Range end cannot be NaN.");
        }

        if (start is not null && end is not null)
        {
            Guard.IsLessThanOrEqualTo(start.Value, end.Value, startName);
        }

        Start = start;
        End = end;
    }

    internal static UnboundedRange<T> Create(T? minimum, T? maximum)
    {
        return new(minimum, maximum, nameof(minimum), nameof(maximum));
    }

    /// <summary>
    /// The inclusive start of the range of values.
    /// </summary>
    public T? Start { get; }

    /// <summary>
    /// The inclusive end of the range of values.
    /// </summary>
    public T? End { get; }

    /// <summary>
    /// Indicates if the value is within the range specified. Only the NaN of a .NET floating-point type is
    /// excluded: the missing value of another type is compared like any other value.
    /// </summary>
    /// <returns><see langword="true"/> if <paramref name="value"/> satisfies every
    /// specified bound and is not a floating-point NaN.</returns>
    public bool Includes(T value)
    {
        return !IsFloatingPointNaN(value)
            && (Start is null || Start.Value.CompareTo(value) <= 0)
            && (End is null || End.Value.CompareTo(value) >= 0);
    }

    private static bool IsFloatingPointNaN(T value)
    {
        return (value is double d && double.IsNaN(d))
            || (value is float f && float.IsNaN(f))
            || (value is Half h && Half.IsNaN(h))
            || (value is BFloat16 b && BFloat16.IsNaN(b))
            || (value is NFloat nf && NFloat.IsNaN(nf))
            || (value is Decimal32 d32 && Decimal32.IsNaN(d32))
            || (value is Decimal64 d64 && Decimal64.IsNaN(d64))
            || (value is Decimal128 d128 && Decimal128.IsNaN(d128));
    }
}

/// <summary>
/// Factory methods for building <see cref="UnboundedRange{T}"/> values.
/// </summary>
public static class UnboundedRange
{
    /// <summary>
    /// Creates a bounded range <c>[minimum, maximum]</c>.
    /// </summary>
    /// <param name="minimum">The inclusive lower bound.</param>
    /// <param name="maximum">The inclusive upper bound.</param>
    public static UnboundedRange<T> Between<T>(T minimum, T maximum)
        where T : struct, IComparable<T>
    {
        return UnboundedRange<T>.Create(minimum, maximum);
    }

    /// <summary>
    /// Creates an open-ended range <c>[minimum, ∞)</c> that includes every value greater
    /// than or equal to <paramref name="minimum"/>.
    /// </summary>
    /// <param name="minimum">The inclusive lower bound.</param>
    public static UnboundedRange<T> GreaterThanOrEqual<T>(T minimum)
        where T : struct, IComparable<T>
    {
        return UnboundedRange<T>.Create(minimum, null);
    }

    /// <summary>
    /// Creates an open-ended range <c>(-∞, maximum]</c> that includes every value less
    /// than or equal to <paramref name="maximum"/>.
    /// </summary>
    /// <param name="maximum">The inclusive upper bound.</param>
    public static UnboundedRange<T> LessThanOrEqual<T>(T maximum)
        where T : struct, IComparable<T>
    {
        return UnboundedRange<T>.Create(null, maximum);
    }
}
