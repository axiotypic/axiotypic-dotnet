// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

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
