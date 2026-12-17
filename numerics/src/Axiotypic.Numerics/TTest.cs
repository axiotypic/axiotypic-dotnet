// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Student's t-tests of means. They assume that the values are independent and that each mean is close to normally
/// distributed, as it is for normal values or large samples.
/// </summary>
/// <remarks>Values are converted to <see cref="double"/>, and all the arithmetic is in that type.</remarks>
public static class TTest
{
    /// <summary>Tests whether the mean of a population is <paramref name="populationMean"/>.</summary>
    /// <param name="sample">The sample, with at least two values.</param>
    /// <param name="populationMean">The mean to test.</param>
    /// <param name="alternative">The alternative hypothesis about the population's mean.</param>
    /// <exception cref="NumericsArgumentException">The sample has fewer than two values.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alternative is not a named one.</exception>
    public static TTestResult OneSample<T>(
        ReadOnlySpan<T> sample,
        double populationMean,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where T : struct, INumberBase<T>
    {
        Validate(alternative);

        if (sample.Length < 2)
        {
            NumericsArgumentException.Throw("A one-sample t-test needs at least two values.");
        }

        var exponent = GetExponent(Math.Max(GetMagnitude(sample), Math.Abs(populationMean)));
        var deviation = SampleVariance.Create(sample, sample.Length - 1).GetStandardDeviation(exponent);

        return CreateResult(
            GetMeanDistance(sample, double.ScaleB(populationMean, -exponent), exponent),
            deviation / Math.Sqrt(sample.Length),
            exponent,
            sample.Length - 1,
            SpanPrimitives.Mean<T, double>(sample),
            alternative);
    }

    /// <inheritdoc cref="OneSample{T}(ReadOnlySpan{T}, double, AlternativeHypothesis)"/>
    public static TTestResult OneSample<T>(
        IReadOnlySeries<T> sample,
        double populationMean,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        return OneSample(sample.AsReadOnlySpan(), populationMean, alternative);
    }

    /// <summary>
    /// Tests whether the mean of <paramref name="x"/> less <paramref name="y"/> is <paramref name="difference"/>,
    /// where the values at each position are a pair, such as two measurements of the same person.
    /// </summary>
    /// <remarks>Differences are kept in a buffer rented from <see cref="ArrayPool{T}.Shared"/>.</remarks>
    /// <param name="x">The first value of each of at least two pairs.</param>
    /// <param name="y">The second value of each pair.</param>
    /// <param name="difference">The mean difference to test.</param>
    /// <param name="alternative">The alternative hypothesis about the mean difference.</param>
    /// <exception cref="NumericsArgumentException">The samples differ in length, or have fewer than two
    /// pairs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alternative is not a named one.</exception>
    public static TTestResult Paired<TX, TY>(
        ReadOnlySpan<TX> x,
        ReadOnlySpan<TY> y,
        double difference = 0.0,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        Validate(alternative);

        if (x.Length != y.Length)
        {
            NumericsArgumentException.Throw("Samples must be the same length.");
        }

        if (x.Length < 2)
        {
            NumericsArgumentException.Throw("A paired t-test needs at least two pairs.");
        }

        var exponent = GetExponent(Math.Max(Math.Max(GetMagnitude(x), GetMagnitude(y)), Math.Abs(difference)));
        var rented = ArrayPool<double>.Shared.Rent(x.Length);

        try
        {
            var differences = rented.AsSpan(0, x.Length);

            var scale = double.ScaleB(1.0, -exponent);

            for (var i = 0; i < differences.Length; i++)
            {
                differences[i] = GetScaled(x[i], scale) - GetScaled(y[i], scale);
            }

            var result = OneSample<double>(differences, double.ScaleB(difference, -exponent), alternative);

            return result with
            {
                Estimate = double.ScaleB(result.Estimate, exponent),
                StandardError = double.ScaleB(result.StandardError, exponent),
            };
        }
        finally
        {
            ArrayPool<double>.Shared.Return(rented);
        }
    }

    /// <inheritdoc cref="Paired{TX, TY}(ReadOnlySpan{TX}, ReadOnlySpan{TY}, double, AlternativeHypothesis)"/>
    public static TTestResult Paired<TX, TY>(
        IReadOnlySeries<TX> x,
        IReadOnlySeries<TY> y,
        double difference = 0.0,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Paired(x.AsReadOnlySpan(), y.AsReadOnlySpan(), difference, alternative);
    }

    /// <summary>
    /// Tests whether the mean of the population of <paramref name="x"/> less that of <paramref name="y"/> is
    /// <paramref name="difference"/>, for two separate samples.
    /// </summary>
    /// <remarks>
    /// This is Welch's test, unless <paramref name="equalVariances"/> is <see langword="true"/>. Welch's test is the
    /// safer choice, because it is nearly as powerful when the variances are equal and stays valid when they are not.
    /// </remarks>
    /// <param name="x">The first sample.</param>
    /// <param name="y">The second sample.</param>
    /// <param name="difference">The difference to test.</param>
    /// <param name="alternative">The alternative hypothesis about the difference.</param>
    /// <param name="equalVariances">Whether to assume that both populations have the same variance, and estimate it
    /// from both samples together. This is Student's original test.</param>
    /// <exception cref="NumericsArgumentException">A sample has fewer than two values. With equal variances, a sample
    /// is empty or the two have fewer than three values together.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alternative is not a named one.</exception>
    public static TTestResult TwoSample<TX, TY>(
        ReadOnlySpan<TX> x,
        ReadOnlySpan<TY> y,
        double difference = 0.0,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        bool equalVariances = false)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        Validate(alternative);

        if (!equalVariances && (x.Length < 2 || y.Length < 2))
        {
            NumericsArgumentException.Throw("Welch's t-test needs at least two values in each sample.");
        }

        if (equalVariances && (x.IsEmpty || y.IsEmpty || (long)x.Length + y.Length < 3))
        {
            NumericsArgumentException.Throw(
                "A t-test with equal variances needs a value in each sample, and three values in all.");
        }

        var exponent = GetExponent(Math.Max(Math.Max(GetMagnitude(x), GetMagnitude(y)), Math.Abs(difference)));
        var pooled = (double)x.Length + y.Length - 2.0;

        // With equal variances, each sample adds its share of the one variance. Otherwise these are standard errors.
        var sizeFactor = Math.Sqrt((1.0 / x.Length) + (1.0 / y.Length));
        var partX = equalVariances
            ? SampleVariance.Create(x, pooled).GetStandardDeviation(exponent) * sizeFactor
            : SampleVariance.Create(x, x.Length - 1).GetStandardDeviation(exponent) / Math.Sqrt(x.Length);
        var partY = equalVariances
            ? SampleVariance.Create(y, pooled).GetStandardDeviation(exponent) * sizeFactor
            : SampleVariance.Create(y, y.Length - 1).GetStandardDeviation(exponent) / Math.Sqrt(y.Length);

        // Measuring both samples from the mean of one keeps the digits of a small difference between large means.
        var origin = double.ScaleB(SpanPrimitives.Mean<TX, double>(x), -exponent);
        var distance = GetMeanDistance(x, origin, exponent) - GetMeanDistance(y, origin, exponent);

        return CreateResult(
            distance - double.ScaleB(difference, -exponent),
            double.Hypot(partX, partY),
            exponent,
            equalVariances ? pooled : GetWelchDegreesOfFreedom(partX, partY, x.Length - 1.0, y.Length - 1.0),
            double.ScaleB(distance, exponent),
            alternative);
    }

    /// <inheritdoc cref="TwoSample{TX, TY}(ReadOnlySpan{TX}, ReadOnlySpan{TY}, double, AlternativeHypothesis, bool)"/>
    public static TTestResult TwoSample<TX, TY>(
        IReadOnlySeries<TX> x,
        IReadOnlySeries<TY> y,
        double difference = 0.0,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        bool equalVariances = false)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return TwoSample(x.AsReadOnlySpan(), y.AsReadOnlySpan(), difference, alternative, equalVariances);
    }

    private static void Validate(AlternativeHypothesis alternative)
    {
        if (alternative is not
            (AlternativeHypothesis.TwoSided or AlternativeHypothesis.Greater or AlternativeHypothesis.Less))
        {
            throw new ArgumentOutOfRangeException(nameof(alternative), alternative, "The alternative is not known.");
        }
    }

    /// <summary>Creates a result from a distance and its standard error, both divided by a power of two.</summary>
    private static TTestResult CreateResult(
        double distance,
        double standardError,
        int exponent,
        double degreesOfFreedom,
        double estimate,
        AlternativeHypothesis alternative)
    {
        var statistic = distance / standardError;
        var distribution = double.IsNaN(statistic) ? null : new StudentTDistribution(degreesOfFreedom);

        return new TTestResult
        {
            Statistic = statistic,
            DegreesOfFreedom = degreesOfFreedom,
            PValue = distribution is null ? double.NaN
                : alternative == AlternativeHypothesis.Greater ? distribution.UpperProbability(statistic)
                : alternative == AlternativeHypothesis.Less ? distribution.CumulativeProbability(statistic)
                : 2.0 * distribution.UpperProbability(Math.Abs(statistic)),
            Alternative = alternative,
            Estimate = estimate,
            StandardError = double.ScaleB(standardError, exponent),
        };
    }

    /// <summary>Gets Welch and Satterthwaite's degrees of freedom from the two standard errors.</summary>
    private static double GetWelchDegreesOfFreedom(double errorX, double errorY, double freedomX, double freedomY)
    {
        var larger = Math.Max(errorX, errorY);

        if (larger == 0.0)
        {
            // Neither sample has any spread, so there is nothing to estimate. SciPy gives one too.
            return 1.0;
        }

        var shareX = errorX / larger * (errorX / larger);
        var shareY = errorY / larger * (errorY / larger);
        var total = shareX + shareY;
        return total * total / ((shareX * shareX / freedomX) + (shareY * shareY / freedomY));
    }

    private static double GetMagnitude<T>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
    {
        var largest = 0.0;

        foreach (var item in span)
        {
            largest = Math.Max(largest, Math.Abs(NumericsNumberHelper.ConvertInputChecked<T, double>(item)));
        }

        return largest;
    }

    /// <summary>
    /// Gets the power of two to divide values by, so that no distance overflows and the smallest keep their digits.
    /// </summary>
    private static int GetExponent(double magnitude)
    {
        // Below this limit, one over the power of two would be infinite.
        return magnitude > 0.0 && double.IsFinite(magnitude) ? Math.Max(Math.ILogB(magnitude), -1022) : 0;
    }

    private static double GetScaled<T>(T item, double scale)
        where T : struct, INumberBase<T>
    {
        return NumericsNumberHelper.ConvertInputChecked<T, double>(item) * scale;
    }

    /// <summary>Gets the mean distance of scaled values from an origin.</summary>
    private static double GetMeanDistance<T>(ReadOnlySpan<T> span, double origin, int exponent)
        where T : struct, INumberBase<T>
    {
        var scale = double.ScaleB(1.0, -exponent);
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);

        foreach (var item in span)
        {
            sum.Add(GetScaled(item, scale) - origin);
        }

        return sum.GetSum() / span.Length;
    }
}
