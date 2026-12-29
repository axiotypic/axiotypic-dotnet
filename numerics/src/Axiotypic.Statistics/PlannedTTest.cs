// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// A t-test that has not been run yet. It gives the chance that the test finds an effect of a given size, and the size that
/// a study needs.
/// </summary>
/// <remarks>
/// <para>
/// An effect is the true difference from the value that the test compares with, in the units of the data. A size is the
/// number of values, of pairs, or of values in each of two groups. The calculations assume independent values from normal
/// populations, and that the standard deviation is right. Both it and the effect are guesses, so compare the results for
/// several values of each.
/// </para>
/// <para>
/// Choose the effect from other evidence or from what would matter in practice. Do not use the estimate of a study to get
/// the power of the same study. That number only restates the p-value. See Hoenig and Heisey,
/// <see href="https://doi.org/10.1198/000313001300339897">The abuse of power</see> (2001).
/// </para>
/// <para>
/// The statistic of a t-test has a <see cref="NoncentralStudentTDistribution"/>, so these results are exact and not
/// approximations for large samples.
/// </para>
/// </remarks>
/// <example>
/// Scores have a standard deviation of 10 points, and a gain of 5 would matter.
/// <code>
/// using Axiotypic.Statistics;
///
/// var test = PlannedTTest.TwoSample(standardDeviation: 10);
/// double power = test.GetPower(size: 64, effect: 5);           // 0.801
/// int? people = test.FindSize(target: 0.9, effect: 5).Size;    // 86 in each group
/// double detectable = test.FindEffect(size: 40, target: 0.8);  // 6.34 points
/// </code>
/// In F#:
/// <code language="fsharp">
/// open Axiotypic.Statistics
///
/// let test = PlannedTTest.TwoSample(standardDeviation = 10.0)
/// let power = test.GetPower(64, 5.0)            // 0.801
/// let people = test.FindSize(0.9, 5.0).Size     // 86 in each group
/// let detectable = test.FindEffect(40, 0.8)     // 6.34 points
/// </code>
/// </example>
public sealed class PlannedTTest
{
    // The largest noncentrality that the distribution accepts. Any test here finds so large an effect.
    private const double LargestNoncentrality = 1e15;

    private const int DefaultLargestSize = 1_000_000;

    private readonly string _name;
    private readonly int _groups;

    private PlannedTTest(string name, int groups, double standardDeviation, AlternativeHypothesis alternative, double level)
    {
        ValidatePositive(standardDeviation, nameof(standardDeviation));
        StudentTInference.Validate(alternative);
        ValidateTestLevel(level);
        (_name, _groups) = (name, groups);
        (StandardDeviation, Alternative, Level) = (standardDeviation, alternative, level);
    }

    /// <summary>
    /// Gets the standard deviation that the plan assumes for each population or, for pairs, for their differences.
    /// </summary>
    public double StandardDeviation { get; }

    /// <summary>Gets the alternative hypothesis.</summary>
    public AlternativeHypothesis Alternative { get; }

    /// <summary>Gets the p-value at or below which the result counts as significant.</summary>
    public double Level { get; }

    /// <summary>Plans <c>TTest.OneSample</c>, which compares the mean of a population with a fixed value.</summary>
    /// <param name="standardDeviation">The standard deviation of the population.</param>
    /// <param name="alternative">The alternative hypothesis.</param>
    /// <param name="level">The significance level. A p-value at or below it counts as significant.</param>
    /// <exception cref="ArgumentOutOfRangeException">The standard deviation is not positive and finite, the alternative is
    /// not a named one, or the level is not from 1e-12 to 0.5, exclusive of 0.5.</exception>
    public static PlannedTTest OneSample(
        double standardDeviation, AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided, double level = 0.05)
    {
        return new PlannedTTest("One-sample", 1, standardDeviation, alternative, level);
    }

    /// <summary>Plans <c>TTest.Paired</c>, which tests the mean difference between the values of each pair.</summary>
    /// <remarks>
    /// If both values have standard deviation s and correlation r, their difference has standard deviation s √(2 (1 - r)).
    /// </remarks>
    /// <param name="standardDeviation">The standard deviation of the differences, not of the values.</param>
    /// <param name="alternative">The alternative hypothesis.</param>
    /// <param name="level">The significance level. A p-value at or below it counts as significant.</param>
    /// <exception cref="ArgumentOutOfRangeException">The standard deviation is not positive and finite, the alternative is
    /// not a named one, or the level is not from 1e-12 to 0.5, exclusive of 0.5.</exception>
    public static PlannedTTest Paired(
        double standardDeviation, AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided, double level = 0.05)
    {
        return new PlannedTTest("Paired", 1, standardDeviation, alternative, level);
    }

    /// <summary>
    /// Plans <c>TTest.TwoSample</c> with <c>equalVariances: true</c>, which compares the means of two independent groups of
    /// the same size.
    /// </summary>
    /// <remarks>
    /// Without <c>equalVariances</c> that method runs Welch's test, which has less power when the two populations do have
    /// the same variance. For a two-sided test at the 5% level the loss is at most 2.9 percentage points with 5 in
    /// each group, 0.6 with 10 and 0.13 with 20. Smaller groups lose much more, up to 11 points with 3 and 33 with 2.
    /// </remarks>
    /// <param name="standardDeviation">The standard deviation of each population.</param>
    /// <param name="alternative">The alternative hypothesis about the mean of the first group minus that of the second.</param>
    /// <param name="level">The significance level. A p-value at or below it counts as significant.</param>
    /// <exception cref="ArgumentOutOfRangeException">The standard deviation is not positive and finite, the alternative is
    /// not a named one, or the level is not from 1e-12 to 0.5, exclusive of 0.5.</exception>
    public static PlannedTTest TwoSample(
        double standardDeviation, AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided, double level = 0.05)
    {
        return new PlannedTTest("Two-sample", 2, standardDeviation, alternative, level);
    }

    /// <summary>
    /// Gets what to expect from a study whose standard error is known, for an effect that comes from other evidence.
    /// </summary>
    /// <remarks>
    /// Use this to judge a published result. The effect must not be the study's own estimate, because the answer would then
    /// only restate its p-value. See Gelman and Carlin,
    /// <see href="https://doi.org/10.1177/1745691614551642">Beyond power calculations</see> (2014).
    /// </remarks>
    /// <param name="effect">The true effect that you assume, in the same units as the standard error. It is not a multiple
    /// of the standard error.</param>
    /// <param name="standardError">The standard error of the estimate.</param>
    /// <param name="degreesOfFreedom">The degrees of freedom of the test, which are infinite for a test that uses the normal
    /// distribution.</param>
    /// <param name="alternative">The alternative hypothesis.</param>
    /// <param name="level">The significance level. A p-value at or below it counts as significant.</param>
    /// <exception cref="ArgumentOutOfRangeException">The effect is not finite, the standard error is not positive and
    /// finite, there is less than one degree of freedom, the alternative is not a named one, or the level is not from 1e-12
    /// to 0.5, exclusive of 0.5.</exception>
    /// <example>
    /// A study reported a difference with a standard error of 8.1 points, and other evidence suggests that the true one is
    /// about 2 points.
    /// <code>
    /// var published = PlannedTTest.FromStandardError(effect: 2, standardError: 8.1);
    /// double wrongSign = published.WrongSignRate;    // 0.24
    /// double exaggeration = published.Exaggeration;  // 9.5
    /// </code>
    /// In F#:
    /// <code language="fsharp">
    /// let published = PlannedTTest.FromStandardError(effect = 2.0, standardError = 8.1)
    /// let wrongSign = published.WrongSignRate    // 0.24
    /// let exaggeration = published.Exaggeration  // 9.5
    /// </code>
    /// </example>
    public static PlannedTTestResult FromStandardError(
        double effect,
        double standardError,
        double degreesOfFreedom = double.PositiveInfinity,
        AlternativeHypothesis alternative = AlternativeHypothesis.TwoSided,
        double level = 0.05)
    {
        ValidateEffect(effect);
        ValidatePositive(standardError, nameof(standardError));

        if (!(degreesOfFreedom >= 1.0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(degreesOfFreedom), degreesOfFreedom, "There must be at least one degree of freedom.");
        }

        StudentTInference.Validate(alternative);
        ValidateTestLevel(level);
        var rule = new Rule(degreesOfFreedom, alternative, level);
        var test = Describe("Estimate with a known standard error", alternative, level);
        return rule.GetResult(test, null, effect, standardError, effect / standardError);
    }

    /// <summary>Gets the chance that the test is significant if the effect is the given one.</summary>
    /// <remarks>
    /// A two-sided test can be significant in the wrong direction, and this counts that too. With no effect, the result is
    /// the level.
    /// </remarks>
    /// <param name="size">The number of values, of pairs, or of values in each group. It is at least two.</param>
    /// <param name="effect">The true difference from the value tested, in the units of the data.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than two, or the effect is not finite.</exception>
    public double GetPower(int size, double effect)
    {
        ValidateSize(size, nameof(size));
        ValidateEffect(effect);
        return GetRule(size).GetPower(GetShift(size, effect));
    }

    /// <summary>
    /// Gets the power, the chance that a significant estimate has the wrong sign, and how much a significant estimate
    /// exaggerates the effect on average.
    /// </summary>
    /// <param name="size">The number of values, of pairs, or of values in each group. It is at least two.</param>
    /// <param name="effect">The true difference from the value tested, in the units of the data.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than two, or the effect is not finite.</exception>
    public PlannedTTestResult GetResult(int size, double effect)
    {
        ValidateSize(size, nameof(size));
        ValidateEffect(effect);
        return GetRule(size).GetResult(
            ToString(), size, effect, GetStandardError(size), GetShift(size, effect));
    }

    /// <summary>
    /// Gets the chance that the confidence interval for the effect is no wider than <paramref name="width"/>. Its level is
    /// one minus the level of the test.
    /// </summary>
    /// <remarks>The effect does not matter, because the width depends only on the spread of the sample.</remarks>
    /// <param name="size">The number of values, of pairs, or of values in each group. It is at least two.</param>
    /// <param name="width">The distance from one end of the interval to the other, in the units of the data.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than two, or the width is not positive and
    /// finite.</exception>
    /// <exception cref="InvalidOperationException">The test is one-sided, so its interval has no second end.</exception>
    public double GetProbabilityOfWidth(int size, double width)
    {
        ValidateSize(size, nameof(size));
        ValidatePositive(width, nameof(width));

        if (Alternative != AlternativeHypothesis.TwoSided)
        {
            throw new InvalidOperationException("The interval of a one-sided test has only one end. Plan a two-sided test.");
        }

        // The width is 2 t s √(k / n), and ν s² / σ² has a chi-squared distribution.
        var rule = GetRule(size);
        var ratio = 0.5 * GetShift(size, width) / rule.Critical;
        if (rule.DegreesOfFreedom == 1.0)
        {
            // Here s / σ is the size of a standard normal value. The square of a small ratio can round to zero.
            return new HalfNormalDistribution(1.0).CumulativeProbability(ratio);
        }

        return new ChiSquaredDistribution(rule.DegreesOfFreedom).CumulativeProbability(rule.DegreesOfFreedom * ratio * ratio);
    }

    /// <summary>Finds the smallest effect that the test finds with the given chance.</summary>
    /// <returns>The effect in the units of the data. It is negative if the alternative is <c>Less</c>. For a two-sided test
    /// it is positive, and the effect of the same size in the other direction has the same power.</returns>
    /// <param name="size">The number of values, of pairs, or of values in each group. It is at least two.</param>
    /// <param name="target">The chance of a significant result, such as 0.8.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than two, or the target is not between the level and
    /// one.</exception>
    public double FindEffect(int size, double target)
    {
        ValidateSize(size, nameof(size));
        ValidateTarget(target, Level);

        var rule = GetRule(size);
        var sign = Alternative == AlternativeHypothesis.Less ? -1.0 : 1.0;

        // Power rises with the effect, from the level at zero.
        var upper = 1.0;
        while (rule.GetPower(sign * upper) < target && upper < LargestNoncentrality)
        {
            upper *= 2.0;
        }

        var root = RootFinding.Brent(shift => rule.GetPower(sign * shift) - target, 0.0, upper);
        return sign * GetEffect(size, root.X);
    }

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them. Here a
    // number or a distribution as the second argument separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Finds the smallest study in which the test finds an effect with the given chance.</summary>
    /// <param name="target">The chance of a significant result, such as 0.8.</param>
    /// <param name="effect">The true difference from the value tested, in the units of the data.</param>
    /// <param name="largestSize">The largest size to consider.</param>
    /// <returns>The size and its power. If there is no size, <see cref="PlannedSize.Status"/> says why. Either the largest one
    /// is too small, or the target is out of reach. It is out of reach if the effect is zero, or in the direction that a
    /// one-sided test does not look for.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The target is not between the level and one, the effect is not finite,
    /// or the largest size is less than two.</exception>
    public PlannedSize FindSize(double target, double effect, int largestSize = DefaultLargestSize)
    {
        ValidateTarget(target, Level);
        ValidateEffect(effect);
        ValidateSize(largestSize, nameof(largestSize));

        // In the wrong direction, or with no effect, the power never exceeds the level.
        var isReachable = Alternative == AlternativeHypothesis.TwoSided ? effect != 0.0
            : Alternative == AlternativeHypothesis.Greater ? effect > 0.0
            : effect < 0.0;
        var (size, probability) = Search(target, isReachable, size => GetPower(size, effect), largestSize);

        return new PlannedSize
        {
            Test = ToString(),
            Target = target,
            Effect = effect,
            Status = GetStatus(size, isReachable),
            Size = size,
            Probability = probability,
            Ceiling = isReachable ? 1.0 : Level,
            LargestSize = largestSize,
        };
    }

    /// <summary>
    /// Finds the smallest study with the given <see cref="GetProbabilityOfSuccess">probability of success</see>.
    /// </summary>
    /// <remarks>
    /// This probability has a <see cref="PlannedSize.Ceiling"/>. However large the study, it cannot succeed if the effect
    /// does not have the direction and the size that count. A target that is usual for power, such as 0.8, can therefore
    /// need a far larger study here, or be out of reach. To reach an average power of 0.8 over the effects that count, use
    /// 0.8 times the probability of such an effect as the target.
    /// </remarks>
    /// <param name="target">The probability of success to reach.</param>
    /// <param name="effects">How plausible each effect is before the study.</param>
    /// <param name="largestSize">The largest size to consider.</param>
    /// <param name="relevant">The smallest effect that counts as a success.</param>
    /// <returns>The size and its probability of success. If there is no size, <see cref="PlannedSize.Status"/> says whether
    /// the largest one is too small or the target is out of reach.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="effects"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The target is not between zero and one, the relevant effect is not
    /// finite or has the wrong sign, or the largest size is less than two.</exception>
    /// <exception cref="InvalidOperationException">The test is two-sided.</exception>
    public PlannedSize FindSize(
        double target, ContinuousDistribution effects, int largestSize = DefaultLargestSize, double relevant = 0.0)
    {
        var ceiling = GetCeiling(effects, relevant);
        ValidateTarget(target, 0.0);
        ValidateSize(largestSize, nameof(largestSize));
        var isReachable = target < ceiling;
        var (size, probability) = Search(
            target, isReachable, size => GetAveragePower(size, effects, ceiling), largestSize);

        return new PlannedSize
        {
            Test = ToString(),
            Target = target,
            Effects = effects,
            Relevant = relevant,
            Status = GetStatus(size, isReachable),
            Size = size,
            Probability = probability,
            Ceiling = ceiling,
            LargestSize = largestSize,
        };
    }

#pragma warning restore RS0026

    /// <summary>
    /// Gets the probability that the effect is one that counts and that the test is significant, when the effect itself is
    /// uncertain.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This averages the power over the distribution of the effect, from the <paramref name="relevant"/> effect outward. It
    /// is the integral of power(θ) p(θ) over those effects θ, where p is their density. Authors use the names "assurance" and
    /// "probability of success" for this and for other averages. Kunzmann and others,
    /// <see href="https://doi.org/10.1080/00031305.2021.1901782">A review of Bayesian perspectives on sample size derivation
    /// for confirmatory trials</see> (2021), compare them.
    /// </para>
    /// <para>
    /// The test must be one-sided. A two-sided test can be significant in either direction, and only one of them is a
    /// success. To keep its limits, plan a one-sided test at half its level.
    /// </para>
    /// </remarks>
    /// <param name="size">The number of values, of pairs, or of values in each group. It is at least two.</param>
    /// <param name="effects">How plausible each effect is before the study, in the units of the data.</param>
    /// <param name="relevant">The smallest effect that counts as a success. It is negative or zero if the alternative is
    /// <c>Less</c>, where effects at or below it count.</param>
    /// <exception cref="ArgumentNullException"><paramref name="effects"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than two, or the relevant effect is not finite or has
    /// the wrong sign.</exception>
    /// <exception cref="InvalidOperationException">The test is two-sided.</exception>
    /// <example>
    /// The gain could be anywhere around 5 points. The standard deviation of 3 says how uncertain it is.
    /// <code>
    /// using Axiotypic.Statistics;
    /// using Axiotypic.Statistics.Distributions;
    ///
    /// var test = PlannedTTest.TwoSample(10, AlternativeHypothesis.Greater, level: 0.025);
    /// var gain = new NormalDistribution(5, 3);
    /// double success = test.GetProbabilityOfSuccess(64, gain);  // 0.667, but the power for a gain of 5 is 0.801
    /// int? people = test.FindSize(0.8, gain).Size;              // 148, but 64 for a gain of 5
    /// </code>
    /// In F#:
    /// <code language="fsharp">
    /// open Axiotypic.Statistics
    /// open Axiotypic.Statistics.Distributions
    ///
    /// let test = PlannedTTest.TwoSample(10.0, AlternativeHypothesis.Greater, level = 0.025)
    /// let gain = NormalDistribution(5.0, 3.0)
    /// let success = test.GetProbabilityOfSuccess(64, gain)  // 0.667, but the power for a gain of 5 is 0.801
    /// let people = test.FindSize(0.8, gain).Size            // 148, but 64 for a gain of 5
    /// </code>
    /// </example>
    public double GetProbabilityOfSuccess(int size, ContinuousDistribution effects, double relevant = 0.0)
    {
        ValidateSize(size, nameof(size));
        return GetAveragePower(size, effects, GetCeiling(effects, relevant));
    }

    /// <summary>Describes the test, its direction, its level and the standard deviation.</summary>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Describe($"{_name} t-test", Alternative, Level)}, standard deviation {StandardDeviation}");
    }

    private static string Describe(string test, AlternativeHypothesis alternative, double level)
    {
        var direction = alternative switch
        {
            AlternativeHypothesis.Greater => "one-sided (greater)",
            AlternativeHypothesis.Less => "one-sided (less)",
            _ => "two-sided",
        };

        return string.Create(CultureInfo.InvariantCulture, $"{test}, {direction}, level {level}");
    }

    /// <summary>
    /// Finds the first size at which a probability that rises with the size reaches the target. If none does, gives the
    /// probability at the largest one.
    /// </summary>
    private static (int? Size, double Probability) Search(
        double target, bool isReachable, Func<int, double> getProbability, int largestSize)
    {
        var (low, high) = (1, 2);
        var probability = getProbability(isReachable ? high : largestSize);

        while (isReachable && probability < target && high < largestSize)
        {
            low = high;
            high = (int)Math.Min(largestSize, 2L * high);
            probability = getProbability(high);
        }

        if (!isReachable || probability < target)
        {
            return (null, probability);
        }

        while (high - low > 1)
        {
            var middle = low + ((high - low) / 2);
            var atMiddle = getProbability(middle);
            if (atMiddle >= target)
            {
                (high, probability) = (middle, atMiddle);
            }
            else
            {
                low = middle;
            }
        }

        return (high, probability);
    }

    private static PlannedSizeStatus GetStatus(int? size, bool isReachable)
    {
        return size is not null ? PlannedSizeStatus.Found
            : isReachable ? PlannedSizeStatus.LargestSizeTooSmall
            : PlannedSizeStatus.OutOfReach;
    }

    private static void ValidateSize(int size, string name)
    {
        if (size < 2)
        {
            throw new ArgumentOutOfRangeException(name, size, "The size must be at least two.");
        }
    }

    private static void ValidateEffect(double effect)
    {
        if (!double.IsFinite(effect))
        {
            throw new ArgumentOutOfRangeException(nameof(effect), effect, "The effect must be finite.");
        }
    }

    private static void ValidatePositive(double value, string name)
    {
        if (!(value > 0.0 && double.IsFinite(value)))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be positive and finite.");
        }
    }

    private static void ValidateTestLevel(double level)
    {
        // With one degree of freedom, a smaller level would need an effect beyond the range of the distribution.
        if (level is not (>= 1e-12 and < 0.5))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The level must be at least 1e-12 and below 0.5.");
        }
    }

    private static void ValidateTarget(double target, double lowest)
    {
        if (!(target > lowest && target < 1.0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(target), target, $"The target must be above {lowest.ToString(CultureInfo.InvariantCulture)} and below one.");
        }
    }

    private double GetStandardError(int size)
    {
        return StandardDeviation * Math.Sqrt((double)_groups / size);
    }

    /// <summary>
    /// Gets an effect in standard errors. It divides by the standard deviation first, because a tiny standard error can
    /// round to zero.
    /// </summary>
    private double GetShift(int size, double effect)
    {
        return effect / StandardDeviation * Math.Sqrt((double)size / _groups);
    }

    /// <summary>Gets the effect that is the given number of standard errors.</summary>
    private double GetEffect(int size, double shift)
    {
        return shift / Math.Sqrt((double)size / _groups) * StandardDeviation;
    }

    private Rule GetRule(int size)
    {
        return new Rule(_groups * (size - 1.0), Alternative, Level);
    }

    /// <summary>Checks the arguments that describe the effect, and gets the probability that it is one that counts.</summary>
    private double GetCeiling(ContinuousDistribution effects, double relevant)
    {
        ArgumentNullException.ThrowIfNull(effects);

        if (Alternative == AlternativeHypothesis.TwoSided)
        {
            throw new InvalidOperationException(
                "A two-sided test can be significant in the wrong direction. Plan a one-sided test at half the level.");
        }

        var isGreater = Alternative == AlternativeHypothesis.Greater;
        if (!double.IsFinite(relevant) || (isGreater ? relevant < 0.0 : relevant > 0.0))
        {
            throw new ArgumentOutOfRangeException(
                nameof(relevant), relevant, "The value must be finite and in the direction of the alternative.");
        }

        return isGreater ? effects.UpperProbability(relevant) : effects.CumulativeProbability(relevant);
    }

    /// <summary>Averages the power over the effects that count, which have a probability of <paramref name="ceiling"/>.</summary>
    private double GetAveragePower(int size, ContinuousDistribution effects, double ceiling)
    {
        if (ceiling == 0.0)
        {
            return 0.0;
        }

        var rule = GetRule(size);
        var isGreater = Alternative == AlternativeHypothesis.Greater;

        // The power climbs from almost zero to almost one within a few standard errors of the smallest significant estimate.
        // In a large study that is a tiny part of the range, and the first samples on both sides of it could miss it. Split
        // the range inside the climb and where it ends.
        ReadOnlySpan<double> distances = [-8.0, -4.0, -2.0, 0.0, 2.0, 4.0, 8.0];
        var breakpoints = new double[distances.Length];
        for (var i = 0; i < distances.Length; i++)
        {
            var effect = GetEffect(size, rule.Critical + (distances[i] * rule.Spread));
            breakpoints[i] = (isGreater ? effects.UpperProbability(effect) : effects.CumulativeProbability(-effect)) / ceiling;
        }

        // Average over the probability of the effect in place of the effect, as a share of the ceiling. The range is then
        // finite and the power is bounded, for any distribution and any ceiling.
        var integral = Integrate.GaussKronrod(
            share =>
            {
                var effect = isGreater ? effects.UpperQuantile(share * ceiling) : effects.Quantile(share * ceiling);
                return rule.GetPower(GetShift(size, effect));
            },
            0.0,
            1.0,
            new IntegrationOptions { AbsoluteTolerance = 0.0, RelativeTolerance = 1e-11, Breakpoints = breakpoints });

        return ceiling * Math.Min(integral.Value, 1.0);
    }

    /// <summary>When the test is significant, for one number of degrees of freedom.</summary>
    private readonly struct Rule
    {
        private readonly AlternativeHypothesis _alternative;
        private readonly double _level;

        public Rule(double degreesOfFreedom, AlternativeHypothesis alternative, double level)
        {
            _alternative = alternative;
            _level = level;

            DegreesOfFreedom = degreesOfFreedom;
            Critical = new StudentTDistribution(FiniteDegreesOfFreedom)
                .UpperQuantile(alternative == AlternativeHypothesis.TwoSided ? 0.5 * level : level);
        }

        public double DegreesOfFreedom { get; }

        /// <summary>
        /// Gets the degrees of freedom for the distributions. With this many the result is a normal distribution to the last
        /// digit.
        /// </summary>
        private double FiniteDegreesOfFreedom => Math.Min(DegreesOfFreedom, 1e15);

        /// <summary>Gets the size of the smallest statistic that is significant.</summary>
        public double Critical { get; }

        /// <summary>
        /// Gets the approximate standard deviation of the estimate less the smallest significant one, in standard errors.
        /// Both vary from sample to sample.
        /// </summary>
        public double Spread => Math.Sqrt(1.0 + (0.5 * Critical * Critical / DegreesOfFreedom));

        /// <summary>Gets the power for a true effect in standard errors.</summary>
        public double GetPower(double shift)
        {
            var (above, below) = GetTails(CreateStatistic(shift));
            return above + below;
        }

        public PlannedTTestResult GetResult(string test, int? size, double effect, double standardError, double shift)
        {
            var statistic = CreateStatistic(shift);
            var (above, below) = GetTails(statistic);
            var power = above + below;
            var (wrongSign, exaggeration) = (double.NaN, double.NaN);

            if (_alternative == (effect > 0.0 ? AlternativeHypothesis.Less : AlternativeHypothesis.Greater) && effect != 0.0)
            {
                // Every significant estimate has the wrong sign. The power can be too small for a double, but this average
                // is not.
                var distance = Math.Abs(shift);
                wrongSign = 1.0;
                exaggeration = CreateStatistic(-distance).GetMeanAbove(Critical) / distance;
            }
            else if (effect != 0.0)
            {
                wrongSign = (effect > 0.0 ? below : above) / power;

                // The mean size of the estimates on each side, times the chance of that side, in standard errors.
                var mirror = CreateStatistic(-statistic.Noncentrality);
                var total = (above > 0.0 ? statistic.GetPartialMean(Critical) : 0.0)
                    + (below > 0.0 ? mirror.GetPartialMean(Critical) : 0.0);
                exaggeration = total / power / Math.Abs(statistic.Noncentrality);
            }

            return new PlannedTTestResult
            {
                Test = test,
                Size = size,
                Effect = effect,
                StandardError = standardError,
                DegreesOfFreedom = DegreesOfFreedom,
                Alternative = _alternative,
                Level = _level,
                Power = power,
                WrongSignRate = wrongSign,
                Exaggeration = exaggeration,
            };
        }

        private NoncentralStudentTDistribution CreateStatistic(double shift)
        {
            return new NoncentralStudentTDistribution(
                FiniteDegreesOfFreedom, Math.Clamp(shift, -LargestNoncentrality, LargestNoncentrality));
        }

        /// <summary>Gets the chances of a significant statistic above zero and below it.</summary>
        private (double Above, double Below) GetTails(NoncentralStudentTDistribution statistic)
        {
            return (
                _alternative == AlternativeHypothesis.Less ? 0.0 : statistic.UpperProbability(Critical),
                _alternative == AlternativeHypothesis.Greater ? 0.0 : statistic.CumulativeProbability(-Critical));
        }
    }
}
