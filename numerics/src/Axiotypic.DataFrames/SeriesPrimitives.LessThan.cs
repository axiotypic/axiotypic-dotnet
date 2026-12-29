// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise <c>x &lt; y</c> comparison.</summary>
    public static Series<bool> LessThan<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
    {
        return Compare<T, ComparisonKernels.LessThan>(x, y);
    }

    /// <summary>Element-wise <c>x &lt; y</c> comparison.</summary>
    public static Series<bool> LessThan<T>(this IReadOnlySeries<T> x, T y)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
    {
        return Compare<T, ComparisonKernels.LessThan>(x, y);
    }

    /// <summary>Element-wise <c>x &lt; y</c> comparison.</summary>
    public static Series<bool> LessThan<T>(this T x, IReadOnlySeries<T> y)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
    {
        return Compare<T, ComparisonKernels.LessThan, ComparisonKernels.GreaterThan>(x, y);
    }
}
