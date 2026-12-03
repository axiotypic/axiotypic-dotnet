// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Element-wise <c>x &gt;= y</c> comparison.</summary>
    public static Series<bool> GreaterThanOrEqual<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        NumericsArgumentException.ThrowIfNot(x.Length == y.Length);
        var result = new bool[x.Length];
        _ = Tensor.GreaterThanOrEqual(x.AsReadOnlyTensorSpan(), y.AsReadOnlyTensorSpan(), new TensorSpan<bool>(result));
        return WrapTypeChange(result, x);
    }

    /// <summary>Element-wise <c>x &gt;= y</c> comparison.</summary>
    public static Series<bool> GreaterThanOrEqual<T>(this IReadOnlySeries<T> x, T y)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new bool[x.Length];
        _ = Tensor.GreaterThanOrEqual(x.AsReadOnlyTensorSpan(), y, new TensorSpan<bool>(result));
        return WrapTypeChange(result, x);
    }

    /// <summary>Element-wise <c>x &gt;= y</c> comparison.</summary>
    public static Series<bool> GreaterThanOrEqual<T>(this T x, IReadOnlySeries<T> y)
        where T : IComparisonOperators<T, T, bool>, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(y);
        var result = new bool[y.Length];
        _ = Tensor.GreaterThanOrEqual(x, y.AsReadOnlyTensorSpan(), new TensorSpan<bool>(result));
        return WrapTypeChange(result, y);
    }
}
