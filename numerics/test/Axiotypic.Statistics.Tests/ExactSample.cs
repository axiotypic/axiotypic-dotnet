// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Computes statistics from their textbook definitions without rounding. Only a square root is rounded, far beyond
/// the digits of a <see cref="double"/>.
/// </summary>
internal sealed class ExactSample
{
    // The sorted values as whole numbers of 1 / _parts.
    private readonly BigInteger[] _sorted;
    private readonly BigInteger _parts;

    // Each value times the count, less the sum. These are the deviations from the mean, times the count.
    private readonly BigInteger[] _deviations;

    public ExactSample(IEnumerable<ExactFraction> values)
    {
        ExactFraction[] fractions = [.. values];
        _parts = fractions.Select(f => f.Denominator).Distinct().Aggregate(BigInteger.One, LowestCommonMultiple);

        var whole = Array.ConvertAll(fractions, f => f.Numerator * (_parts / f.Denominator));
        var sum = Sum(whole);
        _sorted = [.. whole.Order()];
        _deviations = Array.ConvertAll(whole, v => (v * Count) - sum);
        Mean = new(sum, Count * _parts);
        MeanMagnitude = new(Sum(whole.Select(BigInteger.Abs)), Count * _parts);
    }

    public int Count => _sorted.Length;

    public ExactFraction Mean { get; }

    /// <summary>Gets the mean of the absolute values, which the rounding of a sum grows with.</summary>
    public ExactFraction MeanMagnitude { get; }

    public bool IsConstant => SumOfPowers(2).IsZero;

    public ExactFraction PopulationVariance => new(SumOfPowers(2), BigInteger.Pow(Count, 3) * _parts * _parts);

    public ExactFraction Variance => PopulationVariance * new ExactFraction(Count, Count - 1);

    public ExactFraction PopulationSkewness
    {
        get
        {
            // The mean cube over the mean square to the power of 3/2. The scale of the deviations cancels.
            var squares = SumOfPowers(2);
            return new ExactFraction(SumOfPowers(3), squares) * ExactFraction.Sqrt(new(Count, squares));
        }
    }

    public ExactFraction Skewness =>
        PopulationSkewness * ExactFraction.Sqrt(new((BigInteger)Count * (Count - 1), 1)) / (long)(Count - 2);

    public ExactFraction PopulationKurtosis =>
        new ExactFraction(Count * SumOfPowers(4), BigInteger.Pow(SumOfPowers(2), 2)) - 3L;

    public ExactFraction Kurtosis =>
        new ExactFraction(Count - 1, (BigInteger)(Count - 2) * (Count - 3))
            * ((new ExactFraction(Count + 1, 1) * PopulationKurtosis) + 6L);

    public static ExactFraction Correlation(ExactSample x, ExactSample y)
    {
        var products = Sum(x._deviations.Zip(y._deviations, (a, b) => a * b));
        return new ExactFraction(products, 1) / ExactFraction.Sqrt(new(x.SumOfPowers(2) * y.SumOfPowers(2), 1));
    }

    /// <summary>
    /// Gets the quantile from the definitions in <see cref="QuantileMethod"/>, and the larger magnitude of the two
    /// values it comes from, which its rounding grows with.
    /// </summary>
    public (ExactFraction Value, ExactFraction Magnitude) Quantile(ExactFraction probability, QuantileMethod method)
    {
        // Positions count from one.
        ExactFraction n = Count;
        var share = n * probability;
        ExactFraction half = new(1, 2);

        return method switch
        {
            QuantileMethod.Linear => At(((n - 1L) * probability) + 1L),
            QuantileMethod.InvertedCdf => At(Ceiling(share)),
            QuantileMethod.AveragedInvertedCdf => Middle(At(Ceiling(share)), At(Floor(share) + 1L)),
            QuantileMethod.ClosestObservation => At(RoundHalfToEven(share)),
            QuantileMethod.InterpolatedInvertedCdf => At(share),
            QuantileMethod.Hazen => At(share + half),
            QuantileMethod.Weibull => At((n + 1L) * probability),
            QuantileMethod.MedianUnbiased =>
                At(((n + new ExactFraction(1, 3)) * probability) + new ExactFraction(1, 3)),
            QuantileMethod.NormalUnbiased =>
                At(((n + new ExactFraction(1, 4)) * probability) + new ExactFraction(3, 8)),
            _ => throw new ArgumentOutOfRangeException(nameof(method)),
        };

        (ExactFraction Value, ExactFraction Magnitude) Middle(
            (ExactFraction Value, ExactFraction Magnitude) a, (ExactFraction Value, ExactFraction Magnitude) b)
        {
            return ((a.Value + b.Value) * half, ExactFraction.Max(a.Magnitude, b.Magnitude));
        }
    }

    /// <summary>Gets whether a quantile falls on a value of the sample instead of between two.</summary>
    public bool Contains(ExactFraction value)
    {
        var whole = BigInteger.DivRem(value.Numerator * _parts, value.Denominator, out var remainder);
        return remainder.IsZero && Array.BinarySearch(_sorted, whole) >= 0;
    }

    private (ExactFraction Value, ExactFraction Magnitude) At(ExactFraction position)
    {
        var whole = Floor(position);
        var below = (int)BigInteger.Clamp(whole.Numerator, 1, Count);
        var above = (int)BigInteger.Clamp(whole.Numerator + 1, 1, Count);
        ExactFraction lower = new(_sorted[below - 1], _parts);
        ExactFraction upper = new(_sorted[above - 1], _parts);
        return (
            lower + ((position - whole) * (upper - lower)),
            ExactFraction.Max(ExactFraction.Abs(lower), ExactFraction.Abs(upper)));
    }

    private BigInteger SumOfPowers(int power)
    {
        return Sum(_deviations.Select(d => BigInteger.Pow(d, power)));
    }

    private static ExactFraction Floor(ExactFraction value)
    {
        var quotient = BigInteger.DivRem(value.Numerator, value.Denominator, out var remainder);
        return new(remainder.Sign < 0 ? quotient - 1 : quotient, 1);
    }

    private static ExactFraction Ceiling(ExactFraction value)
    {
        return new(-Floor(new(-value.Numerator, value.Denominator)).Numerator, 1);
    }

    private static ExactFraction RoundHalfToEven(ExactFraction value)
    {
        ExactFraction half = new(1, 2);
        var below = Floor(value);
        var comparison = (value - below).CompareTo(half);
        return comparison > 0 || (comparison == 0 && !below.Numerator.IsEven) ? below + 1L : below;
    }

    private static BigInteger Sum(IEnumerable<BigInteger> values)
    {
        return values.Aggregate(BigInteger.Zero, (sum, value) => sum + value);
    }

    private static BigInteger LowestCommonMultiple(BigInteger left, BigInteger right)
    {
        return left / BigInteger.GreatestCommonDivisor(left, right) * right;
    }
}
