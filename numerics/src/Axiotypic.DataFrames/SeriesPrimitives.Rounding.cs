// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise floor.</summary>
    public static Series<T> Floor<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        return Map(x, PinnedPrimitives.Floor);
    }

    /// <summary>Element-wise ceiling.</summary>
    public static Series<T> Ceiling<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        return Map(x, PinnedPrimitives.Ceiling);
    }

    /// <summary>Element-wise rounding to the nearest integer. A midpoint goes to the even neighbor.</summary>
    public static Series<T> Round<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        return Map(x, PinnedPrimitives.Round);
    }

    /// <summary>Element-wise truncation toward zero.</summary>
    public static Series<T> Truncate<T>(this IReadOnlySeries<T> x)
        where T : struct, IFloatingPoint<T>
    {
        return Map(x, PinnedPrimitives.Truncate);
    }
}
