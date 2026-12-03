// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise hyperbolic sine.</summary>
    public static Series<T> Sinh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Sinh(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise hyperbolic cosine.</summary>
    public static Series<T> Cosh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Cosh(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise hyperbolic tangent.</summary>
    public static Series<T> Tanh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Tanh(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise inverse hyperbolic sine.</summary>
    public static Series<T> Asinh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Asinh(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise inverse hyperbolic cosine.</summary>
    public static Series<T> Acosh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Acosh(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise inverse hyperbolic tangent.</summary>
    public static Series<T> Atanh<T>(this IReadOnlySeries<T> x)
        where T : struct, IHyperbolicFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Atanh(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }
}
