// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Checks what a report says about the accuracy of an analysis: bias, coverage, width, wrong signs and exaggeration. Exact values
/// come from the planned t-test, from formulas or from small tables of results.
/// </summary>
public sealed class SimulatedAccuracyTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ASimulatedTTestHasTheAccuracyThatTheoryGives()
    {
        const int Studies = 50_000;
        const double Effect = 0.2;
        var control = NormalDistribution.Standard;
        var treated = new NormalDistribution(Effect, 1);
        var report = StudySimulation.Run([5], Studies, seed: 11,
            (size, random) => new SimulatedStudy<(double[] Control, double[] Treated)>(
                (control.Sample(size, random), treated.Sample(size, random)), Effect),
            (data, _, _) =>
            {
                var test = TTest.TwoSample<double, double>(data.Treated, data.Control, equalVariances: true);
                return new Analysis(test.Estimate, test.PValue, test.GetConfidenceInterval(), test.GetConfidenceInterval(0.8));
            }, cancellationToken: Token)[0];
        static double Estimate(Analysis result) => result.Estimate;
        static bool Claim(Analysis result) => result.PValue <= 0.05;

        // The difference between two means has no bias and a standard error of sqrt(2 / 5). Shrinking it adds a known bias.
        var bias = report.GetBias(Estimate);
        AssertNear(0, bias);
        var standardError = Math.Sqrt(2.0 / 5 / Studies);

        // The standard deviation of n normal values itself varies by a share of about 1 / sqrt(2n).
        Assert.Equal(standardError, bias.StandardError, 4 * standardError / Math.Sqrt(2.0 * Studies));
        AssertNear(-0.25 * Effect, report.GetBias(result => 0.75 * result.Estimate));

        AssertRate(0.95, report.GetCoverage(result => result.Wide));
        AssertRate(0.8, report.GetCoverage(result => result.Narrow));

        // Twice the t quantile, times the standard error, times the mean of the pooled standard deviation. Python gave this value.
        AssertNear(2.827372826861769, report.GetMeanWidth(result => result.Wide));

        var exact = PlannedTTest.TwoSample(1).GetResult(5, Effect);
        var wrong = report.GetWrongSignRate(Estimate, Claim);
        AssertRate(exact.WrongSignRate, wrong);
        Assert.Equal(report.GetRate(Claim).Met, wrong.Studies);
        AssertNear(exact.Exaggeration, report.GetExaggeration(Estimate, Claim));

        // The checks can fail. The rate over all studies, without the rule for a claim, is far from the exact values.
        Assert.True(Math.Abs(report.GetWrongSignRate(Estimate, _ => true).Rate - exact.WrongSignRate) > 0.05);
        Assert.True(Math.Abs(report.GetExaggeration(Estimate, _ => true).Value - exact.Exaggeration) > 1);

        static void AssertNear(double expected, SimulatedMean actual) =>
            Assert.Equal(expected, actual.Value, 4 * actual.StandardError);

        static void AssertRate(double expected, SimulatedRate actual) =>
            Assert.Equal(expected, actual.Rate, 4 * Math.Sqrt(expected * (1 - expected) / actual.Studies));
    }

    [Fact]
    public void AnAverageHasAStudentInterval()
    {
        // Python gave the quantile of 3.182446305283709 for three degrees of freedom.
        var width = Tabulate([1, 2, 3, 4], truth: 0).GetMeanWidth(value => (-value, 0));
        Assert.Equal((2.5, 4, 0, 0.95), (width.Value, width.Studies, width.Missing, width.Level));
        Assert.Equal(0.6454972243679028, width.StandardError, 1e-14);
        Assert.Equal(0.4457397432394785, width.Lower, 1e-12);
        Assert.Equal(4.5542602567605215, width.Upper, 1e-12);

        // The bias has the same spread around another average.
        var bias = Tabulate([1, 2, 3, 4], truth: 5).GetBias(value => value);
        Assert.Equal((-2.5, width.StandardError), (bias.Value, bias.StandardError));
        Assert.Equal(-4.5542602567605215, bias.Lower, 1e-12);

        var narrower = Tabulate([1, 2, 3, 4], truth: 5).GetBias(value => value, level: 0.5);
        Assert.Equal((0.5, bias.Value), (narrower.Level, narrower.Value));
        Assert.InRange(narrower.Lower, bias.Lower + 1, bias.Value);
    }

    [Fact]
    public void AnAverageNeedsTwoStudiesForAnInterval()
    {
        var one = Tabulate([3], truth: 1).GetBias(value => value);
        Assert.Equal((2.0, double.NaN, double.NaN, double.NaN), (one.Value, one.StandardError, one.Lower, one.Upper));

        var same = Tabulate([3, 3, 3], truth: 1).GetBias(value => value);
        Assert.Equal((2.0, 0.0, 2.0, 2.0), (same.Value, same.StandardError, same.Lower, same.Upper));
    }

    [Fact]
    public void TheSmallestDifferencesSurviveAveraging()
    {
        // Errors and widths of one and three steps at zero have a mean of two steps and a standard error of one.
        var report = Tabulate([double.Epsilon, 3 * double.Epsilon], truth: 0);
        var bias = report.GetBias(value => value);
        var width = report.GetMeanWidth(value => (0, value));
        Assert.Equal((2 * double.Epsilon, double.Epsilon), (bias.Value, bias.StandardError));
        Assert.Equal(bias, width);
        Assert.Equal(double.Epsilon, Tabulate([double.Epsilon], truth: 0).GetBias(value => value).Value);
    }

    [Fact]
    public void AnAverageFitsEvenIfAStepOnTheWayDoesNot()
    {
        // The standard deviation of the errors is too large for a double. Their standard error is not.
        var spread = Tabulate([-1.5e308, 1.5e308], truth: 0).GetBias(value => value, level: 0.25);
        Assert.Equal(0.0, spread.Value);
        Assert.Equal(1.0, spread.StandardError / 1.5e308, 1e-12);
        Assert.Equal(Math.Sqrt(2) - 1, spread.Upper / 1.5e308, 1e-12);

        // One error is 2e308, and so is one width. The other is zero.
        AssertFits(1e308, 1e308, Tabulate([1e308, -1e308], truth: -1e308).GetBias(value => value, level: 0.25));
        AssertFits(1e308, 1e308, Tabulate([1e308, 0], truth: 0).GetMeanWidth(value => (-value, value), level: 0.25));

        // A later overflow must change the units of the first error too.
        AssertFits(1.5e308, 5e307, Tabulate([0, 1e308], truth: -1e308).GetBias(value => value, level: 0.25));
    }

    [Theory]
    [InlineData(1e-308, 2, 0.5, 1.25e308, 7.5e307)]
    [InlineData(-4e-309, 0.9, -0.1, 1.25e308, 1e308)]
    [InlineData(1e-310, 1e-310, 3e-310, 2, 1)]
    [InlineData(1e308, 5e307, 1.5e308, 1, 0.5)]
    public void AnExaggerationFitsEvenIfTheEffectIsAlmostZero(
        double truth, double first, double second, double value, double standardError) =>
        AssertFits(value, standardError, Tabulate([first, second], truth).GetExaggeration(result => result, _ => true, level: 0.25));

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ResultsAreNotComparedWithAnUnknownEffect(double truth)
    {
        // Without a known effect, no sign is right or wrong and no interval can be checked.
        foreach (var estimate in new[] { -1.0, 1.0 })
        {
            var report = Tabulate([estimate, estimate], truth);
            Assert.Throws<InvalidOperationException>(() => report.GetBias(value => value));
            Assert.Throws<InvalidOperationException>(() => report.GetCoverage(value => (value, value)));
            Assert.Throws<InvalidOperationException>(() => report.GetWrongSignRate(value => value, _ => true));
            Assert.Throws<InvalidOperationException>(() => report.GetExaggeration(value => value, _ => true));

            // These do not need the effect.
            Assert.Equal(1.0, report.GetRate(value => value.Equals(estimate)).Rate);
            Assert.Equal(1.0, report.GetMeanWidth(value => (value, value + 1)).Value);
        }
    }

    [Fact]
    public void AnIntervalWithItsEndsInTheWrongOrderHasNoWidth()
    {
        // The second interval is from 1 to −1. A width of −2 would hide the 2 of the first one.
        var report = Tabulate([1, -1], truth: 0);
        Assert.Equal(double.NaN, report.GetMeanWidth(value => (-value, value)).Value);
        Assert.Equal((1, 2, 0), Describe(report.GetCoverage(value => (-value, value))));
        Assert.Equal(0.0, report.GetMeanWidth(value => (value, value)).Value);
    }

    [Fact]
    public void AnIntervalContainsItsEnds()
    {
        var report = Tabulate([1, 2, 3, 4, double.NaN], truth: 3);
        Assert.Equal((3, 5, 0), Describe(report.GetCoverage(value => (value, 10))));
        Assert.Equal((2, 5, 0), Describe(report.GetCoverage(value => (-10, value))));
        Assert.Equal((0, 5, 0), Describe(report.GetCoverage(value => (value, 2.9))));

        // One end of a one-sided interval is infinite.
        Assert.Equal((3, 5, 0), Describe(report.GetCoverage(value => (value, double.PositiveInfinity))));
        Assert.Equal(double.PositiveInfinity, Tabulate([1, 2], truth: 3).GetMeanWidth(value => (value, double.PositiveInfinity)).Value);

        // A width that is not a number stays visible.
        Assert.Equal(double.NaN, report.GetMeanWidth(value => (0, value)).Value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void OnlyClaimsCountForTheSignAndTheExaggeration(int sign)
    {
        // The true effect is 2 in one direction. Estimates of at least 3 in size are claims.
        double[] estimates = [1, -1, 3, 4, -5, 0.5, 8, -2];
        var report = Tabulate([.. estimates.Select(value => sign * value)], truth: 2 * sign);
        var wrong = report.GetWrongSignRate(value => value, value => Math.Abs(value) >= 3);
        Assert.Equal((1, 4, 0), Describe(wrong));
        Assert.Equal(ProportionInterval.Wilson(1, 4), (wrong.Lower, wrong.Upper));

        var exaggeration = report.GetExaggeration(value => value, value => Math.Abs(value) >= 3);
        Assert.Equal((2.5, 4), (exaggeration.Value, exaggeration.Studies));

        // The standard deviation of 1.5, 2, 2.5 and 4 is sqrt(3.5 / 3).
        Assert.Equal(Math.Sqrt(3.5 / 3 / 4), exaggeration.StandardError, 1e-14);
    }

    [Fact]
    public void AClaimWithoutASignIsWrong()
    {
        var report = Tabulate([0, double.NaN, 1, 1], truth: 2);
        Assert.Equal((2, 4, 0), Describe(report.GetWrongSignRate(value => value, _ => true)));
        Assert.Equal(double.NaN, report.GetExaggeration(value => value, _ => true).Value);
    }

    [Fact]
    public void WithoutClaimsThereIsNothingToAverage()
    {
        var report = Tabulate([1, 2, 3], truth: 2);
        AssertEmpty(report.GetWrongSignRate(value => value, _ => false), report.GetExaggeration(value => value, _ => false));
    }

    [Fact]
    public void AnEffectOfZeroHasNoSignAndNoExaggeration()
    {
        // The exact calculation gives NaN here too.
        var exact = PlannedTTest.TwoSample(1).GetResult(5, 0);
        Assert.Equal((double.NaN, double.NaN), (exact.WrongSignRate, exact.Exaggeration));
        var report = Tabulate([1, -2, 3], truth: 0);
        AssertEmpty(report.GetWrongSignRate(value => value, _ => true), report.GetExaggeration(value => value, _ => true));
        Assert.Equal(2.0 / 3, report.GetBias(value => value).Value, 1e-15);

        // A study that failed after it made data without an effect cannot have a wrong sign either.
        var partial = Tabulate([1, -2, 3], truth: 0, failFrom: 2);
        Assert.Equal(1, partial.Failed);
        Assert.Equal((0, 0, 0), Describe(partial.GetWrongSignRate(value => value, _ => true)));
    }

    [Fact]
    public void EffectsCanDifferBetweenStudiesExceptForTheExaggeration()
    {
        // Each study gets an effect of -1, 0 or 1. The estimate is 0.5 too high, and every study makes a claim.
        var report = StudySimulation.Run([1], replicates: 300, seed: 5, (_, random) =>
        {
            var truth = (double)(random.NextUInt64() % 3) - 1;
            return new SimulatedStudy<double>(truth, truth);
        }, (data, _, _) => data + 0.5, cancellationToken: Token)[0];
        var bias = report.GetBias(value => value);
        Assert.Equal((0.5, 0.0), (bias.Value, bias.StandardError));
        Assert.Equal(300, report.GetCoverage(value => (value - 1, value)).Met);

        // The studies without an effect do not count. The claims with an effect of -1 have the right sign, because -0.5 is negative.
        var effects = report.Outcomes.Count(outcome => outcome.Truth != 0);
        Assert.InRange(effects, 150, 250);
        Assert.Equal((0, effects, 0), Describe(report.GetWrongSignRate(value => value, _ => true)));
        Assert.Equal((report.Outcomes.Count(outcome => outcome.Truth < 0), effects, 0),
            Describe(report.GetWrongSignRate(value => value + 1, _ => true)));

        var error = Assert.Throws<InvalidOperationException>(() => report.GetExaggeration(value => value, _ => true));
        Assert.Contains("one true effect", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DifferentEffectsAreRefusedBeforeTestingClaims()
    {
        var effect = 0;
        var report = StudySimulation.Run([1], replicates: 2, seed: 0, (_, _) => new SimulatedStudy<int>(0, ++effect),
            (data, _, _) => data, maxDegreeOfParallelism: 1, cancellationToken: Token)[0];
        Assert.Throws<InvalidOperationException>(() => report.GetExaggeration(value => value, _ => throw new FormatException()));
    }

    [Fact]
    public void AMissingStudyLeavesBoundsForARateAndNoAverage()
    {
        // The last two studies fail. Three of the others make a claim, and one of those has the wrong sign.
        double[] estimates = [3, -4, 1, 5, 1, 1, 1, 1];
        var report = Tabulate(estimates, truth: 1, failFrom: 6);
        var wrong = report.GetWrongSignRate(value => value, value => Math.Abs(value) >= 3);
        Assert.Equal((1, 5, 2), Describe(wrong));

        // The rate is lowest if both missing studies made a right claim, and highest if both made a wrong one.
        Assert.Equal((double.NaN, 1.0 / 5, 3.0 / 5), (wrong.Rate, wrong.LowestRate, wrong.HighestRate));
        Assert.Equal((ProportionInterval.Wilson(1, 5).Lower, ProportionInterval.Wilson(3, 5).Upper), (wrong.Lower, wrong.Upper));

        // If the missing studies made no claim, the rate is one in three. It lies between the bounds.
        Assert.InRange(1.0 / 3, wrong.LowestRate, wrong.HighestRate);

        Assert.Equal((4, 8, 2), Describe(report.GetCoverage(value => (value, 3))));
        foreach (var average in new[]
        {
            report.GetBias(value => value), report.GetMeanWidth(value => (0, value)),
            report.GetExaggeration(value => value, value => Math.Abs(value) >= 3),
        })
        {
            Assert.Equal((2, double.NaN, double.NaN, double.NaN, double.NaN),
                (average.Missing, average.Value, average.StandardError, average.Lower, average.Upper));
        }

        Assert.Equal(5, report.GetExaggeration(value => value, value => Math.Abs(value) >= 3).Studies);
        Assert.Equal(8, report.GetBias(value => value).Studies);
    }

    [Fact]
    public void ARunThatNeverStartedHasNoAccuracy()
    {
        var report = StudySimulation.Run([1], replicates: 3, seed: 0, (_, _) => new SimulatedStudy<double>(1, 1), (data, _, _) => data,
            cancellationToken: new CancellationToken(canceled: true))[0];
        Assert.Equal((0, 3, 3), Describe(report.GetWrongSignRate(value => value, _ => true)));
        Assert.Equal((3, 3, double.NaN), (report.GetExaggeration(value => value, _ => true).Studies,
            report.GetBias(value => value).Missing, report.GetBias(value => value).Value));
    }

    [Fact]
    public void StudiesThatNeverStartedCostNoWork()
    {
        const int Studies = 20_000;
        var report = StudySimulation.Run([1], Studies, seed: 0, (_, _) => new SimulatedStudy<double>(1, 1), (data, _, _) => data,
            maxDegreeOfParallelism: 1, cancellationToken: new CancellationToken(canceled: true))[0];
        var before = AllocationCounter.Start();
        var missing = report.GetBias(value => value).Missing + report.GetCoverage(value => (value, value)).Missing
            + report.GetMeanWidth(value => (value, value)).Missing + report.GetWrongSignRate(value => value, _ => true).Missing
            + report.GetExaggeration(value => value, _ => true).Missing;

        // One random stream for each study would need about 200 bytes, for each of the five methods.
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, Studies);
        Assert.Equal(5 * Studies, missing);
    }

    [Fact]
    public void InvalidArgumentsAreRefused()
    {
        var report = Tabulate([1, 2], truth: 1);
        Assert.Throws<ArgumentNullException>("estimate", () => report.GetBias(null!));
        Assert.Throws<ArgumentNullException>("interval", () => report.GetCoverage(null!));
        Assert.Throws<ArgumentNullException>("interval", () => report.GetMeanWidth(null!));
        Assert.Throws<ArgumentNullException>("estimate", () => report.GetWrongSignRate(null!, _ => true));
        Assert.Throws<ArgumentNullException>("claim", () => report.GetWrongSignRate(value => value, null!));
        Assert.Throws<ArgumentNullException>("estimate", () => report.GetExaggeration(null!, _ => true));
        Assert.Throws<ArgumentNullException>("claim", () => report.GetExaggeration(value => value, null!));

        // The level is checked before any function of the caller runs.
        foreach (var level in new[] { 0, 1, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => report.GetBias(double (_) => throw new FormatException(), level));
            Assert.Throws<ArgumentOutOfRangeException>("level",
                () => report.GetMeanWidth((double, double) (_) => throw new FormatException(), level));
            Assert.Throws<ArgumentOutOfRangeException>("level",
                () => report.GetCoverage((double, double) (_) => throw new FormatException(), level));
            Assert.Throws<ArgumentOutOfRangeException>("level",
                () => report.GetWrongSignRate(value => value, bool (_) => throw new FormatException(), level));
            Assert.Throws<ArgumentOutOfRangeException>("level",
                () => report.GetExaggeration(value => value, bool (_) => throw new FormatException(), level));
        }
    }

    /// <summary>Runs one study for each value. Its result is that value, or a failure from a given study on.</summary>
    private static StudySimulationReport<double> Tabulate(double[] results, double truth, int failFrom = int.MaxValue) =>
        StudySimulation.Run([1], results.Length, seed: 0, (_, _) => new SimulatedStudy<double[]>(results, truth),
            (data, study, _) => study.Index < failFrom ? data[study.Index] : throw new FormatException(), cancellationToken: Token)[0];

    private static (int Met, int Studies, int Missing) Describe(SimulatedRate rate) => (rate.Met, rate.Studies, rate.Missing);

    /// <summary>Checks an average of two studies at a level of 0.25, where the t quantile is the square root of 2, minus 1.</summary>
    private static void AssertFits(double value, double standardError, SimulatedMean average)
    {
        var ends = standardError / value * (Math.Sqrt(2) - 1);
        Assert.Equal(1.0, average.Value / value, 1e-12);
        Assert.Equal(1.0, average.StandardError / standardError, 1e-12);
        Assert.Equal(1.0 - ends, average.Lower / value, 1e-12);
        Assert.Equal(1.0 + ends, average.Upper / value, 1e-12);
    }

    private static void AssertEmpty(SimulatedRate rate, SimulatedMean average)
    {
        Assert.Equal((0, 0, 0), Describe(rate));
        Assert.Equal((double.NaN, double.NaN, double.NaN, double.NaN, double.NaN),
            (rate.Rate, rate.LowestRate, rate.HighestRate, rate.Lower, rate.Upper));
        Assert.Equal((0, 0, double.NaN, double.NaN, double.NaN),
            (average.Studies, average.Missing, average.Value, average.Lower, average.Upper));
    }

    private readonly record struct Analysis(
        double Estimate, double PValue, (double Lower, double Upper) Wide, (double Lower, double Upper) Narrow);
}
