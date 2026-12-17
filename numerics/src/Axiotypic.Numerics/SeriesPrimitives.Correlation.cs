// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Gets the Pearson correlation of two series of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.PearsonCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T PearsonCorrelation<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PearsonCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the Pearson correlation of two series of the same length, with at least two pairs, as a
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.PearsonCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static TResult PearsonCorrelation<TX, TY, TResult>(this IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return SpanPrimitives.PearsonCorrelation<TX, TY, TResult>(x.AsReadOnlySpan(), y.AsReadOnlySpan());
    }

    /// <summary>
    /// Gets the Spearman rank correlation of two series of the same length, with at least two pairs.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.SpearmanCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static T SpearmanCorrelation<T>(this IReadOnlySeries<T> x, IReadOnlySeries<T> y)
        where T : struct, IFloatingPointIeee754<T>
    {
        return SpearmanCorrelation<T, T, T>(x, y);
    }

    /// <summary>
    /// Gets the Spearman rank correlation of two series of the same length, with at least two pairs, as a
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <inheritdoc cref="SpanPrimitives.SpearmanCorrelation{TX, TY, TResult}(ReadOnlySpan{TX}, ReadOnlySpan{TY})"/>
    public static TResult SpearmanCorrelation<TX, TY, TResult>(this IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
        where TX : struct, INumber<TX>
        where TY : struct, INumber<TY>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return SpanPrimitives.SpearmanCorrelation<TX, TY, TResult>(x.AsReadOnlySpan(), y.AsReadOnlySpan());
    }
}
