// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>Gets the sample skewness of a sequence of at least three numbers.</summary>
    /// <inheritdoc cref="Skewness{T, TResult}(ReadOnlySpan{T})"/>
    public static T Skewness<T>(ReadOnlySpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Skewness<T, T>(span);
    }

    /// <summary>
    /// Gets the sample skewness of a sequence of at least three numbers, computed in
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// This is the population skewness times <c>√(n(n - 1)) / (n - 2)</c>, the adjusted Fisher–Pearson coefficient.
    /// SciPy gives it for <c>bias=False</c>. The result is NaN if a value is missing or infinite, or if every value is
    /// the same. A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is
    /// computed in <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">There are fewer than three values.</exception>
    public static TResult Skewness<T, TResult>(ReadOnlySpan<T> span)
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
    public static T PopulationSkewness<T>(ReadOnlySpan<T> span)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PopulationSkewness<T, T>(span);
    }

    /// <summary>
    /// Gets the population skewness of a non-empty sequence of numbers, computed in
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// This is the mean cubed deviation over the cube of the population standard deviation, SciPy's default. The result
    /// is NaN if a value is missing or infinite, or if every value is the same. A <see cref="Half"/>,
    /// <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed in
    /// <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult PopulationSkewness<T, TResult>(ReadOnlySpan<T> span)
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
    private static TResult AdjustSkewness<TResult>(TResult population, double n)
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        return TResult.CreateChecked(Math.Sqrt(n * (n - 1.0)) / (n - 2.0)) * population;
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
}
