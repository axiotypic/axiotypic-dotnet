// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class SampleShape
{
    // One overload takes a span, one a tensor and one a series, and the attribute ranks the first two.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>
    /// Gets the positions of dots that each stand for an equal share of the sample, in ascending order.
    /// </summary>
    /// <remarks>
    /// <para>
    /// With 20 dots, each stands for 5% of the sample. If 3 of them lie above a limit, about 15% of the values do. So a
    /// reader can count dots rather than judge an area. See
    /// <see href="https://doi.org/10.1145/2858036.2858558">Kay et al. (2016)</see>.
    /// </para>
    /// <para>
    /// Dot <c>i</c> of <c>n</c>, counting from one, is the quantile at <c>(i - 1/2)/n</c>, the middle of its share. With
    /// the default method a dot can fall between two values. To put each dot on a value of the sample, such as a whole
    /// number, use <see cref="QuantileMethod.InvertedCdf"/>. If a value is missing, every position is NaN.
    /// </para>
    /// </remarks>
    /// <param name="sample">The values, in any order.</param>
    /// <param name="count">The number of dots, from 1 to <see cref="Array.MaxLength"/>.</param>
    /// <param name="method">How to estimate each quantile.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is outside its range, or
    /// <paramref name="method"/> is not a named method.</exception>
    public static double[] QuantileDots<T>(
        ReadOnlySpan<T> sample, int count, QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
    {
        EmptySequenceException.ThrowIfEmpty(sample);
        ValidateDots(count, method);

        var dots = new double[count];
        Stats.WriteQuantileDots(sample, dots, method);
        return dots;
    }

    /// <summary>Gets the positions of dots that each stand for an equal share of a rank-one sample.</summary>
    /// <inheritdoc cref="QuantileDots{T}(ReadOnlySpan{T}, int, QuantileMethod)"/>
    [OverloadResolutionPriority(-1)]
    public static double[] QuantileDots<T>(
        ReadOnlyTensorSpan<T> sample, int count, QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
    {
        ValidateDots(count, method);
        using var values = new TensorSample<T>(sample);
        return QuantileDots(values.Values, count, method);
    }

    /// <inheritdoc cref="QuantileDots{T}(ReadOnlySpan{T}, int, QuantileMethod)"/>
    public static double[] QuantileDots<T>(
        IReadOnlySeries<T> sample, int count, QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return QuantileDots(sample.AsReadOnlySpan(), count, method);
    }

#pragma warning restore RS0026

    private static void ValidateDots(int count, QuantileMethod method)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, Array.MaxLength);
        Stats.ValidateQuantileMethod(method);
    }
}
