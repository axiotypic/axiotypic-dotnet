// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// One of many independent terms that add up to a weighted difference between two counts. A term is the first weight times
/// a value that is one with the first probability and otherwise zero, minus the same for the second.
/// </summary>
internal readonly struct PairedSum(double first, double second, double firstWeight, double secondWeight)
{
    public double Variance => (firstWeight * firstWeight * first * (1.0 - first))
        + (secondWeight * secondWeight * second * (1.0 - second));

    /// <summary>Gets the mean of the cube of the distance of a term from its mean.</summary>
    public double ThirdMoment
    {
        get
        {
            var (a, b) = (firstWeight * first, secondWeight * second);
            return ((1.0 - first) * (1.0 - second) * Cube(b - a))
                + ((1.0 - first) * second * Cube(b - a - secondWeight))
                + (first * (1.0 - second) * Cube(b - a + firstWeight))
                + (first * second * Cube(b - a + firstWeight - secondWeight));

            static double Cube(double value) => Math.Abs(value * value * value);
        }
    }

    /// <summary>
    /// Gets the most by which a chance for the mean of this many terms can differ from that of a normal distribution.
    /// </summary>
    /// <remarks>
    /// This is the inequality of Berry and Esseen, with the constant from Shevtsova,
    /// <see href="https://arxiv.org/abs/1111.6554">On the absolute constants in the Berry-Esseen type inequalities for
    /// identically distributed summands</see> (2011).
    /// </remarks>
    public static double GetNormalError(double size, double thirdMoment, double variance)
    {
        const double Constant = 0.4748;
        return Constant * thirdMoment / (variance * Math.Sqrt(variance * size));
    }

    /// <summary>
    /// Gets a bound for the chance that the mean of this many terms is above their true mean by at least a positive margin.
    /// The bound falls as the number of terms grows.
    /// </summary>
    /// <remarks>
    /// <para>This is the smaller of two bounds. The first is the normal chance plus the error of Berry and Esseen.</para>
    /// <para>
    /// The second is closer for small chances, where that error would be larger than the chance. It multiplies the
    /// probability of each value of a term by exp(r value) and scales the results to add up to one. With the right rate r, a
    /// mean at the margin is then typical. A chance under the first probabilities is a factor exp(n (K - r margin)) times the
    /// mean of exp(-r excess) under the new ones, where n is the number of terms, K is the logarithm of the scale and the
    /// excess is that of the sum over the margin. The error of Berry and Esseen applies twice to that mean, once at each end.
    /// Without the mean, this is the bound of Chernoff.
    /// </para>
    /// </remarks>
    public double GetTailBound(double size, double margin)
    {
        var variance = Variance;
        if (!(variance > 0.0))
        {
            return 0.0;
        }

        var normal = NormalDistribution.Standard;
        var direct = normal.UpperProbability(margin * Math.Sqrt(size / variance))
            + GetNormalError(size, ThirdMoment, variance);

        var rate = FindRate(margin);
        var tilted = Tilt(rate);
        var exponent = size * (GetLogScale(rate) - (rate * margin));
        var factor = 1.0;
        var tiltedVariance = tilted.Variance;
        if (tiltedVariance > 0.0)
        {
            // The mean of exp(-c z) over the positive values of a standard normal z. The second form is a little larger, and
            // it serves where the first would overflow.
            var c = rate * Math.Sqrt(size * tiltedVariance);
            var mean = c < 30.0
                ? Math.Exp(0.5 * c * c) * normal.UpperProbability(c)
                : 1.0 / (c * Math.Sqrt(2.0 * Math.PI));
            factor = Math.Min(1.0, mean + (2.0 * GetNormalError(size, tilted.ThirdMoment, tiltedVariance)));
        }

        return Math.Min(direct, Math.Exp(exponent) * factor);
    }

    /// <summary>Finds the rate at which a mean at the margin is typical.</summary>
    private double FindRate(double margin)
    {
        // Any rate gives a bound without the factor. Stop before an exponential can overflow.
        var largest = 500.0 / Math.Max(Math.Abs(firstWeight), Math.Abs(secondWeight));
        var (low, high) = (0.0, Math.Min(margin / Variance, largest));
        while (high < largest && GetTiltedMean(high) < margin)
        {
            (low, high) = (high, Math.Min(2.0 * high, largest));
        }

        for (var middle = 0.5 * (low + high); middle > low && middle < high; middle = 0.5 * (low + high))
        {
            if (GetTiltedMean(middle) < margin)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return high;
    }

    /// <summary>Gets the terms with each probability multiplied by the exponential of the rate times the value.</summary>
    private PairedSum Tilt(double rate)
    {
        return new PairedSum(
            GetTilted(first, rate * firstWeight), GetTilted(second, -rate * secondWeight), firstWeight, secondWeight);
    }

    /// <summary>Gets the mean of a tilted term, measured from the mean before.</summary>
    private double GetTiltedMean(double rate)
    {
        // The change of each probability, without a subtraction that would lose digits at a small rate.
        return (firstWeight * GetChange(first, rate * firstWeight)) - (secondWeight * GetChange(second, -rate * secondWeight));

        static double GetChange(double probability, double exponent)
        {
            var growth = GammaFunctions.ExpMinusOne(exponent);
            return probability * (1.0 - probability) * growth / (1.0 + (probability * growth));
        }
    }

    /// <summary>Gets the logarithm of the mean of exp(rate value), where a value is measured from its mean.</summary>
    private double GetLogScale(double rate)
    {
        return GetPart(first, rate * firstWeight) + GetPart(second, -rate * secondWeight);

        static double GetPart(double probability, double exponent) =>
            GammaFunctions.LogOnePlus(probability * GammaFunctions.ExpMinusOne(exponent)) - (probability * exponent);
    }

    private static double GetTilted(double probability, double exponent)
    {
        var weight = probability * Math.Exp(exponent);
        return weight / (1.0 - probability + weight);
    }
}
