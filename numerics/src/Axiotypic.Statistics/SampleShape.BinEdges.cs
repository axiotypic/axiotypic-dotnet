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
    private const int MaxBins = 1_000;

    // Far enough below 2^52 for a double to hold every half up to the last edge.
    private const double MaxWholeNumber = 1L << 51;

    /// <summary>Chooses the edges of the bins of a histogram from the sample.</summary>
    /// <remarks>
    /// <para>
    /// The edges are finite and in ascending order without repeats, and every value lies from the first to the last. Each
    /// bin includes its left edge, and only the last includes its right edge. There are at most 1,000 bins.
    /// </para>
    /// <para>
    /// <b>Whole numbers.</b> If every value is whole, whatever its type, each bin is one wide and has a whole number in its
    /// middle. For 2, 3 and 5 the edges are 1.5, 2.5, 3.5, 4.5 and 5.5. If that needs more than 1,000 bins, the rule below
    /// sets how many bins to use at most. Their width is then a larger whole number, and the edges still end in a half.
    /// This does not apply to values of 2⁵¹ or more, or -2⁵¹ or less.
    /// </para>
    /// <para>
    /// <b>Other values.</b> The bins divide the distance from the smallest value to the largest into equal parts. Their
    /// number is the larger of these two, rounded up. It is the rule that NumPy 2.5 uses for <c>bins="auto"</c>, which has
    /// no limit of 1,000. If a <see cref="double"/> can round values of the sample's type, as it does some decimals, the
    /// first and last edges can lie just beyond the smallest and largest values.
    /// </para>
    /// <list type="bullet">
    /// <item><description>Sturges: <c>log₂(n) + 1</c>, for <c>n</c> values.</description></item>
    /// <item><description><see href="https://doi.org/10.1007/BF01025868">Freedman and Diaconis (1981)</see>: the number of
    /// bins that are <c>2 × IQR / ∛n</c> wide, but at most <c>2√n</c>. IQR is the
    /// <see cref="InterquartileRange{T}(ReadOnlySpan{T}, QuantileMethod)"/> with the default method. If it is zero, the
    /// number is <c>2√n</c>.</description></item>
    /// </list>
    /// <para>
    /// If all the values are the same, there is one bin with the value in its middle. It is one wide, or as narrow as a
    /// <see cref="double"/> allows if the value is too large for that. A few extreme values can leave most of the others in
    /// one bin. In that case, choose the edges yourself.
    /// </para>
    /// </remarks>
    /// <param name="sample">The values, in any order.</param>
    /// <returns>One more edge than there are bins.</returns>
    /// <exception cref="EmptySequenceException">The sample is empty.</exception>
    /// <exception cref="NumericsArgumentException">A value is missing, infinite or too large for a
    /// <see cref="double"/>.</exception>
    public static double[] BinEdges<T>(ReadOnlySpan<T> sample)
        where T : struct, INumberBase<T>
    {
        EmptySequenceException.ThrowIfEmpty(sample);
        using var buffer = new PooledBuffer<double>(sample.Length);
        var values = buffer.Values;

        if (!Stats.TryConvert(sample, values, out _) || !TensorPrimitives.IsFiniteAll<double>(values))
        {
            throw new NumericsArgumentException("Bins need values that are present and finite.", nameof(sample));
        }

        var minimum = TensorPrimitives.Min<double>(values);
        var maximum = TensorPrimitives.Max<double>(values);
        if (minimum > -MaxWholeNumber && maximum < MaxWholeNumber && AreWhole(sample))
        {
            return WholeNumberEdges(values, minimum, maximum);
        }

        if (minimum == maximum)
        {
            return SingleBin(minimum);
        }

        // Compare the original and converted values before selecting quartiles reorders the buffer.
        var (lower, upper) = NumericsNumberHelper.ConvertsExactlyToDouble<T>()
            ? (minimum, maximum)
            : HoldRoundedValues(sample, values, minimum, maximum);
        return EqualEdges(lower, upper, CountBins(values, minimum, maximum));
    }

    /// <summary>Chooses the edges of the bins of a histogram from a rank-one sample.</summary>
    /// <inheritdoc cref="BinEdges{T}(ReadOnlySpan{T})"/>
    [OverloadResolutionPriority(-1)]
    public static double[] BinEdges<T>(ReadOnlyTensorSpan<T> sample)
        where T : struct, INumberBase<T>
    {
        using var values = new TensorSample<T>(sample);
        return BinEdges(values.Values);
    }

    /// <inheritdoc cref="BinEdges{T}(ReadOnlySpan{T})"/>
    public static double[] BinEdges<T>(IReadOnlySeries<T> sample)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return BinEdges(sample.AsReadOnlySpan());
    }

    private static bool AreWhole<T>(ReadOnlySpan<T> sample)
        where T : struct, INumberBase<T>
    {
        foreach (var value in sample)
        {
            if (!T.IsInteger(value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Moves each end out to the next <see cref="double"/>, unless every value that rounds to it is certain not to lie
    /// beyond it.
    /// </summary>
    /// <param name="sample">The values before their conversion.</param>
    /// <param name="values">The converted values, in the same order.</param>
    /// <param name="minimum">The smallest converted value.</param>
    /// <param name="maximum">The largest converted value, which is not the same.</param>
    private static (double Minimum, double Maximum) HoldRoundedValues<T>(
        ReadOnlySpan<T> sample, ReadOnlySpan<double> values, double minimum, double maximum)
        where T : struct, INumberBase<T>
    {
        var isBelow = !NumericsNumberHelper.FitsDecimal128<T>();
        var isAbove = isBelow;

        if (NumericsNumberHelper.FitsDecimal128<T>())
        {
            // An end can round to the 34 digits of a Decimal128. That can make it equal to a value, but cannot swap them.
            var (lower, upper) = ((Decimal128)minimum, (Decimal128)maximum);
            var isLowerExact = NumericsNumberHelper.IsExactInDecimal128(minimum);
            var isUpperExact = NumericsNumberHelper.IsExactInDecimal128(maximum);

            for (var i = 0; i < sample.Length; i++)
            {
                if (values[i] == minimum)
                {
                    var order = NumericsNumberHelper.ConvertToDecimal128(sample[i]).CompareTo(lower);
                    isBelow |= order < 0 || (order == 0 && !isLowerExact);
                }
                else if (values[i] == maximum)
                {
                    var order = NumericsNumberHelper.ConvertToDecimal128(sample[i]).CompareTo(upper);
                    isAbove |= order > 0 || (order == 0 && !isUpperExact);
                }
            }
        }

        return (
            isBelow ? Math.Max(Math.BitDecrement(minimum), double.MinValue) : minimum,
            isAbove ? Math.Min(Math.BitIncrement(maximum), double.MaxValue) : maximum);
    }

    private static double[] WholeNumberEdges(Span<double> values, double minimum, double maximum)
    {
        var count = maximum - minimum + 1.0;
        var width = count <= MaxBins ? 1.0 : Math.Ceiling(count / CountBins(values, minimum, maximum));
        var edges = new double[(int)Math.Ceiling(count / width) + 1];

        for (var i = 0; i < edges.Length; i++)
        {
            edges[i] = minimum - 0.5 + (i * width);
        }

        return edges;
    }

    private static double[] SingleBin(double value)
    {
        var lower = Math.Min(value - 0.5, Math.BitDecrement(value));
        var upper = Math.Max(value + 0.5, Math.BitIncrement(value));
        return [Math.Max(lower, double.MinValue), Math.Min(upper, double.MaxValue)];
    }

    private static double[] EqualEdges(double minimum, double maximum, int bins)
    {
        var edges = new double[bins + 1];
        edges[0] = minimum;
        var last = 0;

        for (var i = 1; i < bins; i++)
        {
            // If the values are only a few units in the last place apart, two edges can round to the same number.
            var edge = Reduction.WeightedMean(minimum, maximum, (double)i / bins);
            if (edge > edges[last] && edge < maximum)
            {
                edges[++last] = edge;
            }
        }

        edges[++last] = maximum;
        return edges[..(last + 1)];
    }

    /// <summary>Gets the number of bins for values that are not all the same.</summary>
    private static int CountBins(Span<double> values, double minimum, double maximum)
    {
        // The logarithm to base two, rounded up, is a count of bits.
        var sturges = 1 + (32 - BitOperations.LeadingZeroCount((uint)values.Length - 1));

        // The distance between two finite values can be too large for a double. A quarter of it is not.
        var scale = double.IsFinite(maximum - minimum) ? 1.0 : 0.25;
        var range = (maximum * scale) - (minimum * scale);
        var middle = Stats.InterquartileRange(values, QuantileMethod.Linear, scale);

        // The first is infinite if the interquartile range is zero, and the second then applies.
        var freedmanDiaconis = Math.Min(range / middle * Math.Cbrt(values.Length) / 2.0, 2.0 * Math.Sqrt(values.Length));
        return (int)Math.Clamp(Math.Ceiling(freedmanDiaconis), sturges, MaxBins);
    }
}
