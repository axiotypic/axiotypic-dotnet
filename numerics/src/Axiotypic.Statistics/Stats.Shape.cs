// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>Gets the sample skewness of a sequence of at least three numbers.</summary>
    /// <inheritdoc cref="Skewness{T, TResult}(ReadOnlySpan{T})"/>
    public static T Skewness<T>(this ReadOnlySpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Skewness<T, T>(span);
    }

    /// <summary>
    /// Gets the sample skewness of a sequence of at least three numbers, computed in
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// Skewness measures asymmetry. Large deviations above the mean contribute positively and those below it
    /// negatively. A long right tail tends to give positive skewness. Zero skewness alone does not establish symmetry.
    /// This is the population skewness times <c>√(n(n - 1)) / (n - 2)</c>, the adjusted Fisher–Pearson coefficient.
    /// SciPy gives it for <c>bias=False</c>. The result is NaN if a value is missing or infinite, or if every value is
    /// the same. A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is
    /// computed in <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">There are fewer than three values.</exception>
    public static TResult Skewness<T, TResult>(this ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        if (span.Length < 3)
        {
            NumericsArgumentException.Throw("Sample skewness needs at least three values.");
        }

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            return TResult.CreateChecked(Skewness<T, double>(span));
        }

        return AdjustSkewness(PopulationSkewness<T, TResult>(span), span.Length);
    }

    /// <summary>Gets the population skewness of a non-empty sequence of numbers.</summary>
    /// <inheritdoc cref="PopulationSkewness{T, TResult}(ReadOnlySpan{T})"/>
    public static T PopulationSkewness<T>(this ReadOnlySpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PopulationSkewness<T, T>(span);
    }

    /// <summary>
    /// Gets the population skewness of a non-empty sequence of numbers, computed in
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// Skewness measures asymmetry. Large deviations above the mean contribute positively and those below it
    /// negatively. A long right tail tends to give positive skewness. Zero skewness alone does not establish symmetry.
    /// This is the mean cubed deviation over the cube of the population standard deviation, SciPy's default. The result
    /// is NaN if a value is missing or infinite, or if every value is the same. A <see cref="Half"/>,
    /// <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed in
    /// <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult PopulationSkewness<T, TResult>(this ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            return TResult.CreateChecked(PopulationSkewness<T, double>(span));
        }

        return GetStandardizedMoments<T, TResult>(span).Skewness;
    }

    /// <summary>Gets the sample skewness from the population skewness of at least three values.</summary>
    private static TResult AdjustSkewness<TResult>(TResult population, int count)
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        var n = TResult.CreateChecked(count);
        return TResult.Sqrt(n * (n - TResult.One)) / (n - TResult.CreateChecked(2)) * population;
    }

    /// <summary>
    /// Gets the population skewness and the population excess kurtosis. Both are NaN if every value is the same.
    /// </summary>
    private static (TResult Skewness, TResult Kurtosis) GetStandardizedMoments<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        var center = new SampleCenter<T, TResult>(span);

        if (center.IsConstant)
        {
            return (TResult.NaN, TResult.NaN);
        }

        var squares = TResult.Zero;
        var cubes = TResult.Zero;
        var fourths = TResult.Zero;

        foreach (var item in span)
        {
            var deviation = center.GetDeviation(item);
            var square = deviation * deviation;
            squares += square;
            cubes += square * deviation;
            fourths += square * square;
        }

        var count = TResult.CreateChecked(span.Length);
        var variance = squares / count;
        return (
            cubes / count / (variance * TResult.Sqrt(variance)),
            (fourths / count / (variance * variance)) - TResult.CreateChecked(3));
    }

    /// <summary>
    /// Gets the sample excess kurtosis of a sequence of at least four numbers. A normal distribution has an
    /// excess kurtosis of zero.
    /// </summary>
    /// <inheritdoc cref="Kurtosis{T, TResult}(ReadOnlySpan{T})"/>
    public static T Kurtosis<T>(this ReadOnlySpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Kurtosis<T, T>(span);
    }

    /// <summary>
    /// Gets the sample excess kurtosis of a sequence of at least four numbers, computed in
    /// <typeparamref name="TResult"/>. A normal distribution has an excess kurtosis of zero.
    /// </summary>
    /// <remarks>
    /// Kurtosis gives extra weight to observations far from the mean by raising standardized deviations to the fourth
    /// power. Subtracting three sets the normal distribution's excess kurtosis to zero. A single extreme observation
    /// can change the estimate substantially.
    /// This is <c>((n + 1)g + 6)(n - 1) / ((n - 2)(n - 3))</c>, where <c>g</c> is the population excess kurtosis. SciPy
    /// gives it for <c>bias=False</c>. The result is NaN if a value is missing or infinite, or if every value is the
    /// same. A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is
    /// computed in <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">There are fewer than four values.</exception>
    public static TResult Kurtosis<T, TResult>(this ReadOnlySpan<T> span)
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
    public static T PopulationKurtosis<T>(this ReadOnlySpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PopulationKurtosis<T, T>(span);
    }

    /// <summary>
    /// Gets the population excess kurtosis of a non-empty sequence of numbers, computed in
    /// <typeparamref name="TResult"/>. A normal distribution has an excess kurtosis of zero.
    /// </summary>
    /// <remarks>
    /// Kurtosis gives extra weight to observations far from the mean by raising standardized deviations to the fourth
    /// power. Subtracting three sets the normal distribution's excess kurtosis to zero. A single extreme observation
    /// can change the estimate substantially.
    /// This is the mean fourth power of the deviations over the squared population variance, less three. It is SciPy's
    /// default. The result is NaN if a value is missing or infinite, or if every value is the same. A
    /// <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed in
    /// <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult PopulationKurtosis<T, TResult>(this ReadOnlySpan<T> span)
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
    private static TResult AdjustKurtosis<TResult>(TResult population, int count)
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        var n = TResult.CreateChecked(count);
        var divisor = (n - TResult.CreateChecked(2)) * (n - TResult.CreateChecked(3));
        var slope = (n + TResult.One) * (n - TResult.One) / divisor;
        var offset = TResult.CreateChecked(6) * (n - TResult.One) / divisor;
        return (slope * population) + offset;
    }
}
