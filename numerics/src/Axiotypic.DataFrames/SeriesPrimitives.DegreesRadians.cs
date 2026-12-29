// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise conversion from degrees to radians.</summary>
    public static Series<T> DegreesToRadians<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, PinnedPrimitives.DegreesToRadians);
    }

    /// <summary>Element-wise conversion from radians to degrees.</summary>
    public static Series<T> RadiansToDegrees<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, PinnedPrimitives.RadiansToDegrees);
    }
}
