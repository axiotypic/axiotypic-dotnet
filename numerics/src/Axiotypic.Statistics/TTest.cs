// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Student's t-tests of means. Observations must be independent across samples and within each sample, except
/// within a pair for a paired test. The tests assume normal observations or, for paired data, normal differences.
/// They can also be useful approximations for large samples.
/// </summary>
/// <remarks>
/// <para>
/// Choose <c>OneSample</c> for a comparison with a fixed target, <c>Paired</c> for two measurements of each
/// subject, and <c>TwoSample</c> for independent groups. The t statistic measures the distance from the target in
/// standard errors. Its sign tells you which side of the target the estimate falls on.
/// </para>
/// <para>The arithmetic is in <see cref="double"/>. Large integers and decimals are subtracted before they are converted,
/// so that the differences between close values are kept. Differences between <see cref="Decimal64"/> or
/// <see cref="Decimal128"/> values can be too small for a <see cref="double"/>. The statistic and the p-value keep them, but
/// the estimate and the standard error round, and can be zero.</para>
/// <para>Two samples are subtracted from each other before they are converted, so their values can even be too large
/// for a <see cref="double"/>. The exception is two samples of different types, where one is your own type and is not an
/// integer type that converts to <see cref="BigInteger"/>. Convert one sample to the type of the other first.</para>
/// <para>See <see href="https://doi.org/10.2307/2331554">Student (1908)</see> and
/// <see href="http://hdl.handle.net/2440/15187">Fisher (1925)</see>.</para>
/// </remarks>
public static class TTest
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the samples separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Tests whether the mean of a population is <paramref name="populationMean"/>.</summary>
    /// <remarks>
    /// The statistic divides the difference between the sample mean and the target by the estimated standard error,
    /// the sample standard deviation divided by √n for n observations. The test has n − 1 degrees of freedom.
    /// </remarks>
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
        StudentTInference.Validate(alternative);

        if (sample.Length < 2)
        {
            NumericsArgumentException.Throw("A one-sample t-test needs at least two values.");
        }

        // Values too large for a double have no magnitude here, but their standard deviation can be finite. In any
        // other sample half of it is smaller than the largest magnitude, and so leaves the scale as it is.
        var variance = SampleVariance.Create(sample, sample.Length - 1);
        if (NumericsNumberHelper.HasValuesBelowDouble<T>()
            && !variance.IsZero
            && variance.GetStandardDeviation() < DoubleConstants.SmallestPreciseScale
            && TryGetMeanDifference<T, double>(sample, [0.0], populationMean, out var close))
        {
            // The mean below would lose the digits that decide the test.
            var errorExponent = SampleVariance.GetExponent(variance);
            return CreateResult(
                close.Distance,
                close.Exponent,
                variance.GetStandardDeviation(errorExponent) / Math.Sqrt(sample.Length),
                errorExponent,
                sample.Length - 1,
                close.Estimate,
                alternative);
        }

        var exponent = GetExponent(double.MaxNumber(GetMagnitude(sample), variance.GetStandardDeviation(1)));
        var scale = double.ScaleB(1.0, -exponent);
        var deviation = variance.GetStandardDeviation(exponent);
        var (mean, rest) = GetMean(sample, scale, deviation == 0.0);

        // The value tested is a double, so compare a sample without any spread with it in that type. Then only the sign
        // of the distance matters. Scaling could overflow, and so could a sample mean that is infinite itself. A value too
        // small for a double still differs from zero.
        var distance = deviation != 0.0 ? Sum(mean * scale, -populationMean * scale, rest)
            : mean == 0.0 && populationMean == 0.0 && !T.IsZero(sample[0]) ? (T.IsNegative(sample[0]) ? -1.0 : 1.0)
            : double.IsFinite(populationMean) ? mean - populationMean
            : -populationMean;

        return CreateResult(
            distance,
            exponent,
            deviation / Math.Sqrt(sample.Length),
            exponent,
            sample.Length - 1,
            mean,
            alternative);
    }

    /// <summary>Tests the mean of a rank-one sample.</summary>
    /// <inheritdoc cref="OneSample{T}(ReadOnlySpan{T}, double, AlternativeHypothesis)"/>
    [OverloadResolutionPriority(-1)]
    public static TTestResult OneSample<T>(
        ReadOnlyTensorSpan<T> sample,
        double populationMean,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where T : struct, INumberBase<T>
    {
        StudentTInference.Validate(alternative);
        using var values = new TensorSample<T>(sample);
        return OneSample(values.Values, populationMean, alternative);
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
    /// Tests whether the population mean of the paired differences <c>x[i] − y[i]</c> equals
    /// <paramref name="difference"/>. Each position must refer to the same subject in both samples.
    /// </summary>
    /// <remarks>
    /// <para>Large integers and decimals can have differences that vary only after the digits of a <see cref="double"/>.
    /// Such a spread counts, unless rounding alone could have caused it. Rounding could have if one difference fits every
    /// pair when each value may be off by half a unit in the last digit that its type can hold. The pairs then have no
    /// spread. Thirds are an example, and so are decimals paired with the nearest doubles. If all the values of one sample
    /// are the same, every spread counts.</para>
    /// <para>Differences are kept in a buffer rented from <see cref="ArrayPool{T}.Shared"/>.</para>
    /// </remarks>
    /// <param name="x">The first value of each of at least two pairs.</param>
    /// <param name="y">The second value of each pair.</param>
    /// <param name="difference">The mean difference to test.</param>
    /// <param name="alternative">The alternative hypothesis about the mean difference.</param>
    /// <exception cref="NumericsArgumentException">The samples differ in length, or have fewer than two
    /// pairs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The alternative is not a named one.</exception>
    /// <example>
    /// <code>
    /// using Axiotypic.Statistics;
    ///
    /// double[] before = [10, 12, 9, 11];
    /// double[] after = [11, 15, 9, 15];
    /// var test = TTest.Paired&lt;double, double&gt;(after, before);
    /// double change = test.Estimate; // 2, the mean of 1, 3, 0 and 4
    /// var interval = test.GetConfidenceInterval(); // About (-0.91, 4.91)
    /// </code>
    /// Passing the later measurements first makes a gain positive. The two-sided 95% interval includes zero, so these
    /// data are also compatible with no mean change.
    /// </example>
    public static TTestResult Paired<TX, TY>(
        ReadOnlySpan<TX> x,
        ReadOnlySpan<TY> y,
        double difference = 0.0,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        StudentTInference.Validate(alternative);

        ValidatePairs(x.Length, y.Length);

        using var buffer = new PooledBuffer<double>(x.Length);
        var differences = buffer.Values;

        if (TryGetDifferences(x, y, 1.0, differences))
        {
            var first = differences[0];
            var isScaled = TryScaleSmallDifferences(x, y, differences, out var exponent);

            if (TryTestCloseDifferences(x, y, difference, alternative, differences, exponent, out var close))
            {
                return close;
            }

            if (isScaled)
            {
                // The value tested is a double, so compare one difference that every pair has with it in that type, as
                // OneSample does. Scaling keeps digits that a double this small does not have.
                var isTested = first == difference && first != 0.0 && !differences.ContainsAnyExcept(differences[0]);
                var tested = isTested ? differences[0] : double.ScaleB(difference, -exponent);
                var scaled = OneSample<double>(differences, tested, alternative);
                var estimate = double.ScaleB(scaled.Estimate, exponent);

                // Scaling can make the value tested infinite although the statistic fits in a double. The differences
                // are then far too small to change the distance from it.
                return double.IsInfinity(tested) && double.IsFinite(difference)
                    ? CreateResult(
                        -difference, 0, scaled.StandardError, exponent, scaled.DegreesOfFreedom, estimate, alternative)
                    : scaled with
                    {
                        Estimate = estimate,
                        StandardError = double.ScaleB(scaled.StandardError, exponent),
                    };
            }

            return OneSample<double>(differences, difference, alternative);
        }

        // A difference of finite values can overflow, and half of it cannot. If a value is itself infinite, so is
        // half of it, and the statistic is NaN either way.
        TryGetDifferences(x, y, 0.5, differences);

        if (TryTestCloseDifferences(x, y, difference, alternative, differences, 1, out var closeHalves))
        {
            return closeHalves;
        }

        var half = OneSample<double>(differences, 0.5 * difference, alternative);
        return half with { Estimate = 2.0 * half.Estimate, StandardError = 2.0 * half.StandardError };
    }

    /// <summary>Tests paired observations from two rank-one tensors.</summary>
    /// <inheritdoc cref="Paired{TX, TY}(ReadOnlySpan{TX}, ReadOnlySpan{TY}, double, AlternativeHypothesis)"/>
    [OverloadResolutionPriority(-1)]
    public static TTestResult Paired<TX, TY>(
        ReadOnlyTensorSpan<TX> x,
        ReadOnlyTensorSpan<TY> y,
        double difference = 0.0,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        StudentTInference.Validate(alternative);
        ValidatePairs(TensorViews.VectorLength(x), TensorViews.VectorLength(y));
        using var first = new TensorSample<TX>(x);
        using var second = new TensorSample<TY>(y);
        return Paired(first.Values, second.Values, difference, alternative);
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
    /// Tests whether the population mean for <paramref name="x"/> minus the population mean for <paramref name="y"/>
    /// equals <paramref name="difference"/>. The samples must be independent.
    /// </summary>
    /// <remarks>
    /// <para>The default is Welch's test, which estimates the two variances separately. Set
    /// <paramref name="equalVariances"/> to pool the variance estimates.</para>
    /// <para>See <see href="https://www.itl.nist.gov/div898/handbook/eda/section3/eda353.htm">the NIST handbook, section
    /// 1.3.5.3</see>, for both tests. <see href="http://hdl.handle.net/2440/15187">Fisher (1925)</see> derives the one with
    /// equal variances.</para>
    /// </remarks>
    /// <param name="x">The first sample.</param>
    /// <param name="y">The second sample.</param>
    /// <param name="difference">The difference to test.</param>
    /// <param name="alternative">The alternative hypothesis about the difference.</param>
    /// <param name="equalVariances">Whether to assume that both populations have the same variance, and estimate it
    /// from both samples together.</param>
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
        StudentTInference.Validate(alternative);

        ValidateSamples(x.Length, y.Length, equalVariances);

        var pooled = (double)x.Length + y.Length - 2.0;

        // With equal variances, each sample adds its share of the one variance. Otherwise these are standard errors.
        // They can be far smaller than the values, so they have a scale of their own.
        var sizeFactor = Math.Sqrt((1.0 / x.Length) + (1.0 / y.Length));
        var varianceX = SampleVariance.Create(x, equalVariances ? pooled : x.Length - 1);
        var varianceY = SampleVariance.Create(y, equalVariances ? pooled : y.Length - 1);
        var errorExponent = SampleVariance.GetExponent(varianceX, varianceY);
        var partX = varianceX.GetStandardDeviation(errorExponent)
            * (equalVariances ? sizeFactor : 1.0 / Math.Sqrt(x.Length));
        var partY = varianceY.GetStandardDeviation(errorExponent)
            * (equalVariances ? sizeFactor : 1.0 / Math.Sqrt(y.Length));

        var standardError = double.Hypot(partX, partY);
        var (estimate, distance, distanceExponent) = GetMeanDifference(
            x, y, difference, partX == 0.0, partY == 0.0, standardError, errorExponent);

        return CreateResult(
            distance,
            distanceExponent,
            standardError,
            errorExponent,
            equalVariances ? pooled : GetWelchDegreesOfFreedom(partX, partY, x.Length - 1.0, y.Length - 1.0),
            estimate,
            alternative);
    }

    /// <summary>Compares the means of two independent rank-one samples.</summary>
    /// <inheritdoc cref="TwoSample{TX, TY}(ReadOnlySpan{TX}, ReadOnlySpan{TY}, double, AlternativeHypothesis, bool)"/>
    [OverloadResolutionPriority(-1)]
    public static TTestResult TwoSample<TX, TY>(
        ReadOnlyTensorSpan<TX> x,
        ReadOnlyTensorSpan<TY> y,
        double difference = 0.0,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        bool equalVariances = false)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        StudentTInference.Validate(alternative);
        ValidateSamples(TensorViews.VectorLength(x), TensorViews.VectorLength(y), equalVariances);
        using var first = new TensorSample<TX>(x);
        using var second = new TensorSample<TY>(y);
        return TwoSample(first.Values, second.Values, difference, alternative, equalVariances);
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

    /// <summary>
    /// Gets the difference between the means of two samples, and its distance from the one tested, divided by a power of two.
    /// </summary>
    /// <param name="x">The first sample.</param>
    /// <param name="y">The second sample.</param>
    /// <param name="difference">The difference to test.</param>
    /// <param name="isConstantX">Whether all the values of the first sample are the same.</param>
    /// <param name="isConstantY">Whether all the values of the second sample are the same.</param>
    /// <param name="standardError">
    /// The standard error of the difference, divided by a power of two. If it is small beside the values, the means need
    /// more digits.
    /// </param>
    /// <param name="errorExponent">That power of two.</param>
    internal static (double Estimate, double Distance, int Exponent) GetMeanDifference<TX, TY>(
        ReadOnlySpan<TX> x,
        ReadOnlySpan<TY> y,
        double difference,
        bool isConstantX,
        bool isConstantY,
        double standardError,
        int errorExponent)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        // A large constant can cancel the difference to test, leaving a sample too small for the same scale.
        var exponentX = GetExponent(GetMagnitude(x));
        var exponentY = GetExponent(GetMagnitude(y));
        var (meanX, restX) = GetMean(x, double.ScaleB(1.0, -exponentX), isConstantX);
        var (meanY, restY) = GetMean(y, double.ScaleB(1.0, -exponentY), isConstantY);
        var exponent = Math.Max(exponentX, exponentY);
        var scale = double.ScaleB(1.0, -exponent);
        var scaledRestX = double.ScaleB(restX, exponentX - exponent);
        var scaledRestY = double.ScaleB(restY, exponentY - exponent);
        var estimate = double.ScaleB(Sum(meanX * scale, -meanY * scale, scaledRestX, -scaledRestY), exponent);
        var (distance, distanceExponent) =
            // When the means cancel, scaling the tested difference by the observations could erase it.
            meanX == meanY && scaledRestX == scaledRestY ? TestedDistance(difference)
            : meanX == difference && restX == 0.0 ? (-double.ScaleB(meanY, -exponentY) - restY, exponentY)
            : meanY == -difference && restY == 0.0 ? (double.ScaleB(meanX, -exponentX) + restX, exponentX)
            : (Sum(meanX * scale, -meanY * scale, -difference * scale, scaledRestX, -scaledRestY), exponent);
        var scaledError = double.ScaleB(standardError, errorExponent - exponent);

        if ((IsTooSmall()
                || LosesDigits<TX>(scaledRestX, scaledRestY, scaledError)
                || LosesDigits<TY>(scaledRestX, scaledRestY, scaledError))
            && ((ExactUnits<TX>.IsExact && ExactUnits<TY>.IsExact) || double.IsNaN(distance))
            && TryGetMeanDifference(x, y, difference, out var close))
        {
            return close;
        }

        // Exact arithmetic can read the decimal sample but not the other one. Without any spread the means above are
        // enough, because they compare as doubles.
        if (standardError > 0.0
            && IsTooSmall()
            && ExactUnits<TX>.IsExact != ExactUnits<TY>.IsExact
            && TryGetMeanDifferenceInDouble(x, y, difference, out close))
        {
            return close;
        }

        return (estimate, distance, distanceExponent);

        // Gets whether rounding differences between values to a double could matter for the size of the standard error.
        bool IsTooSmall() =>
            (NumericsNumberHelper.HasValuesBelowDouble<TX>() || NumericsNumberHelper.HasValuesBelowDouble<TY>())
            && double.ScaleB(standardError, errorExponent) < DoubleConstants.SmallestPreciseScale;
    }

    private static (double Distance, int Exponent) TestedDistance(double difference)
    {
        var exponent = double.IsFinite(difference) ? GetExponent(Math.Abs(difference)) : 0;
        return (double.ScaleB(-difference, -exponent), exponent);
    }

    private static void ValidateSamples(int xLength, int yLength, bool equalVariances)
    {
        if (!equalVariances && (xLength < 2 || yLength < 2))
        {
            NumericsArgumentException.Throw("Welch's t-test needs at least two values in each sample.");
        }

        if (equalVariances && (xLength == 0 || yLength == 0 || (long)xLength + yLength < 3))
        {
            NumericsArgumentException.Throw(
                "A t-test with equal variances needs a value in each sample, and three values in all.");
        }
    }

    private static void ValidatePairs(int xLength, int yLength)
    {
        if (xLength != yLength)
        {
            NumericsArgumentException.Throw("Samples must be the same length.");
        }

        if (xLength < 2)
        {
            NumericsArgumentException.Throw("A paired t-test needs at least two pairs.");
        }
    }

    /// <summary>Creates a result from a distance and its standard error, each divided by a power of two.</summary>
    private static TTestResult CreateResult(
        double distance,
        int distanceExponent,
        double standardError,
        int errorExponent,
        double degreesOfFreedom,
        double estimate,
        AlternativeHypothesis alternative)
    {
        var statistic = double.ScaleB(distance / standardError, distanceExponent - errorExponent);

        return new TTestResult
        {
            Statistic = statistic,
            DegreesOfFreedom = degreesOfFreedom,
            PValue = StudentTInference.GetPValue(statistic, degreesOfFreedom, alternative),
            Alternative = alternative,
            Estimate = estimate,
            StandardError = double.ScaleB(standardError, errorExponent),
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

    /// <summary>Gets the largest magnitude of the finite values, or zero if there are none.</summary>
    private static double GetMagnitude<T>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
    {
        var largest = 0.0;

        foreach (var item in span)
        {
            var magnitude = Math.Abs(NumericsNumberHelper.ConvertInputChecked<T, double>(item));

            if (magnitude > largest && double.IsFinite(magnitude))
            {
                largest = magnitude;
            }
        }

        return largest;
    }

    /// <summary>
    /// Gets the power of two to divide values by, so that no distance overflows and the smallest keep their digits.
    /// </summary>
    private static int GetExponent(double magnitude)
    {
        // The reciprocal must stay finite. Use the smallest scale also for an error that rounded to zero.
        return Math.Max(Math.ILogB(magnitude), -1022);
    }

    /// <summary>Gets the mean in the original units and the scaled remainder after rounding it.</summary>
    private static (double Mean, double Remainder) GetMean<T>(ReadOnlySpan<T> span, double scale, bool isConstant)
        where T : struct, INumberBase<T>
    {
        // Dividing by the count can round, so one value stands for a sample whose values are all the same.
        var values = isConstant ? span[..1] : span;
        var mean = Stats.Mean<T, double>(values);

        if (double.IsInfinity(mean) && !NumericsNumberHelper.ConvertsExactlyToDouble<T>())
        {
            // One value too large for a double makes this mean infinite, and the true mean can fit. Its origin can
            // round toward infinity, so add what that changed to the offset first.
            var center = new SampleCenter<T, double>(values);
            var origin = NumericsNumberHelper.ConvertInputChecked<T, double>(center.Origin);
            var remainder = NumericsNumberHelper.GetDistance(center.Origin, origin, 1.0);
            var fitted = origin + (remainder + double.ScaleB(center.MeanOffset, center.Exponent));
            mean = double.IsFinite(fitted) ? fitted : mean;
        }

        return (mean, NumericsNumberHelper.IsNarrowDecimal<T>()
            ? GetNarrowDecimalMeanRemainder(values, mean, scale)
            : GetMeanRemainder(values, mean, scale));
    }

    /// <summary>Gets the mean of the scaled distances from a rounded mean.</summary>
    /// <remarks>
    /// A two-sample test calls this twice. If the compiler inlined both loops, it could reach its limit before the
    /// addition inside them, which would then be a call for each value.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double GetMeanRemainder<T>(ReadOnlySpan<T> values, double mean, double scale)
        where T : struct, INumberBase<T>
    {
        var rest = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);

        foreach (var item in values)
        {
            rest.Add(NumericsNumberHelper.GetDistance(item, mean, scale));
        }

        return rest.GetSum() / values.Length;
    }

    /// <summary>
    /// Gets the same as <see cref="GetMeanRemainder"/> for <see cref="Decimal32"/> and <see cref="Decimal64"/> values,
    /// with or without NA. These types round most means that a <see cref="double"/> holds.
    /// </summary>
    private static double GetNarrowDecimalMeanRemainder<T>(ReadOnlySpan<T> values, double mean, double scale)
        where T : struct, INumberBase<T>
    {
        // Measuring each value from the double can convert that to Decimal128 every time, which is slow. Measure the
        // values from the nearest one of their own type, and that from the double once.
        var nearest = T.CreateSaturating(mean);
        var rest = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);

        foreach (var item in values)
        {
            // The difference between Decimal64 values of opposite signs can be too large for a double. Their magnitudes
            // add up, so converting them first loses nothing that matters.
            rest.Add(NumericsNumberHelper.IsDecimal32<T>() || T.IsNegative(item) == T.IsNegative(nearest)
                ? NumericsNumberHelper.SubtractSameSign(item, nearest) * scale
                : (NumericsNumberHelper.ConvertInputChecked<T, double>(item) * scale)
                    - (NumericsNumberHelper.ConvertInputChecked<T, double>(nearest) * scale));
        }

        // What the mean lost is far smaller than the mean. If a double could not hold it, scale it first, which is
        // slower.
        var rounding = Math.Abs(mean) < 1e-290
            ? NumericsNumberHelper.SubtractInDecimal128(nearest, mean, scale)
            : NumericsNumberHelper.SubtractInDecimal128(nearest, mean) * scale;
        return (rest.GetSum() / values.Length) + rounding;
    }

    /// <summary>
    /// Gets whether a mean and its remainder in <see cref="double"/> can round by much for the size of the standard
    /// error. All three are divided by the power of two that brings the largest value of the samples near one.
    /// </summary>
    private static bool LosesDigits<T>(double remainderX, double remainderY, double standardError)
        where T : struct, INumberBase<T>
    {
        // The standard error is NaN if a value is missing or infinite.
        if (NumericsNumberHelper.ConvertsExactlyToDouble<T>() || double.IsNaN(standardError))
        {
            return false;
        }

        // Without a standard error, any rounding at all could decide the test.
        var isNarrowDecimal = NumericsNumberHelper.IsNarrowDecimal<T>();
        if (isNarrowDecimal && standardError == 0.0)
        {
            return true;
        }

        // Otherwise the remainder of a Decimal32 is accurate enough, because its values cannot be very close together.
        if (NumericsNumberHelper.IsDecimal32<T>())
        {
            return false;
        }

        // Each remainder rounds. This lets it round by up to 64 times 2⁻⁵³ standard errors, because the other calculation
        // takes several more passes. The remainder of a mean too large for a double is NaN, which the comparison refuses.
        if (!(Math.Max(Math.Abs(remainderX), Math.Abs(remainderY)) <= 64.0 * standardError))
        {
            return true;
        }

        // An integer type holds a large double exactly, and the remainder of a Decimal64 allows for the rounding of the
        // mean. Another decimal type can round the mean itself, which is near one here. SampleVariance allows the same
        // ratio for values that do not convert exactly.
        return !isNarrowDecimal
            && !NumericsNumberHelper.IsIntegerType<T>()
            && standardError < 1.0 / (1L << 10);
    }

    /// <summary>
    /// Gets the difference between the means of two samples, and its scaled distance from the one tested. It subtracts
    /// an origin of each sample from the other before anything rounds, and then adds the mean offsets from the origins.
    /// Every value must be finite.
    /// </summary>
    /// <returns><see langword="false"/> if the distance between the origins is too large for a <see cref="double"/>, or
    /// if a type cannot be read exactly and they have different types or opposite signs.</returns>
    private static bool TryGetMeanDifference<TX, TY>(
        ReadOnlySpan<TX> x,
        ReadOnlySpan<TY> y,
        double difference,
        out (double Estimate, double Distance, int Exponent) result)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        var centerX = new SampleCenter<TX, double>(x);
        var centerY = new SampleCenter<TY, double>(y);
        var originX = centerX.Origin;
        var originY = centerY.Origin;
        (double Value, int Exponent) gap;
        (double Value, int Exponent) fromTested;
        result = default;

        if (ExactUnits<TX>.IsExact && ExactUnits<TY>.IsExact)
        {
            // The number type itself could wrap, or round the difference tested.
            gap = ExactUnits.GetDistance(originX, originY, 0.0);
            fromTested = double.IsFinite(difference) ? ExactUnits.GetDistance(originX, originY, difference) : default;
        }
        else if (typeof(TX) == typeof(TY) && TX.IsNegative(originX) == TY.IsNegative(originY))
        {
            // A caller's own type may not convert from a double, so subtract the difference tested in double.
            gap = (NumericsNumberHelper.SubtractSameSign(originX, (TX)(object)originY), 0);
            fromTested = (gap.Value - difference, 0);
        }
        else
        {
            return false;
        }

        if (!double.IsFinite(double.ScaleB(gap.Value, gap.Exponent)))
        {
            return false;
        }

        // A mean offset rounds too. That matters if one value is far from the others, which all have large offsets then.
        var restX = GetRemainder(x, centerX);
        var restY = GetRemainder(y, centerY);

        // A sample whose offsets are zero has no scale. Its exponent could scale the offsets of the other, or the distance
        // between the origins, down to zero.
        var hasOffsetX = centerX.MeanOffset != 0.0 || restX != 0.0;
        var hasOffsetY = centerY.MeanOffset != 0.0 || restY != 0.0;
        int? offsetExponent = hasOffsetX && hasOffsetY ? Math.Max(centerX.Exponent, centerY.Exponent)
            : hasOffsetX ? centerX.Exponent
            : hasOffsetY ? centerY.Exponent
            : null;
        var (estimate, estimateExponent) = AddOffsets(gap);
        var (distance, exponent) = double.IsFinite(difference) ? AddOffsets(fromTested) : (-difference, 0);
        result = (double.ScaleB(estimate, estimateExponent), distance, exponent);
        return true;

        (double Sum, int Exponent) AddOffsets((double Value, int Exponent) distance)
        {
            var distanceExponent = Math.ILogB(distance.Value) + distance.Exponent;
            var exponent = distance.Value == 0.0
                ? offsetExponent ?? 0
                : Math.Max(distanceExponent, offsetExponent ?? distanceExponent);

            var sum = Sum(
                double.ScaleB(distance.Value, distance.Exponent - exponent),
                double.ScaleB(centerX.MeanOffset, centerX.Exponent - exponent),
                -double.ScaleB(centerY.MeanOffset, centerY.Exponent - exponent),
                double.ScaleB(restX, centerX.Exponent - exponent),
                -double.ScaleB(restY, centerY.Exponent - exponent));

            return (sum, exponent);
        }

        static double GetRemainder<T>(ReadOnlySpan<T> values, SampleCenter<T, double> center)
            where T : struct, INumberBase<T>
        {
            var rest = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);

            foreach (var item in values)
            {
                rest.Add(center.GetDeviation(item));
            }

            return rest.GetSum() / values.Length;
        }
    }

    /// <summary>
    /// Does the same as <see cref="TryGetMeanDifference"/> if exact arithmetic can read only one of the types. It
    /// converts the other sample to <see cref="double"/> first.
    /// </summary>
    /// <returns><see langword="false"/> if a value is too large for that, or if <see cref="TryGetMeanDifference"/>
    /// returns it.</returns>
    private static bool TryGetMeanDifferenceInDouble<TX, TY>(
        ReadOnlySpan<TX> x,
        ReadOnlySpan<TY> y,
        double difference,
        out (double Estimate, double Distance, int Exponent) result)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        using var buffer = new PooledBuffer<double>(ExactUnits<TX>.IsExact ? y.Length : x.Length);
        var values = buffer.Values;
        result = default;

        return ExactUnits<TX>.IsExact
            ? TryConvert(y, values) && TryGetMeanDifference<TX, double>(x, values, difference, out result)
            : TryConvert(x, values) && TryGetMeanDifference<double, TY>(values, y, difference, out result);

        static bool TryConvert<T>(ReadOnlySpan<T> source, Span<double> destination)
            where T : struct, INumberBase<T>
        {
            for (var i = 0; i < source.Length; i++)
            {
                destination[i] = NumericsNumberHelper.ConvertInputChecked<T, double>(source[i]);

                if (!double.IsFinite(destination[i]))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Subtracts each pair again if a type is decimal and every difference is so small that converting it to
    /// <see cref="double"/> could round it. The new differences are divided by a power of two that brings the largest
    /// between one and two.
    /// </summary>
    /// <returns><see langword="false"/> if the differences stay as they were.</returns>
    private static bool TryScaleSmallDifferences<TX, TY>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, Span<double> differences, out int exponent)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        exponent = 0;

        if (!(NumericsNumberHelper.HasValuesBelowDouble<TX>() || NumericsNumberHelper.HasValuesBelowDouble<TY>())
            || !ExactUnits<TX>.IsExact
            || !ExactUnits<TY>.IsExact
            || !(Math.Abs(TensorPrimitives.MaxMagnitude<double>(differences)) < DoubleConstants.SmallestPreciseScale))
        {
            return false;
        }

        using var buffer = new PooledBuffer<int>(differences.Length);
        var exponents = buffer.Values;

        for (var i = 0; i < differences.Length; i++)
        {
            (differences[i], exponents[i]) = ExactUnits.GetDistance(x[i], y[i], 0.0);
        }

        exponent = ScaleToLargest(differences, exponents);
        return true;
    }

    /// <summary>
    /// Gives values that each have a power of two of their own the same one, which brings the largest between one and two.
    /// </summary>
    /// <returns>That power of two, or zero if every value is zero.</returns>
    private static int ScaleToLargest(Span<double> values, ReadOnlySpan<int> exponents)
    {
        int? largest = null;

        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] != 0.0)
            {
                var size = Math.ILogB(values[i]) + exponents[i];
                largest = Math.Max(largest ?? size, size);
            }
        }

        var exponent = largest ?? 0;

        for (var i = 0; i < values.Length; i++)
        {
            values[i] = double.ScaleB(values[i], exponents[i] - exponent);
        }

        return exponent;
    }

    /// <summary>
    /// Runs the paired test without rounding the differences if they are so close together that rounding them to
    /// <see cref="double"/> could change their spread. It subtracts the first difference from the others exactly, and adds
    /// it back to their mean.
    /// </summary>
    /// <param name="x">The first value of each pair.</param>
    /// <param name="y">The second value of each pair.</param>
    /// <param name="difference">The mean difference to test.</param>
    /// <param name="alternative">The alternative hypothesis.</param>
    /// <param name="differences">
    /// The rounded differences, divided by a power of two. If their spread is only rounding, they all become the same.
    /// </param>
    /// <param name="exponent">That power of two.</param>
    /// <param name="result">The result, if this method gives one.</param>
    /// <returns><see langword="false"/> if the rounded differences serve as well, or have no spread.</returns>
    private static bool TryTestCloseDifferences<TX, TY>(
        ReadOnlySpan<TX> x,
        ReadOnlySpan<TY> y,
        double difference,
        AlternativeHypothesis alternative,
        Span<double> differences,
        int exponent,
        out TTestResult result)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        result = default;

        if ((NumericsNumberHelper.ConvertsExactlyToDouble<TX>() && NumericsNumberHelper.ConvertsExactlyToDouble<TY>())
            || !ExactUnits<TX>.IsExact
            || !ExactUnits<TY>.IsExact
            || !AreClose(differences))
        {
            return false;
        }

        using var offsetBuffer = new PooledBuffer<double>(differences.Length);
        using var exponentBuffer = new PooledBuffer<int>(differences.Length);
        var offsets = offsetBuffer.Values;
        var exponents = exponentBuffer.Values;
        var origin = ExactUnits.GetGap(x[0], y[0]);

        for (var i = 0; i < offsets.Length; i++)
        {
            (offsets[i], exponents[i]) = ExactUnits.GetDistance(x[i], y[i], origin);
        }

        var offsetExponent = ScaleToLargest(offsets, exponents);

        if (!offsets.ContainsAnyExcept(0.0))
        {
            return false;
        }

        // These are equal or neighbors, so a double cannot show whether they differ.
        var smallest = TensorPrimitives.Min<double>(differences);
        var largest = TensorPrimitives.Max<double>(differences);

        if (largest <= double.BitIncrement(smallest) && CanComeFromRounding(x, y, offsets, offsetExponent))
        {
            // The difference that the pairs share can be either neighbor. If one is the value tested, there is no distance.
            var tested = double.ScaleB(difference, -exponent);
            differences.Fill(tested == smallest || tested == largest ? tested : differences[0]);
            return false;
        }

        var deviation = SampleVariance.Create<double>(offsets, offsets.Length - 1).GetStandardDeviation();
        var (mean, rest) = GetMean<double>(offsets, 1.0, isConstant: false);
        var (estimate, estimateExponent) = AddOffset(ExactUnits.GetDistance(x[0], y[0], 0.0));
        var (distance, distanceExponent) = double.IsFinite(difference)
            ? AddOffset(ExactUnits.GetDistance(x[0], y[0], difference))
            : (-difference, 0);

        result = CreateResult(
            distance,
            distanceExponent,
            deviation / Math.Sqrt(offsets.Length),
            offsetExponent,
            offsets.Length - 1,
            double.ScaleB(estimate, estimateExponent),
            alternative);
        return true;

        (double Sum, int Exponent) AddOffset((double Value, int Exponent) first)
        {
            var exponent = first.Value == 0.0
                ? offsetExponent
                : Math.Max(Math.ILogB(first.Value) + first.Exponent, offsetExponent);

            var sum = Sum(
                double.ScaleB(first.Value, first.Exponent - exponent),
                double.ScaleB(mean, offsetExponent - exponent),
                double.ScaleB(rest, offsetExponent - exponent));

            return (sum, exponent);
        }

        static bool AreClose(ReadOnlySpan<double> differences)
        {
            // Each difference rounds by at most 2⁻⁵³ of its size, so at this ratio the spread changes by a share of about 2⁻³³.
            // Exact arithmetic takes many times as long, so leave it to samples that are closer together.
            const double Ratio = 1.0 / (1L << 20);

            var first = differences[0];
            var limit = Math.Abs(first) * Ratio;

            if (first == 0.0 || !double.IsFinite(first))
            {
                return false;
            }

            // A double holds these whole numbers exactly.
            if (ExactUnits<TX>.IsIntegerType && ExactUnits<TY>.IsIntegerType && Math.Abs(first) < 1L << 52)
            {
                return false;
            }

            // Most samples leave this loop at their second pair.
            foreach (var item in differences)
            {
                if (!(Math.Abs(item - first) <= limit))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Gets whether all the pairs could have had one difference before their values were rounded to their types. That is so
    /// for thirds, and for decimals paired with the nearest doubles.
    /// </summary>
    /// <param name="x">The first value of each pair.</param>
    /// <param name="y">The second value of each pair.</param>
    /// <param name="offsets">How far each difference is from the first, divided by a power of two.</param>
    /// <param name="exponent">That power of two.</param>
    private static bool CanComeFromRounding<TX, TY>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, ReadOnlySpan<double> offsets, int exponent)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        // Subtracting one number from every value cannot give them a spread, whatever it rounded.
        if (HasOneValue(x) || HasOneValue(y))
        {
            return false;
        }

        // Two values a whole unit apart cannot have been the same. This keeps the rounding here from hiding that.
        const double JustUnderOne = 1.0 - (1.0 / (1L << 40));

        var lowest = double.NegativeInfinity;
        var highest = double.PositiveInfinity;

        for (var i = 0; i < offsets.Length; i++)
        {
            var rounding = (GetRounding(x[i], exponent) + GetRounding(y[i], exponent)) * JustUnderOne;
            lowest = Math.Max(lowest, offsets[i] - rounding);
            highest = Math.Min(highest, offsets[i] + rounding);

            if (lowest > highest)
            {
                return false;
            }
        }

        return true;

        static bool HasOneValue<T>(ReadOnlySpan<T> values)
            where T : struct, INumberBase<T>
        {
            foreach (var item in values)
            {
                if (item != values[0])
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Gets half a unit in the last digit that a type can hold for a value, divided by a power of two. This is the most that
    /// the value can have rounded by. An integer or zero counts as exact.
    /// </summary>
    private static double GetRounding<T>(T value, int exponent)
        where T : struct, INumberBase<T>
    {
        if (ExactUnits<T>.IsIntegerType || T.IsZero(value))
        {
            return 0.0;
        }

        if (NumericsNumberHelper.IsDecimalFloatingPoint<T>())
        {
            var (digits, smallest) = NumericsNumberHelper.IsDecimal32<T>() ? (7, -101)
                : NumericsNumberHelper.IsDecimal64<T>() ? (16, -398)
                : (34, -6176);
            var place = Math.Max(Decimal128.ILogB(NumericsNumberHelper.ConvertToDecimal128(value)) + 1 - digits, smallest);
            var unit = ExactUnits.GetDistance(Decimal128.ScaleB(Decimal128.One, place), Decimal128.Zero, 0.0);
            return double.ScaleB(unit.Value, unit.Exponent - 1 - exponent);
        }

        var magnitude = Math.Abs(NumericsNumberHelper.ConvertInputChecked<T, double>(value));

        if (typeof(T) == typeof(decimal))
        {
            // It has at most 28 places, and fewer if its digits would then not fit in 96 bits.
            var unit = 1e-28;

            while (magnitude > unit * (double)decimal.MaxValue)
            {
                unit *= 10.0;
            }

            return double.ScaleB(unit, -1 - exponent);
        }

        // The number of bits, and the power of two of the smallest normal number.
        var (bits, normal) = Is<double>() ? (53, -1022)
            : Is<float>() ? (24, -126)
            : Is<BFloat16>() ? (8, -126)
            : (11, -14);
        return double.ScaleB(1.0, Math.Max(Math.ILogB(magnitude), normal) - bits - exponent);

        static bool Is<TFloat>()
            where TFloat : struct, IBinaryFloatingPointIeee754<TFloat>, IMinMaxValue<TFloat>
        {
            return typeof(T) == typeof(TFloat) || typeof(T) == typeof(NaFloat<TFloat>);
        }
    }

    /// <summary>Gets the scaled difference of each pair, and whether they are all finite.</summary>
    private static bool TryGetDifferences<TX, TY>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, double scale, Span<double> differences)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        // These have a loop of their own because the compiler limits how much it inlines into one. More branches in the
        // loop below made some other types take many times as long, even though they never reach those branches.
        if (NumericsNumberHelper.IsNarrowDecimal<TX>()
            || NumericsNumberHelper.IsNarrowDecimal<TY>()
            || (typeof(TX) != typeof(TY)
                && !(NumericsNumberHelper.ConvertsExactlyToDouble<TX>()
                    && NumericsNumberHelper.ConvertsExactlyToDouble<TY>())))
        {
            return TryGetMixedDifferences(x, y, scale, differences);
        }

        var isFinite = true;

        for (var i = 0; i < differences.Length; i++)
        {
            differences[i] = GetDifference(x[i], y[i], scale);
            isFinite &= double.IsFinite(differences[i]);
        }

        if (isFinite && !NumericsNumberHelper.ConvertsExactlyToDouble<TX>())
        {
            SubtractExactlyIfClose(x, y, scale, differences);
        }

        return isFinite;
    }

    /// <summary>
    /// Gets the same as <see cref="TryGetDifferences"/> for two types of which one can round when it becomes a
    /// <see cref="double"/>, and for one or two types that are <see cref="Decimal32"/> or <see cref="Decimal64"/>, with
    /// or without NA.
    /// </summary>
    private static bool TryGetMixedDifferences<TX, TY>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, double scale, Span<double> differences)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        var isFinite = true;

        for (var i = 0; i < differences.Length; i++)
        {
            differences[i] = GetMixedDifference(x[i], y[i], scale);
            isFinite &= double.IsFinite(differences[i]);
        }

        if (isFinite)
        {
            SubtractExactlyIfClose(x, y, scale, differences);
        }

        return isFinite;
    }

    /// <summary>
    /// Subtracts each pair again and rounds each difference once, if rounding could decide how much the differences
    /// spread. Otherwise pairs with one difference could seem to have several.
    /// </summary>
    private static void SubtractExactlyIfClose<TX, TY>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, double scale, Span<double> differences)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        if (NeedsExactDifferences(x, y, scale, differences))
        {
            for (var i = 0; i < differences.Length; i++)
            {
                differences[i] = ExactUnits.Subtract(x[i], y[i], scale);
            }
        }
    }

    private static bool NeedsExactDifferences<TX, TY>(
        ReadOnlySpan<TX> x, ReadOnlySpan<TY> y, double scale, ReadOnlySpan<double> differences)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        // The difference from a Decimal64 is the nearest double already.
        if (NumericsNumberHelper.IsDecimal64<TX>()
            || NumericsNumberHelper.IsDecimal64<TY>()
            || !ExactUnits<TX>.IsExact
            || !ExactUnits<TY>.IsExact)
        {
            return false;
        }

        // Values of opposite signs can convert to double before they add. A decimal rounds several times on the way, so
        // two results that should be equal can differ by almost this share of them.
        const double Rounding = 1.0 / (1L << 49);

        var first = differences[0];
        var tolerance = Math.Max(
            Rounding * Math.Abs(first), Math.Max(GetRounding<TX, TY>(x), GetRounding<TY, TX>(y)) * scale);
        var isSame = true;

        // Most samples leave this loop at their second pair.
        foreach (var item in differences)
        {
            if (Math.Abs(item - first) >= tolerance)
            {
                return false;
            }

            isSame &= item == first;
        }

        // These subtract before they convert, so results that are the same need no second look.
        var isSubtractedFirst = typeof(TX) == typeof(TY)
            ? !HasOppositeSigns(x, y)
            : ExactUnits<TX>.IsIntegerType == ExactUnits<TY>.IsIntegerType
                && !NumericsNumberHelper.IsComputedInDouble<TX>()
                && !NumericsNumberHelper.IsComputedInDouble<TY>();

        return !isSame || !isSubtractedFirst;

        static bool HasOppositeSigns(ReadOnlySpan<TX> x, ReadOnlySpan<TY> y)
        {
            for (var i = 0; i < x.Length; i++)
            {
                if (TX.IsNegative(x[i]) != TY.IsNegative(y[i]))
                {
                    return true;
                }
            }

            return false;
        }

        // Gets 2⁵³ times the most that a double can round by when it becomes the other type.
        static double GetRounding<T, TOther>(ReadOnlySpan<T> values)
            where T : struct, INumberBase<T>
        {
            var isDecimal = typeof(TOther) == typeof(decimal);
            if (!NumericsNumberHelper.IsComputedInDouble<T>()
                || !(isDecimal || NumericsNumberHelper.IsDecimalFloatingPoint<TOther>()))
            {
                return 0.0;
            }

            // A decimal has at least 28 digits but at most 28 places, so it rounds a smaller double by as much as this.
            var magnitude = isDecimal ? 0.1 : 0.0;

            foreach (var item in values)
            {
                magnitude = Math.Max(magnitude, Math.Abs(NumericsNumberHelper.ConvertInputChecked<T, double>(item)));
            }

            // Half a unit in the last of 28 or 34 digits is at most this share of the value.
            return (1L << 53) * (isDecimal ? 5e-28 : 5e-34) * magnitude;
        }
    }

    /// <summary>Gets the scaled difference between two values, which can be of different types.</summary>
    internal static double GetDifference<TX, TY>(TX x, TY y, double scale)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        // A difference between complex numbers can be real when they are not.
        if (typeof(TX) == typeof(TY)
            && !NumericsNumberHelper.ConvertsExactlyToDouble<TX>()
            && (TX)(object)y is var other
            && TX.IsRealNumber(x)
            && TX.IsRealNumber(other)
            && TX.IsNegative(x) == TX.IsNegative(other))
        {
            var difference = NumericsNumberHelper.SubtractSameSign(x, other) * scale;

            if (double.IsFinite(difference))
            {
                return difference;
            }
        }

        var origin = NumericsNumberHelper.ConvertInputChecked<TY, double>(y);
        var distance = NumericsNumberHelper.GetDistance(x, origin, scale);

        return NumericsNumberHelper.ConvertsExactlyToDouble<TY>()
            ? distance
            : distance - NumericsNumberHelper.GetDistance(y, origin, scale);
    }

    /// <summary>
    /// Gets the same as <see cref="GetDifference"/> for the types that <see cref="TryGetMixedDifferences"/> takes.
    /// </summary>
    private static double GetMixedDifference<TX, TY>(TX x, TY y, double scale)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        // Each of these ways subtracts one value from the other, so equal values give zero and either order gives the
        // same answer. Two distances from an origin round twice, which could separate equal values or give pairs with
        // one difference a spread.
        if (NumericsNumberHelper.IsDecimal64<TX>())
        {
            var value = NumericsNumberHelper.ConvertInputChecked<TX, Decimal64>(x);

            if (NumericsNumberHelper.TryGetNearestDifference(value, y, scale, out var nearest))
            {
                return nearest;
            }
        }
        else if (NumericsNumberHelper.IsDecimal64<TY>())
        {
            var value = NumericsNumberHelper.ConvertInputChecked<TY, Decimal64>(y);

            if (NumericsNumberHelper.TryGetNearestDifference(value, x, scale, out var nearest))
            {
                return -nearest;
            }
        }

        var fast = GetFastDifference(x, y, scale);

        if (double.IsFinite(fast))
        {
            return fast;
        }

        if (NumericsNumberHelper.FitsDecimal128<TX>() && NumericsNumberHelper.FitsDecimal128<TY>())
        {
            var difference = NumericsNumberHelper.SubtractInDecimal128(x, y) * scale;

            // Finite values of opposite signs can be too far apart for a double unless they are scaled first.
            return double.IsInfinity(difference)
                ? NumericsNumberHelper.SubtractInDecimal128(x, y, scale)
                : difference;
        }

        if (!TX.IsFinite(x) || !TY.IsFinite(y))
        {
            return NumericsNumberHelper.ConvertInputChecked<TX, double>(x)
                - NumericsNumberHelper.ConvertInputChecked<TY, double>(y);
        }

        // The caller's own type may convert only to a double.
        return ExactUnits<TX>.IsExact && ExactUnits<TY>.IsExact
            ? ExactUnits.Subtract(x, y, scale)
            : GetDifference(x, y, scale);
    }

    /// <summary>Gets the same as <see cref="GetMixedDifference"/> if one of the faster ways applies.</summary>
    /// <returns>A difference that is not finite if none applies.</returns>
    private static double GetFastDifference<TX, TY>(TX x, TY y, double scale)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        if (typeof(TX) == typeof(TY))
        {
            // Two values of the same sign need no wider type.
            var other = (TX)(object)y;
            return TX.IsNegative(x) == TX.IsNegative(other)
                ? NumericsNumberHelper.SubtractSameSign(x, other) * scale
                : double.NaN;
        }

        if (ExactUnits<TX>.IsIntegerType && ExactUnits<TY>.IsIntegerType)
        {
            // The difference between two numbers below this limit fits in an Int128 too.
            const double Limit = 1e38 / 2;

            return TryGetInt128(x, Limit, out var first) && TryGetInt128(y, Limit, out var second)
                ? (double)(first - second) * scale
                : double.NaN;
        }

        // The distance from a double needs no conversion from double to Decimal128, which is slow.
        if (TryGetExactDouble(x, out var exactX))
        {
            return -NumericsNumberHelper.GetDistance(y, exactX, scale);
        }

        if (TryGetExactDouble(y, out var exactY))
        {
            return NumericsNumberHelper.GetDistance(x, exactY, scale);
        }

        // Decimal128 has 34 digits, so it holds every integer below this limit. A longer integer converts to it by way
        // of Int128, which takes less time than counting its units. Two types that both fit need no Int128, and the
        // other type might not convert at all.
        const double DecimalLimit = 1e33;
        var fitsX = NumericsNumberHelper.FitsDecimal128<TX>();
        var fitsY = NumericsNumberHelper.FitsDecimal128<TY>();

        return !fitsX && fitsY && TryGetInt128(x, DecimalLimit, out var wholeX)
                ? NumericsNumberHelper.SubtractInDecimal128(wholeX, y) * scale
            : fitsX && !fitsY && TryGetInt128(y, DecimalLimit, out var wholeY)
                ? NumericsNumberHelper.SubtractInDecimal128(x, wholeY) * scale
            : double.NaN;

        static bool TryGetExactDouble<T>(T item, out double value)
            where T : struct, INumberBase<T>
        {
            if (NumericsNumberHelper.ConvertsExactlyToDouble<T>())
            {
                value = NumericsNumberHelper.ConvertInputChecked<T, double>(item);
                return true;
            }

            // An integer rounds only if it is larger than 2⁵³, and then never to less than that.
            value = ExactUnits<T>.IsIntegerType ? NumericsNumberHelper.ConvertInputChecked<T, double>(item) : double.NaN;
            return Math.Abs(value) < 1L << 53;
        }

        static bool TryGetInt128<T>(T item, double limit, out Int128 value)
            where T : struct, INumberBase<T>
        {
            value = Int128.Zero;
            return ExactUnits<T>.IsIntegerType
                && Math.Abs(NumericsNumberHelper.ConvertInputChecked<T, double>(item)) < limit
                && INumberConversion<T>.ToChecked(item, out value);
        }
    }

    /// <summary>Adds values that can nearly cancel.</summary>
    private static double Sum(params ReadOnlySpan<double> values)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);

        foreach (var value in values)
        {
            sum.Add(value);
        }

        return sum.GetSum();
    }

#pragma warning restore RS0026
}
