// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

/// <summary>
/// Compares <see cref="NaValue{T}"/> values and defines the label for a missing value.
/// </summary>
public static class NaValue
{
    /// <summary>The label rendered for NA values by <see cref="NaValue{T}.ToString()"/> and by the numeric types that can be NA.</summary>
    public const string NaValueLabel = "NA";

    /// <summary>Returns <see langword="true"/> when <paramref name="n1"/> has a value equal to <paramref name="n2"/>.</summary>
    public static bool Equals<T>(NaValue<T> n1, T? n2)
        where T : IEquatable<T>, IComparable<T>, ISpanParsable<T>
    {
        return n1.HasValue && n2 is not null && n2.Equals(n1.Value);
    }

    /// <summary>Returns <see langword="true"/> only when both values are non-NA and equal.</summary>
    public static bool EqualAndNotNa<T>(NaValue<T> n1, NaValue<T> n2)
        where T : IEquatable<T>, IComparable<T>, ISpanParsable<T>
    {
        return n2.HasValue && n1.HasValue && n2.Value.Equals(n1.Value);
    }

    /// <summary>
    /// Compares two values. NA sorts before all other values and equals only itself.
    /// </summary>
    public static int Compare<T>(NaValue<T> n1, NaValue<T> n2)
        where T : IEquatable<T>, IComparable<T>, ISpanParsable<T>
    {
        if (!n1.HasValue)
        {
            return n2.HasValue ? -1 : 0;
        }

        if (!n2.HasValue)
        {
            return 1;
        }

        return n1.Value.CompareTo(n2.Value);
    }
}
