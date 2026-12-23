// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise hyperbolic sine.</summary>
    public static Series<T> Sinh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        // TensorPrimitives subtracts 1 from an exponential, which loses every significant bit near zero.
        return MapEach(x, T.Sinh);
    }

    /// <summary>Element-wise hyperbolic cosine.</summary>
    public static Series<T> Cosh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        // TensorPrimitives rounds the exponent before it takes the exponential, which loses three digits near 700.
        return MapEach(x, T.Cosh);
    }

    /// <summary>Element-wise hyperbolic tangent.</summary>
    public static Series<T> Tanh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        // As for Sinh.
        return MapEach(x, T.Tanh);
    }

    /// <summary>Element-wise inverse hyperbolic sine.</summary>
    public static Series<T> Asinh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        return Map(x, TensorPrimitives.Asinh);
    }

    /// <summary>Element-wise inverse hyperbolic cosine.</summary>
    public static Series<T> Acosh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        return Map(x, TensorPrimitives.Acosh);
    }

    /// <summary>Element-wise inverse hyperbolic tangent.</summary>
    public static Series<T> Atanh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        return Map(x, TensorPrimitives.Atanh);
    }
}
