// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Welch's test, which compares the means of several independent samples and lets each population have its own variance.
/// </summary>
/// <remarks>
/// <para>
/// The null hypothesis is that all the population means are equal. A small p-value is evidence against that. It does not
/// say which means differ, so it does not replace a comparison of each pair.
/// </para>
/// <para>
/// This is the one-way analysis of variance without its assumption of equal variances. For two samples, it is the same
/// test as Welch's two-sided t-test, which
/// <see cref="TTest.TwoSample{TX, TY}(ReadOnlySpan{TX}, ReadOnlySpan{TY}, double, AlternativeHypothesis, bool)"/> runs by
/// default. The results of the two methods can differ for decimals or integers outside the range of a
/// <see cref="double"/>, or close to its ends, where this one keeps more digits. This one also refuses a sample whose values
/// are all equal.
/// </para>
/// <para>
/// The observations must be independent, within a sample and between samples. The test assumes normal populations, and the
/// p-value is approximate even then. It can also be a useful approximation for large samples from other populations.
/// </para>
/// <para>
/// Do not rely on the p-value for many small samples, because it is then often small although the population means are
/// equal. In simulations with normal populations of equal variance, it was 0.05 or less in 61% of the data sets for 50
/// samples of three values, and in 5.8% for 50 samples of 20.
/// </para>
/// <para>See <see href="https://doi.org/10.1093/biomet/38.3-4.330">Welch (1951)</see>.</para>
/// </remarks>
public static class WelchTest
{
    /// <summary>Tests whether the populations of independent samples have the same mean.</summary>
    /// <remarks>
    /// <para>
    /// A sample of n values with the variance s² has the weight <c>w = n / s²</c>, so a precise mean counts for more. Let
    /// W be the sum of the k weights, m the weighted mean of the sample means, and Λ the sum of
    /// <c>(1 − w / W)² / (n − 1)</c>. F is the sum of <c>w (mean of the sample − m)²</c> divided by k − 1, and then by
    /// <c>1 + 2 (k − 2) Λ / (k² − 1)</c>. The p-value uses an F distribution with k − 1 and <c>(k² − 1) / (3 Λ)</c> degrees
    /// of freedom.
    /// </para>
    /// <para>
    /// A sample whose values are all equal has a variance of zero, so its weight would be infinite. The test refuses it.
    /// </para>
    /// <para>
    /// Large integers and decimals are subtracted before they are converted to <see cref="double"/>, so that small
    /// differences between them are kept.
    /// </para>
    /// </remarks>
    /// <param name="samples">
    /// At least two samples, which can differ in length. Each has at least two values that are not all equal. They stay as
    /// they are.
    /// </param>
    /// <returns>
    /// The statistic, both degrees of freedom and the p-value. <see cref="WelchTestResult"/> says what they are for extreme
    /// values.
    /// </returns>
    /// <exception cref="ArgumentNullException">The list or a sample is null.</exception>
    /// <exception cref="NumericsArgumentException">
    /// There are fewer than two samples, a sample has fewer than two values, a value is missing or infinite, or all the
    /// values of a sample are equal. The message gives the index of the sample in the list.
    /// </exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] first = [6, 8, 4, 5, 3, 4];
    /// double[] second = [8, 12, 9, 11, 6, 8];
    /// double[] third = [13, 9, 11, 8, 7, 12];
    /// var test = WelchTest.IndependentSamples([first, second, third]);
    /// double f = test.Statistic;                             // 9.94
    /// int numerator = test.NumeratorDegreesOfFreedom;        // 2
    /// double denominator = test.DenominatorDegreesOfFreedom; // 9.85
    /// double p = test.PValue;                                // 0.0043
    /// </code>
    /// </example>
    public static WelchTestResult IndependentSamples<T>(IReadOnlyList<T[]> samples)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(samples);
        return Test(samples, static sample => sample);
    }

    /// <inheritdoc cref="IndependentSamples{T}(IReadOnlyList{T[]})"/>
    public static WelchTestResult IndependentSamples<T>(IReadOnlyList<IReadOnlySeries<T>> samples)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(samples);
        return Test(samples, static sample => sample.AsReadOnlySpan());
    }

    private static WelchTestResult Test<TSample, T>(
        IReadOnlyList<TSample> samples, Func<TSample, ReadOnlySpan<T>> getValues)
        where TSample : class
        where T : struct, INumber<T>
    {
        // Finding an item of an F# list by its index takes time in proportion to the index, so read the list once.
        TSample[] items = [.. samples];

        if (items.Length < 2)
        {
            throw new NumericsArgumentException("The test needs at least two samples.", nameof(samples));
        }

        var errors = new StandardError[items.Length];
        var best = 0;

        for (var i = 0; i < items.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(items[i], nameof(samples));
            var values = getValues(items[i]);

            if (GetFault(values) is { } fault)
            {
                throw new NumericsArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"{fault} See the sample at index {i}."), nameof(samples));
            }

            errors[i] = StandardError.Create(values);

            if (errors[i].DivideInto(errors[best]) > 1.0)
            {
                best = i;
            }
        }

        var numerator = items.Length - 1;

        // Only a number type of the caller's own gets here, because the exact offsets cover the others.
        if (!Array.TrueForAll(errors, static error => error.Value is > 0.0 and < double.PositiveInfinity))
        {
            return new WelchTestResult
            {
                Statistic = double.NaN,
                NumeratorDegreesOfFreedom = numerator,
                DenominatorDegreesOfFreedom = double.NaN,
                PValue = double.NaN,
            };
        }

        // Measure every mean from a value beside the most precise one. That mean has the largest weight, so the weighted
        // mean is near it in standard errors, and subtracting the two later loses few digits. Work in the standard errors
        // of each sample, because a weight can be too large or too small for a double. Dividing the distance of a mean
        // from the weighted mean by its own standard error gives the square root of its term in F.
        var origin = errors[best].GetValueNearestMean(getValues(items[best]));
        var distances = new ScaledNumber[items.Length];

        for (var i = 0; i < items.Length; i++)
        {
            distances[i] = errors[i].GetDistance(getValues(items[i]), origin);
        }

        // Divide the distances by a power of two that brings the largest near one, so that no square overflows.
        var power = GetLargestExponent(distances);
        var ratios = Array.ConvertAll(errors, error => error.DivideInto(errors[best]));
        var otherWeights = new NeumaierSum<double>();
        var moment = new NeumaierSum<double>();

        for (var i = 0; i < items.Length; i++)
        {
            moment.Add(ratios[i] * distances[i].DivideByPower(power));

            if (i != best)
            {
                otherWeights.Add(ratios[i] * ratios[i]);
            }
        }

        // The largest weight is one here.
        var others = otherWeights.GetSum();
        var total = 1.0 + others;
        var center = moment.GetSum() / total;
        var between = new NeumaierSum<double>();
        var uncertainty = new NeumaierSum<double>();

        for (var i = 0; i < items.Length; i++)
        {
            var distance = distances[i].DivideByPower(power) - (ratios[i] * center);
            between.Add(distance * distance);

            // Only the largest share can be near one, where subtracting it from one would lose digits.
            var rest = i == best ? others / total : 1.0 - (ratios[i] * ratios[i] / total);
            uncertainty.Add(rest * rest / (getValues(items[i]).Length - 1.0));
        }

        var lambda = uncertainty.GetSum();
        var squareLessOne = numerator * (numerator + 2.0);
        var scaled = between.GetSum() / numerator / (1.0 + (2.0 * (numerator - 1.0) * lambda / squareLessOne));
        return CreateResult(scaled, power, numerator, squareLessOne / (3.0 * lambda));
    }

    /// <summary>Creates a result from F divided by the square of a power of two, and from the degrees of freedom.</summary>
    internal static WelchTestResult CreateResult(double scaled, int power, int numerator, double denominator)
    {
        // Twice the power for a huge BigInteger does not fit in an int. F is infinite and the p-value zero long before this
        // limit.
        const int PowerLimit = 1 << 20;
        var statistic = new ScaledNumber(scaled, 2 * Math.Clamp(power, -PowerLimit, PowerLimit));

        return new WelchTestResult
        {
            Statistic = statistic.DivideByPower(0),
            NumeratorDegreesOfFreedom = numerator,
            DenominatorDegreesOfFreedom = denominator,
            PValue = GetPValue(statistic, numerator, denominator),
        };
    }

    private static double GetPValue(ScaledNumber statistic, double numerator, double denominator)
    {
        const int LargestPower = 900;

        if (double.IsNaN(statistic.Value))
        {
            return double.NaN;
        }

        var distribution = new FDistribution(numerator, denominator);

        if (double.IsFinite(statistic.DivideByPower(0)))
        {
            return distribution.UpperProbability(statistic.DivideByPower(0));
        }

        // The probability can fit in a double when F does not. For an F this large, it is in proportion to F to the power
        // of minus half the second degrees of freedom. The relative error of that is about 1 / F.
        var excess = Math.ILogB(statistic.Value) + statistic.Exponent - LargestPower;
        return distribution.UpperProbability(statistic.DivideByPower(excess)) * Math.Pow(2.0, -0.5 * denominator * excess);
    }

    /// <summary>Gets the reason why the test cannot take a sample, or null if it can.</summary>
    private static string? GetFault<T>(ReadOnlySpan<T> values)
        where T : struct, INumber<T>
    {
        if (values.Length < 2)
        {
            return "Every sample needs at least two values.";
        }

        var isConstant = true;

        foreach (var value in values)
        {
            if (!T.IsFinite(value))
            {
                return "Every value must be finite.";
            }

            isConstant &= value == values[0];
        }

        return isConstant ? "The values of a sample must not all be equal, because its variance is then zero." : null;
    }

    private static int GetIndexNearestMean<T>(ReadOnlySpan<T> values)
        where T : struct, INumber<T>
    {
        var center = new SampleCenter<T, double>(values);
        var (nearest, smallest) = (0, double.PositiveInfinity);

        for (var i = 0; i < values.Length; i++)
        {
            var distance = Math.Abs(center.GetDeviation(values[i]));

            if (distance < smallest)
            {
                (nearest, smallest) = (i, distance);
            }
        }

        return nearest;
    }

    /// <summary>
    /// Gets whether differences between values can be outside the range of a <see cref="double"/>, and can be calculated
    /// without rounding.
    /// </summary>
    private static bool NeedsExactOffsets<T>()
        where T : struct, INumber<T>
    {
        return !NumericsNumberHelper.StaysInTheRangeOfDouble<T>() && ExactUnits<T>.IsExact;
    }

    /// <summary>
    /// Gets each value less an origin, divided by a power of two that brings the largest near one. Each rounds only once, so
    /// it does not matter how large or small the differences are. This is slow.
    /// </summary>
    private static (double[] Offsets, int Exponent) GetExactOffsets<T>(ReadOnlySpan<T> values, T origin)
        where T : struct, INumber<T>
    {
        var offsets = new ScaledNumber[values.Length];

        for (var i = 0; i < offsets.Length; i++)
        {
            var (value, exponent) = ExactUnits.GetDistance(values[i], origin, 0.0);
            offsets[i] = new(value, exponent);
        }

        var power = GetLargestExponent(offsets);
        return (Array.ConvertAll(offsets, offset => offset.DivideByPower(power)), power);
    }

    /// <summary>Gets the power of two of the largest number, or zero if every one is zero.</summary>
    private static int GetLargestExponent(ScaledNumber[] numbers)
    {
        return numbers.Where(number => number.Value != 0.0 && double.IsFinite(number.Value))
            .Select(number => Math.ILogB(number.Value) + number.Exponent)
            .DefaultIfEmpty()
            .Max();
    }

    /// <summary>A number times a power of two, which can be outside the range of a <see cref="double"/>.</summary>
    private readonly record struct ScaledNumber(double Value, int Exponent)
    {
        public double DivideByPower(int power) => double.ScaleB(Value, Exponent - power);
    }

    /// <summary>The standard error of a mean, divided by a power of two so that it neither overflows nor rounds to zero.</summary>
    private readonly record struct StandardError(double Value, int Exponent)
    {
        // Below this, the differences between values can be so small that a double holds them with fewer digits.
        private const int SmallestExponent = -960;

        public static StandardError Create<T>(ReadOnlySpan<T> values)
            where T : struct, INumber<T>
        {
            // A quarter of a standard deviation cannot overflow. The reciprocal of the power of two must stay finite.
            var variance = SampleVariance.Create(values, values.Length - 1);
            var quarter = variance.GetStandardDeviation(2);

            if (NeedsExactOffsets<T>() && !(double.IsFinite(quarter) && Math.ILogB(quarter) >= SmallestExponent))
            {
                var (offsets, power) = GetExactOffsets(values, values[0]);
                var error = Create<double>(offsets);
                return error with { Exponent = error.Exponent + power };
            }

            var exponent = 2 + Math.Clamp(Math.ILogB(quarter), -1022, 1021);
            return new(variance.GetStandardDeviation(exponent) / Math.Sqrt(values.Length), exponent);
        }

        /// <summary>Gets another standard error divided by this one.</summary>
        public double DivideInto(StandardError other)
        {
            return double.ScaleB(other.Value / Value, other.Exponent - Exponent);
        }

        public T GetValueNearestMean<T>(ReadOnlySpan<T> values)
            where T : struct, INumber<T>
        {
            return values[UsesExactOffsets<T>()
                ? GetIndexNearestMean<double>(GetExactOffsets(values, values[0]).Offsets)
                : GetIndexNearestMean(values)];
        }

        /// <summary>Gets the distance of a sample mean from an origin, in standard errors.</summary>
        public ScaledNumber GetDistance<T>(ReadOnlySpan<T> values, T origin)
            where T : struct, INumber<T>
        {
            if (!UsesExactOffsets<T>())
            {
                var mean = GetMeanDifference(values, origin, double.ScaleB(1.0, -Exponent));

                // A difference can overflow although the standard deviation of each sample does not.
                if (double.IsFinite(mean) || !NeedsExactOffsets<T>())
                {
                    return new(mean / Value, 0);
                }
            }

            var (offsets, power) = GetExactOffsets(values, origin);
            return new(GetMeanDifference(offsets, 0.0, 1.0) / Value, power - Exponent);
        }

        private static double GetMeanDifference<T>(ReadOnlySpan<T> values, T origin, double scale)
            where T : struct, INumber<T>
        {
            var sum = new NeumaierSum<double>();

            foreach (var value in values)
            {
                sum.Add(TTest.GetDifference(value, origin, scale));
            }

            return sum.GetSum() / values.Length;
        }

        private bool UsesExactOffsets<T>()
            where T : struct, INumber<T>
        {
            return NeedsExactOffsets<T>() && Exponent is < SmallestExponent + 2 or > 1023;
        }
    }
}
