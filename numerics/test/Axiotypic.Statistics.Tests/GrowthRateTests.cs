// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Checks growth rates against R's <c>glm</c>, against calculations by hand, and in simulations where the true rate is known.
/// </summary>
/// <remarks>
/// Libraries in other languages also read <c>growth_rate.json</c>, so a case that changes here changes their results too.
/// </remarks>
public sealed class GrowthRateTests
{
    // A Student's t with one degree of freedom has the quantile tan(π (p − 1/2)).
    private const double OneDegreeQuantile = 12.706204736174706;

    private static readonly JsonElement s_cases = ReferenceFile.Load("growth_rate.json").GetProperty("cases");

    public static TheoryData<string> Accepted => Names(rejected: false);

    public static TheoryData<string> Rejected => Names(rejected: true);

    [Theory]
    [MemberData(nameof(Accepted))]
    public void AnEstimateMatchesTheSharedCase(string name)
    {
        var expected = ReferenceFile.Find(s_cases, name);
        var (gains, times) = ReadInputs(expected);
        var actual = GrowthRate.Estimate(gains, times);
        var (lower, upper) = actual.GetConfidenceInterval(expected.GetProperty("level").GetDouble());

        Assert.Equal(expected.GetProperty("degreesOfFreedom").GetInt32(), actual.DegreesOfFreedom);
        Check("rate", actual.Rate);
        Check("standardError", actual.StandardError);
        Check("dispersion", actual.Dispersion);
        Check("lower", lower);
        Check("upper", upper);

        // The file leaves out a result that is not defined.
        void Check(string property, double value) => Assert.Equal(
            expected.TryGetProperty(property, out var number) ? number.GetDouble() : double.NaN, value, 5e-12);
    }

    [Fact]
    public void TheSharedCasesReachBothSidesOfEachRule()
    {
        // Without these, the cases could pass while a rule is missing.
        Assert.True(Dispersion("steady") > 1.0 && Dispersion("uneven") > 3.0);
        Assert.True(Dispersion("steadierThanChance") < 1.0);
        Assert.True(ReferenceFile.Find(s_cases, "steady").GetProperty("lower").GetDouble() > 0.0);
        Assert.Equal(0.0, ReferenceFile.Find(s_cases, "lowerLimitBelowZero").GetProperty("lower").GetDouble());

        static double Dispersion(string name) =>
            ReferenceFile.Find(s_cases, name).GetProperty("glmDispersion").GetDouble();
    }

    [Theory]
    [MemberData(nameof(Rejected))]
    public void ASharedCaseWithoutAnAnswerThrows(string name)
    {
        var (gains, times) = ReadInputs(ReferenceFile.Find(s_cases, name));
        _ = Assert.ThrowsAny<ArgumentException>(() => GrowthRate.Estimate(gains, times));
    }

    [Fact]
    public void GainsThatVaryLessThanChanceKeepADispersionOfOne()
    {
        // Equal gains in equal times have no spread at all. Without the limit, the interval would have no width.
        var growth = GrowthRate.Estimate([8, 8], [2.0, 2.0]);
        var (lower, upper) = growth.GetConfidenceInterval();

        Assert.Equal((4.0, 1.0, 1), (growth.Rate, growth.Dispersion, growth.DegreesOfFreedom));
        Assert.Equal(1.0, growth.StandardError, 1e-15); // √(1 × 4 / 4)
        Assert.Equal(0.0, lower);
        Assert.Equal(4.0 + OneDegreeQuantile, upper, 1e-12);
    }

    [Fact]
    public void ALowerLimitBelowZeroBecomesZeroAndLeavesTheUpperLimit()
    {
        // The gains are 4 below and 4 above the 6 that the rate expects, so the dispersion is 2 × 16 / 6.
        var growth = GrowthRate.Estimate([2, 10], [1.0, 1.0]);
        var error = Math.Sqrt(16.0 / 3.0 * 6.0 / 2.0);

        Assert.Equal(16.0 / 3.0, growth.Dispersion, 1e-14);
        Assert.Equal(error, growth.StandardError, 1e-14);
        Assert.True(growth.Rate - OneDegreeQuantile * error < 0.0);
        Assert.Equal(0.0, growth.GetConfidenceInterval().Lower);
        Assert.Equal(6.0 + OneDegreeQuantile * error, growth.GetConfidenceInterval().Upper, 1e-11);

        // At a low level the same estimate has a lower limit above zero. The quantile of 0.75 is tan(π / 4), which is 1.
        Assert.Equal(6.0 - error, growth.GetConfidenceInterval(0.5).Lower, 1e-12);
    }

    [Fact]
    public void WithoutAnyGainOnlyTheRateIsKnown()
    {
        var growth = GrowthRate.Estimate([0, 0, 0], [1.0, 0.5, 2.0]);

        Assert.Equal((0.0, 2), (growth.Rate, growth.DegreesOfFreedom));
        Assert.Equal((double.NaN, double.NaN), (growth.Dispersion, growth.StandardError));
        Assert.Equal((double.NaN, double.NaN), growth.GetConfidenceInterval());
        Assert.Throws<ArgumentOutOfRangeException>("level", () => growth.GetConfidenceInterval(1.0));

        // One gain is enough for an interval. The terms are 4 / 3 and 1 / 3 twice, so the dispersion is 1.
        var one = GrowthRate.Estimate([0, 1, 0], [1.0, 1.0, 1.0]);
        Assert.Equal(1.0, one.Dispersion, 1e-15);
        Assert.Equal(1.0 / 3.0, one.StandardError, 1e-15);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(-1000)]
    [InlineData(-1074)]
    public void AnotherUnitOfTimeOnlyScalesTheRate(int exponent)
    {
        // The sum of the longest times overflows, and the shortest times are subnormal.
        int[] gains = [4, 11, 2, 13];
        double[] times = [1, 3, 1, 2];
        var expected = GrowthRate.Estimate(gains, times);
        var actual = GrowthRate.Estimate(gains, [.. times.Select(time => Math.ScaleB(time, exponent))]);

        Assert.Equal(expected.Dispersion, actual.Dispersion);
        Assert.Equal(expected.DegreesOfFreedom, actual.DegreesOfFreedom);
        Assert.Equal(Math.ScaleB(expected.Rate, -exponent), actual.Rate);
        Assert.Equal(Math.ScaleB(expected.StandardError, -exponent), actual.StandardError);
    }

    [Fact]
    public void TheLargestTimesDoNotOverflow()
    {
        var growth = GrowthRate.Estimate([int.MaxValue, int.MaxValue], [double.MaxValue, double.MaxValue]);
        Assert.Equal(int.MaxValue / double.MaxValue, growth.Rate, int.MaxValue / double.MaxValue * 1e-15);
        Assert.Equal(1.0, growth.Dispersion);

        // The first time is nothing beside the second, and its gain is zero. Its share must not become NaN.
        growth = GrowthRate.Estimate([0, 9], [double.Epsilon, double.MaxValue]);
        Assert.Equal(1.0, growth.Dispersion);
        Assert.True(growth.Rate > 0.0);
    }

    [Theory]
    [InlineData(1e-300, 1e8, 2, 1e308, 5e145)]
    [InlineData(1e-200, 1e200, 1, double.PositiveInfinity, 1.0)]
    [InlineData(double.Epsilon, double.MaxValue, 1, double.PositiveInfinity, 33554432.0)]
    public void AStandardErrorThatFitsSurvivesADispersionThatDoesNot(
        double shortTime, double longTime, int longTimes, double dispersion, double standardError)
    {
        // The only gain comes in a period that is almost nothing beside the others. Then the terms of the dispersion add up to
        // (the long times) / (the short time), so the dispersion is one long time over the short time. In turn, a term, the
        // dispersion and its square root are too large for a double.
        int[] gains = [1, .. Enumerable.Repeat(0, longTimes)];
        double[] times = [shortTime, .. Enumerable.Repeat(longTime, longTimes)];
        var growth = GrowthRate.Estimate(gains, times);

        // The rate is one gain in all the long times, and the standard error is the rate times the root of the dispersion.
        Assert.Equal(1.0 / longTime / longTimes, growth.Rate);
        AssertClose(dispersion, growth.Dispersion);
        AssertClose(standardError, growth.StandardError);

        // With two degrees of freedom, the quantile for a level c is c √(2 / (1 − c²)).
        var quantile = longTimes == 1 ? OneDegreeQuantile : 0.95 * Math.Sqrt(2.0 / (1.0 - 0.95 * 0.95));
        Assert.Equal(0.0, growth.GetConfidenceInterval().Lower);
        AssertClose(quantile * standardError, growth.GetConfidenceInterval().Upper);

        static void AssertClose(double expected, double actual) =>
            Assert.True(expected == actual || Math.Abs(actual / expected - 1.0) < 1e-13, $"Expected {expected}, and got {actual}.");
    }

    [Fact]
    public void ALimitThatFitsSurvivesAStandardErrorThatDoesNot()
    {
        // The rate is 513 in 4.104e-305. The root of the dispersion is 16 √513, so the standard error is 16 times the rate.
        var growth = GrowthRate.Estimate([513, 0, 0], [8e-308, 2.048e-305, 2.048e-305]);
        Assert.Equal(1.0, growth.Rate / 1.25e307, 1e-14);
        Assert.Equal(double.PositiveInfinity, growth.StandardError);

        // With two degrees of freedom, the quantile for a level of 0.5 is √(2 / 3). It brings the limit back into range.
        var (lower, upper) = growth.GetConfidenceInterval(0.5);
        Assert.Equal(0.0, lower);
        Assert.Equal(1.0, upper / (1.25e307 * (1.0 + 16.0 * Math.Sqrt(2.0 / 3.0))), 1e-14);

        // At a level of 0.95 the limit does not fit.
        Assert.Equal((0.0, double.PositiveInfinity), growth.GetConfidenceInterval());
    }

    [Fact]
    public void AReplacedStandardErrorSetsTheInterval()
    {
        var growth = GrowthRate.Estimate([2, 10], [1.0, 1.0]);
        Assert.Equal(growth, growth with { StandardError = growth.StandardError });

        // The quantile of 0.75 is tan(π / 4), which is 1.
        var (lower, upper) = (growth with { StandardError = 2.0 }).GetConfidenceInterval(0.5);
        Assert.Equal(4.0, lower, 1e-14);
        Assert.Equal(8.0, upper, 1e-14);
        Assert.Equal((0.0, double.PositiveInfinity),
            (growth with { StandardError = double.PositiveInfinity }).GetConfidenceInterval());
        Assert.Equal((double.NaN, double.NaN), (growth with { StandardError = double.NaN }).GetConfidenceInterval());
    }

    [Theory]
    [InlineData(7, 3.5, 0.890835, 0.108982)]
    [InlineData(24, 3.1, 0.852592, 0.146241)]
    [InlineData(24, 10.0, 0.943796, 0.053317)]
    public void AnIntervalFromFewSteadyGainsMissesAsOftenAsTheGuideSays(
        int periods, double expectedTotal, double held, double tooLow)
    {
        // Add up the probability of every set of Poisson gains in equal periods, for a true rate of one. The shares are of the
        // people with a gain, and come from a separate calculation in Python that does not use this library.
        var times = Enumerable.Repeat(expectedTotal / periods, periods).ToArray();
        var gains = new int[periods];
        var (all, inside, below) = (0.0, 0.0, 0.0);
        for (var total = 1; total <= 33; total++)
        {
            // The probability that no period has a gain. Each gain k multiplies it by mean^k / k!.
            Add(0, total, total, 0, Math.Exp(-expectedTotal));
        }

        Assert.Equal(-double.ExpM1(-expectedTotal), all, 1e-8);
        Assert.Equal(held, inside / all, 1e-6);
        Assert.Equal(tooLow, below / all, 1e-6);

        // Fills the periods from the largest gain to the smallest, and counts the other orders of the same gains.
        void Add(int index, int rest, int most, int same, double probability)
        {
            if (rest == 0)
            {
                var (lower, upper) = GrowthRate.Estimate(gains, times).GetConfidenceInterval();
                all += probability;
                inside += lower <= 1.0 && 1.0 <= upper ? probability : 0.0;
                below += upper < 1.0 ? probability : 0.0;
                return;
            }

            for (var gain = Math.Min(rest, most); index < periods && gain > 0; gain--)
            {
                var alike = gain == most && index > 0 ? same + 1 : 1;
                gains[index] = gain;
                Add(index + 1, rest - gain, gain, alike, probability * (periods - index) / alike
                    * Math.Exp(gain * Math.Log(expectedTotal / periods) - GammaFunctions.LogGamma(gain + 1.0)));
                gains[index] = 0;
            }
        }
    }

    [Fact]
    public void AnInvalidArgumentIsNamed()
    {
        Assert.Throws<NumericsArgumentException>("gains", () => GrowthRate.Estimate([], []));
        Assert.Throws<NumericsArgumentException>("gains", () => GrowthRate.Estimate([5], [1.0]));
        Assert.Throws<NumericsArgumentException>("times", () => GrowthRate.Estimate([5, 6], [1.0]));
        Assert.Throws<ArgumentOutOfRangeException>("gains", () => GrowthRate.Estimate([5, -1], [1.0, 1.0]));
        foreach (var time in new[] { 0.0, -0.0, -1.0, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("times", () => GrowthRate.Estimate([5, 6], [1.0, time]));
        }

        var growth = GrowthRate.Estimate([5, 6], [1.0, 1.0]);
        foreach (var level in new[] { 0.0, 1.0, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => growth.GetConfidenceInterval(level));
        }
    }

    /// <summary>
    /// Repeats the simulation of the README. Each person has the given number of gains, half a month to two months apart. An
    /// uneven gain has a variance of three times its mean.
    /// </summary>
    /// <remarks>
    /// The expected shares come from a separate simulation with NumPy and SciPy, of 20,000 people for the first six rows and
    /// 60,000 for the last. The slow case shows a limit of the method and not a goal.
    /// </remarks>
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(6.0, 1.0, 6, 0.989, 0.627)]
    [InlineData(6.0, 1.0, 12, 0.977, 0.394)]
    [InlineData(6.0, 1.0, 24, 0.968, 0.270)]
    [InlineData(6.0, 3.0, 6, 0.940, 0.605)]
    [InlineData(6.0, 3.0, 12, 0.939, 0.394)]
    [InlineData(6.0, 3.0, 24, 0.938, 0.262)]
    [InlineData(1.0, 3.0, 12, 0.881, null)]
    public void AnIntervalHoldsTheTrueRateAsOftenAsTheGuideSays(
        double rate, double dispersion, int gains, double expected, double? expectedOfLine)
    {
        const int People = 20_000;
        const ulong Seed = 1706;
        var report = Assert.Single(StudySimulation.Run([gains], People, Seed,
            (size, random) => new SimulatedStudy<(int[], double[])>(Simulate(size, rate, dispersion, random), rate),
            (data, _, _) => Analyze(data.Item1, data.Item2, rate),
            cancellationToken: TestContext.Current.CancellationToken));

        var held = report.GetRate(result => result.Held).Rate;
        Assert.Equal(expected, held, Allowance(expected));
        if (expectedOfLine is { } share)
        {
            Assert.True(held >= 0.93, $"With seed {Seed}, only {held:P1} of the intervals hold the true rate.");
            Assert.Equal(share, report.GetRate(result => result.HeldByLine).Rate, Allowance(share));
        }
        else
        {
            // When growth is slow, almost every interval that misses lies below the true rate.
            Assert.True(report.GetRate(result => result.TooLow).Rate > 0.95 * (1.0 - held));
        }

        // Four standard errors of the difference between two simulations, and the rounding of the expected share.
        static double Allowance(double share) => 4.0 * Math.Sqrt(2.0 * share * (1.0 - share) / People) + 0.0005;
    }

    private static (int[] Gains, double[] Times) Simulate(int count, double rate, double dispersion, IRandomSource random)
    {
        var gains = new int[count];
        var times = new double[count];
        for (var i = 0; i < count; i++)
        {
            times[i] = 0.5 + 1.5 * random.NextDouble();
            var mean = rate * times[i];

            // A gamma mean with this shape and scale makes the variance of the count a multiple of its mean.
            gains[i] = random.NextPoisson(dispersion == 1.0
                ? mean
                : new GammaDistribution(mean / (dispersion - 1.0), 1.0 / (dispersion - 1.0)).Sample(random));
        }

        return (gains, times);
    }

    private static (bool Held, bool TooLow, bool HeldByLine) Analyze(int[] gains, double[] times, double rate)
    {
        var (lower, upper) = GrowthRate.Estimate(gains, times).GetConfidenceInterval();

        // The line goes through the total after each gain.
        var totals = new double[gains.Length];
        var visits = new double[gains.Length];
        var (total, visit) = (0.0, 0.0);
        for (var i = 0; i < gains.Length; i++)
        {
            totals[i] = total += gains[i];
            visits[i] = visit += times[i];
        }

        var line = LinearRegression.Fit<double, double>(visits, totals).GetSlopeConfidenceInterval();
        return (lower <= rate && rate <= upper, upper < rate, line.Lower <= rate && rate <= line.Upper);
    }

    private static (int[] Gains, double[] Times) ReadInputs(JsonElement entry)
    {
        return ([.. entry.GetProperty("gains").EnumerateArray().Select(gain => gain.GetInt32())],
            ReferenceFile.Doubles(entry.GetProperty("times")));
    }

    private static TheoryData<string> Names(bool rejected)
    {
        return [.. s_cases.EnumerateArray()
            .Where(entry => entry.TryGetProperty("rejected", out _) == rejected)
            .Select(entry => entry.GetProperty("name").GetString()!)];
    }
}
