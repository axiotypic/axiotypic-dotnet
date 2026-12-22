// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// Says whether a series element is missing: an NA value, or NaN in a floating-point series.
/// </summary>
internal static class MissingValue<T>
{
    /// <summary>Gets whether <typeparamref name="T"/> has a missing value at all.</summary>
    public static readonly bool CanOccur =
        typeof(T) == typeof(double)
        || typeof(T) == typeof(float)
        || typeof(T) == typeof(Half)
        || typeof(INaValue).IsAssignableFrom(typeof(T));

    public static bool Is(T value)
    {
        if (typeof(T) == typeof(double))
        {
            return double.IsNaN((double)(object)value!);
        }

        if (typeof(T) == typeof(float))
        {
            return float.IsNaN((float)(object)value!);
        }

        if (typeof(T) == typeof(Half))
        {
            return Half.IsNaN((Half)(object)value!);
        }

        // A type pattern on the interface would box every value. The JIT removes the box from a cast.
        return CanOccur && value is not null && ((INaValue)value).IsNa;
    }
}
