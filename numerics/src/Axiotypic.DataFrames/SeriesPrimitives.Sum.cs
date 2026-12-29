// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Computes the sum of the elements using the <see cref="IAdditionOperators{TSelf, TOther, TResult}"/>
    /// implementation of <typeparamref name="T"/>.
    /// </summary>
    /// <param name="series">The series to sum.</param>
    /// <returns>The sum of the elements, zero if <paramref name="series"/> is empty, or NaN if any element
    /// is <see cref="IFloatingPointIeee754{TSelf}.NaN"/>.</returns>
    /// <remarks>
    /// <para>Addition is unchecked and may overflow. Use <c>SumChecked</c> to detect overflow. A sum of
    /// <see cref="NaInt{T}"/> integers wraps too, and throws only if the total is the value that stands for NA. A sum of
    /// <see cref="DateTime64"/> values, with or without NA, checks each addition.</para>
    /// <para>The call goes to <see cref="TensorPrimitives"/>, which may use instructions specific to the
    /// current architecture, so floating-point results may differ between machines. If a sum of <see cref="Half"/>,
    /// <see cref="float"/> or <see cref="double"/> values overflows, with or without NA, it retries at a smaller
    /// scale. This can round the smallest values to zero.</para>
    /// <para>This member exists so that <c>series.Sum()</c> does not bind to LINQ, which enumerates the
    /// series and checks integer overflow.</para>
    /// </remarks>
    /// <exception cref="OverflowException">The total of <see cref="NaInt{T}"/> integers equals
    /// <see cref="NaInt{T}.Sentinel"/>, or a running total of <see cref="DateTime64"/> values is one that the element
    /// type cannot hold.</exception>
    public static T Sum<T>(this IReadOnlySeries<T> series)
        where T : IEquatable<T>, IAdditionOperators<T, T, T>, IAdditiveIdentity<T, T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return ElementwiseKernels.Sum(series.AsReadOnlySpan());
    }

    /// <summary>Returns the overflow-checked sum of all elements.</summary>
    public static TResult SumChecked<T, TResult>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Reduction.SumChecked<T, TResult>(series.AsReadOnlySpan());
    }

    /// <summary>Returns the overflow-checked sum of all elements.</summary>
    public static T SumChecked<T>(this IReadOnlySeries<T> series)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Reduction.SumChecked<T, T>(series.AsReadOnlySpan());
    }

    /// <summary>
    /// Returns the sum of all floating-point elements, accumulated in <typeparamref name="TResult"/> with the
    /// selected compensation method.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The compensation method is unknown.</exception>
    public static TResult SumChecked<T, TResult>(
        this IReadOnlySeries<T> series,
        SummationCompensation summation = SummationCompensation.None)
        where T : struct, IFloatingPointIeee754<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        ArgumentNullException.ThrowIfNull(series);
        return Reduction.SumChecked<T, TResult>(series.AsReadOnlySpan(), summation);
    }
}
