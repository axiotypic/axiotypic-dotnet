// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise sine.</summary>
    public static Series<T> Sin<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Sin(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise cosine.</summary>
    public static Series<T> Cos<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Cos(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise tangent.</summary>
    public static Series<T> Tan<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Tan(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise inverse sine.</summary>
    public static Series<T> Asin<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Asin(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise inverse cosine.</summary>
    public static Series<T> Acos<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Acos(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }

    /// <summary>Element-wise inverse tangent.</summary>
    public static Series<T> Atan<T>(this IReadOnlySeries<T> x)
        where T : struct, ITrigonometricFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];
        TensorPrimitives.Atan(x.AsReadOnlySpan(), result);
        return WrapUnary(result, x);
    }
}
