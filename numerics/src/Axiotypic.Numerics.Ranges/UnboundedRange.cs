// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics;

/// <summary>
/// Specifies a range of comparable values where the lower or upper bound may be unspecified.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct UnboundedRange<T>
    where T : struct, IComparable<T>
{
    /// <summary>
    /// A range with no lower or upper bound. <see cref="Includes"/> returns <see langword="true"/>
    /// for any value.
    /// </summary>
    public static readonly UnboundedRange<T> Infinite;

    /// <summary>
    /// Initialises a <see cref="UnboundedRange{T}"/> value.
    /// </summary>
    [JsonConstructor]
    public UnboundedRange(T? start, T? end)
    {
        if (start is not null && IsFloatingPointNaN(start.Value))
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(start), "Range start cannot be NaN.");
        }

        if (end is not null && IsFloatingPointNaN(end.Value))
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(end), "Range end cannot be NaN.");
        }

        if (start is not null && end is not null)
        {
            Guard.IsLessThanOrEqualTo(start.Value, end.Value);
        }

        Start = start;
        End = end;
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
    /// Indicates if the value is within the range specified.
    /// </summary>
    /// <returns><see langword="true"/> if <paramref name="value"/> is greater that or equal to
    /// <see cref="Start"/> and less than or equal to <see cref="End"/>, otherwise
    /// <see langword="false"/>.</returns>
    public bool Includes(T value)
    {
        if (IsFloatingPointNaN(value))
        {
            return false;
        }

        if (Start is not null)
        {
            return End is not null
                ? Start.Value.CompareTo(value) <= 0 && End.Value.CompareTo(value) >= 0
                : Start.Value.CompareTo(value) <= 0;
        }

        if (End is not null)
        {
            return End.Value.CompareTo(value) >= 0;
        }

        // Both null

        return true;
    }

    private static bool IsFloatingPointNaN(T value)
    {
        return (value is double d && double.IsNaN(d))
            || (value is float f && float.IsNaN(f))
            || (value is Half h && Half.IsNaN(h))
            || (value is NFloat nf && NFloat.IsNaN(nf));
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
        return new(minimum, maximum);
    }

    /// <summary>
    /// Creates an open-ended range <c>[minimum, ∞)</c> that includes every value greater
    /// than or equal to <paramref name="minimum"/>.
    /// </summary>
    /// <param name="minimum">The inclusive lower bound.</param>
    public static UnboundedRange<T> GreaterThanOrEqual<T>(T minimum)
        where T : struct, IComparable<T>
    {
        return new(minimum, default);
    }

    /// <summary>
    /// Creates an open-ended range <c>(-∞, maximum]</c> that includes every value less
    /// than or equal to <paramref name="maximum"/>.
    /// </summary>
    /// <param name="maximum">The inclusive upper bound.</param>
    public static UnboundedRange<T> LessThanOrEqual<T>(T maximum)
        where T : struct, IComparable<T>
    {
        return new(default, maximum);
    }
}
