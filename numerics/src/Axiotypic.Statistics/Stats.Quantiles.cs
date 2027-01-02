// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>
    /// Gets the quantile of a non-empty sequence at <paramref name="probability"/>. With the default
    /// method, a probability of 0.5 gives the median.
    /// </summary>
    /// <inheritdoc cref="Quantile{T, TResult}(ReadOnlySpan{T}, double, QuantileMethod)"/>
    public static T Quantile<T>(
        this ReadOnlySpan<T> span,
        double probability,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Quantile<T, T>(span, probability, method);
    }

    /// <summary>
    /// Gets the quantile of a non-empty sequence at <paramref name="probability"/>, computed in
    /// <typeparamref name="TResult"/>. With the default method, a probability of 0.5 gives the median.
    /// </summary>
    /// <remarks>
    /// A quantile describes a position in the sorted data. For example, 0.25 requests the 25th percentile. The default
    /// <see cref="QuantileMethod.Linear"/> moves that fraction of the way from the first to the last position,
    /// interpolating between neighboring values when needed. Probabilities 0 and 1 select the minimum and maximum.
    /// Reorders a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>, without sorting all of it. If a value
    /// is missing, the result is NaN. A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or
    /// <see cref="Decimal32"/> result is computed in <see cref="double"/> and converted. When interpolation in
    /// <see cref="double"/> crosses zero between two integers or decimals, the calculation keeps the original
    /// values so that rounding them first cannot hide a small result.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The probability is NaN or outside 0 to 1, or the method is
    /// not a named method.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] values = [10, 20, 30, 40];
    /// double lower = values.Quantile(0.25); // 17.5, three quarters of the way from 10 to 20
    /// double observed = values.Quantile(0.25, QuantileMethod.InvertedCdf); // 10
    /// </code>
    /// </example>
    public static TResult Quantile<T, TResult>(
        this ReadOnlySpan<T> span,
        double probability,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        ValidateProbability(probability, nameof(probability));
        ValidateQuantileMethod(method);

        var result = default(TResult);
        WriteQuantiles(span, new ReadOnlySpan<double>(in probability), new Span<TResult>(ref result), method);
        return result;
    }

    /// <summary>
    /// Writes cut points at equally spaced probabilities to <paramref name="destination"/>. A buffer of length three
    /// receives the quartiles at 0.25, 0.5 and 0.75.
    /// </summary>
    /// <inheritdoc cref="WriteCutPoints{T, TResult}(ReadOnlySpan{T}, Span{TResult}, QuantileMethod)"/>
    [OverloadResolutionPriority(1)] // The form with a result type fits the same arguments.
    public static void WriteCutPoints<T>(
        this ReadOnlySpan<T> span,
        Span<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, destination, method);
    }

    /// <summary>
    /// Writes cut points of type <typeparamref name="TResult"/> at equally spaced probabilities to
    /// <paramref name="destination"/>. A buffer of length three receives the quartiles at 0.25, 0.5 and 0.75.
    /// </summary>
    /// <remarks>
    /// The destination sets the number of cut points. To ask for the quantiles at your own probabilities, call
    /// <see cref="Quantiles{T, TResult}(ReadOnlySpan{T}, ReadOnlySpan{double}, Span{TResult}, QuantileMethod)"/>.
    /// The probabilities divide the range from 0 to 1 into equal steps. Repeated values can give identical cut points,
    /// so the resulting groups can have different counts.
    /// Reorders a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>.
    /// The destination may overlap the input. If a value is missing, every cut point is NaN.
    /// A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed
    /// in <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="ArgumentException">The destination is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method is not a named method.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] values = [0, 10, 20, 30];
    /// var cuts = new double[2];
    /// values.WriteCutPoints(cuts); // 10 and 20, at probabilities 1/3 and 2/3
    /// </code>
    /// </example>
    public static void WriteCutPoints<T, TResult>(
        this ReadOnlySpan<T> span,
        Span<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        Quantiles<T, TResult>(span, destination, method);
    }

    /// <summary>
    /// Writes quantiles at equally spaced probabilities to <paramref name="destination"/>. A buffer of length three
    /// receives the quartiles at 0.25, 0.5 and 0.75.
    /// </summary>
    /// <inheritdoc cref="Quantiles{T, TResult}(ReadOnlySpan{T}, Span{TResult}, QuantileMethod)"/>
    [OverloadResolutionPriority(1)] // The form with a result type fits the same arguments.
    public static void Quantiles<T>(
        this ReadOnlySpan<T> span,
        Span<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, destination, method);
    }

    /// <summary>
    /// Writes quantiles of type <typeparamref name="TResult"/> at equally spaced probabilities to
    /// <paramref name="destination"/>. A buffer of length three receives the quartiles at 0.25, 0.5 and 0.75.
    /// </summary>
    /// <remarks>
    /// This form overwrites its second argument, even if that holds probabilities. Prefer
    /// <see cref="WriteCutPoints{T, TResult}(ReadOnlySpan{T}, Span{TResult}, QuantileMethod)"/>, which does the same and
    /// says so in its name.
    /// The probabilities divide the range from 0 to 1 into equal steps. Repeated values can give identical cut points,
    /// so the resulting groups can have different counts.
    /// Reorders a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>.
    /// The destination may overlap the input. If a value is missing, every cut point is NaN.
    /// A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed
    /// in <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="ArgumentException">The destination is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The method is not a named method.</exception>
    public static void Quantiles<T, TResult>(
        this ReadOnlySpan<T> span,
        Span<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        ValidateQuantileMethod(method);

        if (destination.IsEmpty)
        {
            throw new ArgumentException("The destination must hold at least one cut point.", nameof(destination));
        }

        WriteQuantiles(span, [], destination, method);
    }

    /// <summary>
    /// Writes the quantile of a non-empty sequence at each of <paramref name="probabilities"/> to the same
    /// position in <paramref name="destination"/>.
    /// </summary>
    /// <inheritdoc cref="Quantiles{T, TResult}(ReadOnlySpan{T}, ReadOnlySpan{double}, Span{TResult}, QuantileMethod)"/>
    [OverloadResolutionPriority(1)] // The form with a result type fits the same arguments.
    public static void Quantiles<T>(
        this ReadOnlySpan<T> span,
        ReadOnlySpan<double> probabilities,
        Span<T> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, IFloatingPointIeee754<T>
    {
        Quantiles<T, T>(span, probabilities, destination, method);
    }

    /// <summary>
    /// Writes the quantile of a non-empty sequence at each of <paramref name="probabilities"/> to the same
    /// position in <paramref name="destination"/>, computed in <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// Reorders a copy in a buffer rented from <see cref="ArrayPool{T}.Shared"/>. The destination may overlap
    /// the input or the probabilities. If a value is missing, every result is NaN.
    /// A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed
    /// in <see cref="double"/> and converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="NumericsArgumentException">The destination and the probabilities differ in
    /// length.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A probability is NaN or outside 0 to 1, or the method is
    /// not a named method.</exception>
    public static void Quantiles<T, TResult>(
        this ReadOnlySpan<T> span,
        ReadOnlySpan<double> probabilities,
        Span<TResult> destination,
        QuantileMethod method = QuantileMethod.Linear)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        ValidateQuantileMethod(method);

        if (probabilities.Length != destination.Length)
        {
            NumericsArgumentException.Throw("The destination must be as long as the probabilities.");
        }

        foreach (var probability in probabilities)
        {
            ValidateProbability(probability, nameof(probabilities));
        }

        if (SpanViews.OverlapsAtOffset(probabilities, destination))
        {
            // A shifted write can change a probability still to be read. Selection needs them in ascending order.
            using var copy = new PooledBuffer<double>(probabilities.Length);
            probabilities.CopyTo(copy.Values);
            WriteQuantiles(span, copy.Values, destination, method);
        }
        else if (!destination.IsEmpty)
        {
            WriteQuantiles(span, probabilities, destination, method);
        }
    }

    /// <summary>
    /// Writes the quantile at each probability, or the cut points of equal intervals if there are no
    /// probabilities.
    /// </summary>
    private static void WriteQuantiles<T, TResult>(
        ReadOnlySpan<T> span,
        ReadOnlySpan<double> probabilities,
        Span<TResult> destination,
        QuantileMethod method)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        // In a narrow type the values, their difference and the weight can all round, which can carry a quantile
        // past the largest value.
        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            WriteQuantiles<T, double, TResult>(span, probabilities, destination, method);
        }
        else
        {
            WriteQuantiles<T, TResult, TResult>(span, probabilities, destination, method);
        }
    }

    /// <summary>Writes the quantile at the midpoint of each equal probability interval.</summary>
    internal static void WriteQuantileDots<T>(ReadOnlySpan<T> span, Span<double> destination, QuantileMethod method)
        where T : struct, INumberBase<T>
    {
        WriteQuantiles<T, double, double>(span, [], destination, method, dots: true);
    }

    /// <summary>Gets the scaled distance between quartiles, reordering a nonempty buffer without missing values.</summary>
    internal static double InterquartileRange(Span<double> values, QuantileMethod method, double scale = 1.0)
    {
        var first = Math.Clamp(QuantileIndex(values.Length, 1, 4, method), 0, values.Length - 1);
        var third = Math.Clamp(QuantileIndex(values.Length, 3, 4, method), 0, values.Length - 1);
        var placed = PlaceNeighbors(values, 0, first);
        PlaceNeighbors(values, placed, third);

        // Interpolate distances from a common neighbor. Rounding the two quartiles first can lose
        // the entire difference. Use zero if the offsets would overflow or the neighbor is infinite.
        var origin = values[placed];
        var largest = Math.Max(Math.Abs(values[(int)first] - origin), Math.Abs(values[(int)Math.Ceiling(third)] - origin));
        if (!double.IsFinite(largest))
        {
            origin = 0;
        }

        // A half-step can be smaller than the smallest double even when the whole distance fits.
        var factor = double.IsSubnormal(largest) ? 1L << 52 : 1.0;
        var upper = Offset(values, third, origin, factor);
        var lower = Offset(values, first, origin, factor);
        return ((upper * scale) - (lower * scale)) / factor;

        static double Offset(ReadOnlySpan<double> values, double index, double origin, double factor)
        {
            var lower = (int)index;
            var upper = (int)Math.Ceiling(index);
            return Reduction.WeightedMean((values[lower] - origin) * factor, (values[upper] - origin) * factor, index - lower);
        }
    }

    private static void WriteQuantiles<T, TWork, TResult>(
        ReadOnlySpan<T> span,
        ReadOnlySpan<double> probabilities,
        Span<TResult> destination,
        QuantileMethod method,
        bool dots = false)
        where T : struct, INumberBase<T>
        where TWork : struct, IFloatingPointIeee754<TWork>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        using var buffer = new PooledBuffer<TWork>(span.Length);
        var values = buffer.Values;

        if (!TryConvert(span, values, out var pair))
        {
            destination.Fill(TResult.NaN);
            return;
        }

        // A quantile needs only its two neighbors in place. That takes a few passes over the values, and a sort takes
        // about log2(n), so a sort is faster unless the quantiles are few for the length of the sample.
        var few = values.Length < 64 ? 1 : (BitOperations.Log2((uint)values.Length) - 1) / 2;
        var sort = destination.Length > few || !IsAscending(probabilities);
        var placed = 0;

        if (sort)
        {
            values.Sort();
        }

        // Dots use the middle of each of n intervals. Cuts separate n + 1 intervals.
        var first = dots ? 0.5 : 1.0;
        var intervals = dots ? (double)destination.Length : destination.Length + 1.0;
        for (var i = 0; i < destination.Length; i++)
        {
            // Keep the probability as a fraction so a point that falls on a value is exact.
            var index = probabilities.IsEmpty
                ? QuantileIndex(values.Length, i + first, intervals, method)
                : method == QuantileMethod.Linear
                    ? probabilities[i] * (values.Length - 1)
                    : QuantileIndex(values.Length, probabilities[i], 1.0, method);

            if (!sort)
            {
                placed = PlaceNeighbors(values, placed, index);
            }

            destination[i] = TResult.CreateChecked(InterpolateAt<T, TWork>(values, index, pair));
        }
    }

    private static bool IsAscending(ReadOnlySpan<double> probabilities)
    {
        for (var i = 1; i < probabilities.Length; i++)
        {
            if (probabilities[i] < probabilities[i - 1])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Puts the two neighbors of a quantile where a sort would. The quantiles must come in ascending order.
    /// </summary>
    /// <param name="values">The values, reordered by the call for each earlier quantile.</param>
    /// <param name="placed">The result of the call for the previous quantile, or zero for the first.</param>
    /// <param name="index">The position of the quantile, from <see cref="QuantileIndex"/>.</param>
    /// <returns>The position of the upper neighbor. No element after it is smaller.</returns>
    private static int PlaceNeighbors<T>(Span<T> values, int placed, double index)
        where T : struct, INumber<T>
    {
        var (lower, upper) = Neighbors(index, values.Length);

        // A lower neighbor before the placed element is that quantile's lower neighbor too, and is in place already.
        Selection.Place(values[placed..], Math.Max(lower - placed, 0), Math.Max(upper - placed, 0));
        return upper;
    }

    /// <summary>
    /// Writes the values in the result type, or returns <see langword="false"/> as soon as a missing value rules out
    /// every quantile.
    /// </summary>
    internal static bool TryConvert<T, TResult>(
        ReadOnlySpan<T> span, Span<TResult> destination, out (int Upper, T Negative, T Positive) pair)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        // Only one neighboring pair can straddle zero. Keep that pair before conversion rounds the values
        // and before a destination that overlaps the sample can overwrite them.
        var trackPair = typeof(TResult) == typeof(double) && NeedsOriginalPair<T>();
        pair = default;
        var negatives = 0;
        var negative = T.Zero;
        var positive = T.Zero;
        for (var i = 0; i < span.Length; i++)
        {
            var value = NumericsNumberHelper.ConvertInputChecked<T, TResult>(span[i]);
            if (TResult.IsNaN(value))
            {
                return false;
            }

            destination[i] = value;
            if (trackPair)
            {
                // A nonzero decimal can convert to zero. Count negative inputs to locate the pair after sorting.
                if (T.IsZero(span[i]))
                {
                    trackPair = false;
                }
                else if (T.IsNegative(span[i]))
                {
                    negative = negatives == 0 ? span[i] : T.MinMagnitude(negative, span[i]);
                    negatives++;
                }
                else
                {
                    positive = i == negatives ? span[i] : T.MinMagnitude(positive, span[i]);
                }
            }
        }

        if (trackPair && negatives > 0 && negatives < span.Length && T.IsFinite(negative) && T.IsFinite(positive))
        {
            // Small integers convert without rounding. A larger integer can round back to exactly 2^53.
            const double limit = 1L << 53;
            if (!ExactUnits<T>.IsIntegerType
                || double.CreateChecked(negative) <= -limit || double.CreateChecked(positive) >= limit)
            {
                pair = (negatives, negative, positive);
            }
        }

        return true;
    }

    /// <summary>
    /// Gets the position in a sorted sample of the quantile at the probability <c>numerator / denominator</c>.
    /// Between two whole numbers, the fraction is the weight of the upper value. A position can be outside the
    /// sample.
    /// </summary>
    internal static double QuantileIndex(double length, double numerator, double denominator, QuantileMethod method)
    {
        // The position is found in double, whatever the type of the interpolation.
        var share = numerator * length / denominator;

        switch (method)
        {
            case QuantileMethod.InvertedCdf:
                return Math.Ceiling(share) - 1.0;

            case QuantileMethod.AveragedInvertedCdf:
                var whole = Math.Floor(share);
                return share == whole ? whole - 0.5 : whole;

            case QuantileMethod.ClosestObservation:
                // The even position counts from one, so the subtraction comes after the rounding.
                return Math.Round(share, MidpointRounding.ToEven) - 1.0;

            case QuantileMethod.InterpolatedInvertedCdf:
                return share - 1.0;

            case QuantileMethod.Hazen:
                return share - 0.5;

            case QuantileMethod.Weibull:
                return (numerator * (length + 1.0) / denominator) - 1.0;

            case QuantileMethod.MedianUnbiased:
                // A third is not exact, so the whole expression is over three. A position on a value stays there.
                return ((((3.0 * length) + 1.0) * numerator) - (2.0 * denominator)) / (3.0 * denominator);

            case QuantileMethod.NormalUnbiased:
                return (numerator * (length + 0.25) / denominator) - 0.625;

            default:
                return numerator * (length - 1.0) / denominator;
        }
    }

    private static (int Lower, int Upper) Neighbors(double index, int length)
    {
        // Outside the sample both neighbors are the same end of it.
        var whole = Math.Floor(index);
        return ((int)Math.Clamp(whole, 0.0, length - 1.0), (int)Math.Clamp(whole + 1.0, 0.0, length - 1.0));
    }

    /// <summary>Gets the quantile at a position whose neighbors are where a sort puts them.</summary>
    private static TWork InterpolateAt<T, TWork>(
        ReadOnlySpan<TWork> sorted, double index, (int Upper, T Negative, T Positive) pair)
        where T : struct, INumberBase<T>
        where TWork : struct, IFloatingPointIeee754<TWork>
    {
        if (index <= 0)
        {
            return sorted[0];
        }

        if (index >= sorted.Length - 1)
        {
            return sorted[^1];
        }

        var lower = (int)index;
        var fraction = index - lower;
        if (NeedsOriginalPair<T>() && fraction > 0 && lower + 1 == pair.Upper)
        {
            return TWork.CreateChecked(InterpolateAcrossZero(pair.Negative, pair.Positive, fraction));
        }

        return Reduction.WeightedMean(sorted[lower], sorted[lower + 1], fraction);
    }

    private static double InterpolateAcrossZero<T>(T a, T b, double fraction)
        where T : struct, INumberBase<T>
    {
        if (fraction == 0.5)
        {
            return MidpointAsDouble(a, b);
        }

        // Keep the interpolation weight as an exact fraction of two integers. Rounding either value
        // before weighting it can lose the entire remainder when the products nearly cancel.
        var values = new ExactUnits<T>([a, b]);
        var weights = new ExactUnits<double>([fraction]);
        var weight = weights.Count(fraction);
        var sum = (values.Count(a) * (weights.PerOne - weight)) + (values.Count(b) * weight);
        return ExactUnits.Divide(sum, values.PerOne * weights.PerOne);
    }

    internal static void ValidateProbability(double probability, string parameterName)
    {
        // The pattern also refuses NaN.
        if (probability is not (>= 0.0 and <= 1.0))
        {
            throw new ArgumentOutOfRangeException(parameterName, probability, "A probability must be from 0 to 1.");
        }
    }

    internal static void ValidateQuantileMethod(QuantileMethod method)
    {
        if ((uint)method > (uint)QuantileMethod.NormalUnbiased)
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "Invalid quantile method.");
        }
    }
}
