// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// The empirical distribution of a sample: for any number, the share of the values at or below it.
/// </summary>
/// <remarks>
/// <para>
/// The share is a step function. It is zero below the smallest value, rises at each point in <see cref="Points"/> to the
/// probability at the same position in <see cref="Probabilities"/>, and stays there until the next point. Equal values
/// make one point with one larger step.
/// </para>
/// <para>
/// The points are in double precision. A large integer or a decimal with many digits is rounded first, so values that
/// are very close for their size can become one point. An instance is immutable and keeps no reference to the sample.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using Axiotypic.Statistics;
///
/// double[] sample = [2, 3, 3, 9];
/// var distribution = EmpiricalDistribution.Create&lt;double&gt;(sample);
/// double share = distribution.CumulativeProbability(3); // 0.75, including both threes
/// </code>
/// </example>
public sealed class EmpiricalDistribution
{
    private readonly double[] _points;
    private readonly double[] _probabilities;

    private EmpiricalDistribution(double[] points, double[] probabilities)
    {
        _points = points;
        _probabilities = probabilities;
    }

    /// <summary>Gets the different values of the sample, in ascending order.</summary>
    public ReadOnlySpan<double> Points => _points;

    /// <summary>
    /// Gets the share of the sample at or below each point. The shares never decrease, and the last is exactly one.
    /// </summary>
    public ReadOnlySpan<double> Probabilities => _probabilities;

    /// <summary>Finds the distribution of a sample in which every value counts the same.</summary>
    /// <param name="sample">The values, in any order. They can be infinite.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="NumericsArgumentException">A value is missing.</exception>
    public static EmpiricalDistribution Create<T>(ReadOnlySpan<T> sample)
        where T : struct, INumberBase<T>
    {
        EmptySequenceException.ThrowIfEmpty(sample);
        using var buffer = new PooledBuffer<double>(sample.Length);
        var values = buffer.Values;
        Convert(sample, values);
        values.Sort();

        var points = new double[CountDistinct(values)];
        var probabilities = new double[points.Length];
        var last = 0;

        for (var i = 0; i < values.Length; i++)
        {
            if (IsLastOfTie(values, i))
            {
                points[last] = values[i];
                probabilities[last++] = (i + 1.0) / values.Length;
            }
        }

        return new EmpiricalDistribution(points, probabilities);
    }

    /// <summary>Finds the distribution of a rank-one sample in which every value counts the same.</summary>
    /// <inheritdoc cref="Create{T}(ReadOnlySpan{T})"/>
    [OverloadResolutionPriority(-1)]
    public static EmpiricalDistribution Create<T>(ReadOnlyTensorSpan<T> sample)
        where T : struct, INumberBase<T>
    {
        using var values = new TensorSample<T>(sample);
        return Create(values.Values);
    }

    /// <inheritdoc cref="Create{T}(ReadOnlySpan{T})"/>
    public static EmpiricalDistribution Create<T>(IReadOnlySeries<T> sample)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return Create(sample.AsReadOnlySpan());
    }

    /// <summary>Finds the distribution of a sample whose values have weights.</summary>
    /// <remarks>
    /// The share at a point is the sum of the weights of the values at or below it, divided by the sum of all the weights.
    /// So only the ratios between weights matter, and a whole-number weight counts a value that many times. A value with a
    /// weight of zero makes no point.
    /// </remarks>
    /// <param name="sample">The values, in any order. They can be infinite.</param>
    /// <param name="weights">The weight of the value at the same position. Each is finite and not negative, and at least
    /// one is more than zero.</param>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="NumericsArgumentException">A value is missing, the sample and the weights differ in length, or the
    /// weights do not meet these conditions.</exception>
    public static EmpiricalDistribution Create<T>(ReadOnlySpan<T> sample, ReadOnlySpan<double> weights)
        where T : struct, INumberBase<T>
    {
        EmptySequenceException.ThrowIfEmpty(sample);
        if (weights.Length != sample.Length)
        {
            throw new NumericsArgumentException("Give one weight for each value.", nameof(weights));
        }

        var largest = 0.0;
        foreach (var weight in weights)
        {
            // The pattern also refuses NaN.
            if (weight is not (>= 0.0 and < double.PositiveInfinity))
            {
                throw new NumericsArgumentException("A weight must be finite and not negative.", nameof(weights));
            }

            largest = Math.Max(largest, weight);
        }

        if (largest == 0.0)
        {
            throw new NumericsArgumentException("At least one weight must be more than zero.", nameof(weights));
        }

        using var buffer = new PooledBuffer<double>(sample.Length);
        using var weightBuffer = new PooledBuffer<double>(sample.Length);
        Convert(sample, buffer.Values);

        // Bring the largest weight near one, so that the sum cannot overflow. A power of two changes no digits.
        var exponent = -Math.ILogB(largest);
        var count = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            if (weights[i] > 0.0)
            {
                buffer.Values[count] = buffer.Values[i];
                weightBuffer.Values[count++] = Math.ScaleB(weights[i], exponent);
            }
        }

        var values = buffer.Values[..count];
        var ordered = weightBuffer.Values[..count];
        values.Sort(ordered);

        var points = new double[CountDistinct(values)];
        var probabilities = new double[points.Length];
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var last = 0;

        for (var i = 0; i < values.Length; i++)
        {
            sum.Add(ordered[i]);
            if (IsLastOfTie(values, i))
            {
                // The correction to the sum can round a later subtotal down when the weights between them are tiny.
                points[last] = values[i];
                probabilities[last] = last == 0 ? sum.GetSum() : Math.Max(sum.GetSum(), probabilities[last - 1]);
                last++;
            }
        }

        var total = probabilities[^1];
        foreach (ref var probability in probabilities.AsSpan())
        {
            probability /= total;
        }

        return new EmpiricalDistribution(points, probabilities);
    }

    /// <summary>Finds the distribution of a rank-one sample whose values have weights.</summary>
    /// <inheritdoc cref="Create{T}(ReadOnlySpan{T}, ReadOnlySpan{double})"/>
    [OverloadResolutionPriority(-1)]
    public static EmpiricalDistribution Create<T>(ReadOnlyTensorSpan<T> sample, ReadOnlyTensorSpan<double> weights)
        where T : struct, INumberBase<T>
    {
        TensorViews.ValidateWeights(sample, weights);
        using var values = new TensorSample<T>(sample);
        using var weightValues = new TensorSample<double>(weights);
        return Create(values.Values, weightValues.Values);
    }

    /// <inheritdoc cref="Create{T}(ReadOnlySpan{T}, ReadOnlySpan{double})"/>
    public static EmpiricalDistribution Create<T>(IReadOnlySeries<T> sample, IReadOnlySeries<double> weights)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        ArgumentNullException.ThrowIfNull(weights);
        return Create(sample.AsReadOnlySpan(), weights.AsReadOnlySpan());
    }

    /// <summary>Gets the share of the sample at or below <paramref name="x"/>, or NaN if it is NaN.</summary>
    public double CumulativeProbability(double x)
    {
        if (double.IsNaN(x))
        {
            return double.NaN;
        }

        var index = _points.AsSpan().BinarySearch(x);
        if (index < 0)
        {
            // The last point below x.
            index = ~index - 1;
        }

        return index < 0 ? 0.0 : _probabilities[index];
    }

    private static void Convert<T>(ReadOnlySpan<T> sample, Span<double> values)
        where T : struct, INumberBase<T>
    {
        for (var i = 0; i < sample.Length; i++)
        {
            var value = NumericsNumberHelper.ConvertInputChecked<T, double>(sample[i]);
            if (double.IsNaN(value))
            {
                throw new NumericsArgumentException("The sample has a missing value.", nameof(sample));
            }

            // Adding zero turns negative zero into zero, so the point of a tie between them does not depend on the order.
            values[i] = value + 0.0;
        }
    }

    private static int CountDistinct(ReadOnlySpan<double> sorted)
    {
        var count = 0;
        for (var i = 0; i < sorted.Length; i++)
        {
            count += IsLastOfTie(sorted, i) ? 1 : 0;
        }

        return count;
    }

    private static bool IsLastOfTie(ReadOnlySpan<double> sorted, int index)
    {
        return index == sorted.Length - 1 || sorted[index] != sorted[index + 1];
    }
}
