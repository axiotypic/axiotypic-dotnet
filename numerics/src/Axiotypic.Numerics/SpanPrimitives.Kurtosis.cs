// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the sample excess kurtosis of a sequence of at least four numbers. A normal distribution has an
    /// excess kurtosis of zero.
    /// </summary>
    /// <inheritdoc cref="Kurtosis{T, TResult}(ReadOnlySpan{T})"/>
    public static T Kurtosis<T>(ReadOnlySpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Kurtosis<T, T>(span);
    }

    /// <summary>
    /// Gets the sample excess kurtosis of a sequence of at least four numbers, computed in
    /// <typeparamref name="TResult"/>. A normal distribution has an excess kurtosis of zero.
    /// </summary>
    /// <remarks>
    /// This is <c>((n + 1)g + 6)(n - 1) / ((n - 2)(n - 3))</c>, where <c>g</c> is the population excess kurtosis. SciPy
    /// gives it for <c>bias=False</c>. The result is NaN if a value is missing or infinite, or if every value is the
    /// same. A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is
    /// computed in <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">There are fewer than four values.</exception>
    public static TResult Kurtosis<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        if (span.Length < 4)
        {
            NumericsArgumentException.Throw("Sample kurtosis needs at least four values.");
        }

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            return TResult.CreateChecked(Kurtosis<T, double>(span));
        }

        return AdjustKurtosis(PopulationKurtosis<T, TResult>(span), span.Length);
    }

    /// <summary>
    /// Gets the population excess kurtosis of a non-empty sequence of numbers. A normal distribution has an
    /// excess kurtosis of zero.
    /// </summary>
    /// <inheritdoc cref="PopulationKurtosis{T, TResult}(ReadOnlySpan{T})"/>
    public static T PopulationKurtosis<T>(ReadOnlySpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PopulationKurtosis<T, T>(span);
    }

    /// <summary>
    /// Gets the population excess kurtosis of a non-empty sequence of numbers, computed in
    /// <typeparamref name="TResult"/>. A normal distribution has an excess kurtosis of zero.
    /// </summary>
    /// <remarks>
    /// This is the mean fourth power of the deviations over the squared population variance, less three. It is SciPy's
    /// default. The result is NaN if a value is missing or infinite, or if every value is the same. A
    /// <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed in
    /// <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult PopulationKurtosis<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            return TResult.CreateChecked(PopulationKurtosis<T, double>(span));
        }

        return GetStandardizedMoments<T, TResult>(span).Kurtosis;
    }

    /// <summary>Gets the sample excess kurtosis from the population excess kurtosis of at least four values.</summary>
    private static TResult AdjustKurtosis<TResult>(TResult population, double n)
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        var divisor = (n - 2.0) * (n - 3.0);
        var slope = TResult.CreateChecked((n + 1.0) * (n - 1.0) / divisor);
        var offset = TResult.CreateChecked(6.0 * (n - 1.0) / divisor);
        return (slope * population) + offset;
    }
}
