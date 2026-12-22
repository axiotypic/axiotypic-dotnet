// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise sine.</summary>
    public static Series<T> Sin<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, TensorPrimitives.Sin);
    }

    /// <summary>Element-wise cosine.</summary>
    public static Series<T> Cos<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, TensorPrimitives.Cos);
    }

    /// <summary>Element-wise tangent.</summary>
    public static Series<T> Tan<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, TensorPrimitives.Tan);
    }

    /// <summary>Element-wise inverse sine.</summary>
    public static Series<T> Asin<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, TensorPrimitives.Asin);
    }

    /// <summary>Element-wise inverse cosine.</summary>
    public static Series<T> Acos<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, TensorPrimitives.Acos);
    }

    /// <summary>Element-wise inverse tangent.</summary>
    public static Series<T> Atan<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        return Map(x, TensorPrimitives.Atan);
    }
}
