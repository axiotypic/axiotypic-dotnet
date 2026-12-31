// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Checks the average over the settings and the best one against a separate calculation in Python.</summary>
public sealed class StructuralEstimationTests
{
    // All were set before the comparison. The first is a share of the width of the range.
    private const double RangeTolerance = 0.005;
    private const double LikelihoodTolerance = 1e-6;
    private const double SettingTolerance = 0.02;

    private static readonly JsonElement s_cases = ReferenceFile.Load("structural_settings.json").GetProperty("cases");

    private static readonly JsonElement s_smooth = ReferenceFile.Load("structural_smooth.json").GetProperty("cases");

    public static TheoryData<string> Names => ReferenceFile.Names(s_cases);
    public static TheoryData<string> SmoothNames => ReferenceFile.Names(s_smooth);

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Names))]
    public void TheAverageMatchesTheReference(string name)
    {
        var expected = ReferenceFile.Find(s_cases, name);
        var fit = Create(expected).Average();
        var round = fit.Average;

        Assert.True(fit.IsStable);
        CheckRange(expected.GetProperty("month"), round.Month);
        CheckRange(expected.GetProperty("year"), round.Year);
        var mean = ReferenceFile.Doubles(expected.GetProperty("meanSetting"));
        Assert.Equal(mean[0], round.Setting.Gain, SettingTolerance);
        Assert.Equal(mean[1], round.Setting.Slope, SettingTolerance * StructuralSettingRange.LargestSlope);
        Assert.Equal(mean[2], round.Setting.Season, SettingTolerance * StructuralSettingRange.LargestSeason);
        Assert.Equal(mean[3], round.Setting.Damping, SettingTolerance * 0.18);
        var near = ReferenceFile.Doubles(expected.GetProperty("nearLimit"));
        Assert.Equal(near[0], round.SlopeNearLimit, SettingTolerance);
        Assert.Equal(near[1], round.SeasonNearLimit, SettingTolerance);
        Assert.Equal(name == "fast_slope", fit.SlopeMayExceedRange);
        Assert.False(fit.SeasonMayExceedRange);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Names))]
    public void TheBestSettingMatchesTheReference(string name)
    {
        var expected = ReferenceFile.Find(s_cases, name);
        var best = Create(expected).FindBest();
        var setting = ReferenceFile.Doubles(expected.GetProperty("bestSetting"));

        // The filter gives this likelihood, so it also checks the variances.
        Assert.Equal(expected.GetProperty("bestLogLikelihood").GetDouble(), best.Model.LogLikelihood, LikelihoodTolerance);
        Assert.Equal(name == "fast_slope", best.SlopeAtLimit);
        Assert.Equal(setting[1] >= StructuralSettingRange.LargestSlope, best.SlopeAtLimit);
        Assert.Equal(setting[2] >= StructuralSettingRange.LargestSeason, best.SeasonAtLimit);
        Assert.Equal(name == "season_quarters", best.SeasonAtLimit);
        Assert.InRange(best.Setting.Gain, 0, 1);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(SmoothNames))]
    public void ASmoothHistoryGetsAnAccurateAverage(string name)
    {
        // The range of the line is a hundred billion times narrower than its distance from zero. Little of the range of the
        // damping fits the others.
        var expected = ReferenceFile.Find(s_smooth, name);
        var fit = Create(expected, season: 1).Average();
        var range = ReferenceFile.Doubles(expected.GetProperty("year"));

        // The rounds of four_years come within the limit only at the end, which is too late to agree twice.
        Assert.Equal(name != "four_years", fit.IsStable);
        Assert.Equal(range[0], fit.Average.Year.Lower, RangeTolerance * (range[1] - range[0]));
        Assert.Equal(range[1], fit.Average.Year.Upper, RangeTolerance * (range[1] - range[0]));
    }

    [Fact]
    public void AnAverageNeedsTwoDoublingsThatAgree()
    {
        var expected = ReferenceFile.Find(s_cases, "trend");
        var estimation = Create(expected);
        var fit = Create(expected).Average();
        var rounds = fit.Rounds.ToArray();

        Assert.True(rounds.Length >= 3);
        Assert.Equal(Enumerable.Range(0, rounds.Length).Select(i => 256 << i), rounds.Select(r => r.Count));
        Assert.True(rounds[^1].Passes(rounds[^2]) && rounds[^2].Passes(rounds[^3]));
        Assert.Equal(1, fit.Posterior!.Weights.ToArray().Sum(), 1e-12);
        Assert.Equal(rounds.Sum(r => r.Count), fit.Average.Count);
        Assert.Equal(fit.Average.Count, fit.Posterior.Settings.Length);

        var early = estimation.Average(maxSettings: 512);
        Assert.False(early.IsStable);
        Assert.Null(early.Posterior);
        Assert.Equal(early.Rounds[^1], early.Average);
        Assert.Throws<ArgumentOutOfRangeException>("maxSettings", () => estimation.Average(maxSettings: 128));
        Assert.Equal(2, early.Rounds.Length);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ASecondAverageRepeatsTheFirst()
    {
        var estimation = Create(ReferenceFile.Find(s_cases, "two_years"));
        var first = estimation.Average();
        var second = estimation.Average();

        Assert.Equal(first.IsStable, second.IsStable);
        Assert.Equal(first.Rounds.ToArray(), second.Rounds.ToArray());
        Assert.Equal(first.Average, second.Average);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AStableAverageKeepsTheLimitsOverAllRounds()
    {
        // An early round has a setting with too much weight for the whole.
        double[] history = [.. Enumerable.Range(0, 60).Select(i => Math.Round(100 * Math.Sin(i * 2.0 / 15), 2))];
        var average = new StructuralEstimation(history, Trend.Damped, 4).Average();

        Assert.True(!average.IsStable || (average.Average.LargestWeight <= Math.Min(0.02, 10.0 / average.Average.Count)
            && average.Average.EffectiveCount >= Math.Max(64, 0.1 * average.Average.Count)));
    }

    [Fact]
    public void EachRuleCanStopAnAverageFromSettling()
    {
        var year = new LevelInterval(0, -5, 5);
        var current = new StructuralRound(1024, 103, 10.0 / 1024, default, 0, 0, default, year);

        Assert.True(current.Passes(current with { Year = year with { Lower = -5.049, Upper = 4.951 } }));
        Assert.False(current.Passes(current with { Year = year with { Lower = -5.051 } }));
        Assert.False(current.Passes(current with { Year = year with { Upper = 5.051 } }));
        Assert.False((current with { EffectiveCount = 102 }).Passes(current));
        Assert.False((current with { LargestWeight = 0.01 }).Passes(current));
        Assert.False((current with { Count = 256, EffectiveCount = 63 }).Passes(current));
        Assert.False((current with { Count = 256, LargestWeight = 0.021 }).Passes(current));
    }

    [Fact]
    public void ARangeUsesTheDegreesOfFreedomOfTheRegression()
    {
        // One setting gives a Student distribution. Its 95th percentile with four degrees of freedom is 2.1318467863266.
        var evidence = new StructuralEvidence(0, Squares: 36, Month: 7, MonthVariance: 1, Year: 50, YearVariance: 4);
        var round = new StructuralMixture([default], [evidence], [0], degreesOfFreedom: 4).Summary;

        Assert.Equal(7 - 3 * 2.1318467863266, round.Month.Lower, 1e-9);
        Assert.Equal(7 + 3 * 2.1318467863266, round.Month.Upper, 1e-9);
        Assert.Equal(50 - 6 * 2.1318467863266, round.Year.Lower, 1e-9);
        Assert.Equal(50 + 6 * 2.1318467863266, round.Year.Upper, 1e-9);
    }

    [Fact]
    public void AWarningNeedsMoreThanAQuarterOfTheWeightNearALimit()
    {
        var round = new StructuralRound(256, 256, 0, default, 0.25, 0.25, default, default);

        Assert.False(Fit(round).SlopeMayExceedRange);
        Assert.False(Fit(round).SeasonMayExceedRange);
        Assert.True(Fit(round with { SlopeNearLimit = 0.26 }).SlopeMayExceedRange);
        Assert.True(Fit(round with { SeasonNearLimit = 0.26 }).SeasonMayExceedRange);

        static StructuralWeightedFit Fit(StructuralRound round) => new([round], round, posterior: null);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void TheProposalDensityHasAMassOfOne(int dimensions)
    {
        // The best points are in one corner, so much of each bump lies outside the cube.
        var proposal = StructuralProposal.Create(dimensions, point => -3 * point.Sum(x => x * x));
        double mass = 0, mean = 0, square = 0;
        for (var i = 0; i < 4096; i++)
        {
            var (point, logDensity) = proposal.At(i, 4096);
            Assert.All(point, value => Assert.InRange(value, 0, 1));
            mass += Math.Exp(-logDensity) / 4096;
            mean += point[0] * Math.Exp(-logDensity) / 4096;
            square += point[0] * point[0] * Math.Exp(-logDensity) / 4096;
        }

        Assert.Equal(1, mass, 0.002);
        Assert.Equal(1.0 / 2, mean, 0.002);
        Assert.Equal(1.0 / 3, square, 0.002);
    }

    [Fact]
    public void ThePilotAllowsForWhereItsPointsCameFrom()
    {
        // The target is normal with a deviation of 0.1. Bumps of 0.03, 0.09 and 0.27 around it, with the uniform part, have this
        // square within 0.15 of the center. Weights that ignore the first proposal draw the bumps in and give 0.0039.
        var proposal = StructuralProposal.Create(1, point => -50 * (point[0] - 0.5) * (point[0] - 0.5));
        var square = 0.0;
        for (var i = 0; i < 1024; i++)
        {
            var distance = proposal.At(i, 1024).Point[0] - 0.5;
            square += Math.Abs(distance) < 0.15 ? distance * distance / 1024 : 0;
        }

        Assert.Equal(0.00409, square, 0.0001);
    }

    [Theory]
    [InlineData(10, 1024)]
    [InlineData(0.0005, 1536)]
    public void ThePilotContinuesUntilItFindsEnough(double deviation, int fewest)
    {
        // Only a few of the first even points come near a narrow peak.
        var count = 0;
        StructuralProposal.Create(2, point =>
        {
            count++;
            return -0.5 * point.Sum(x => (x - 0.3) * (x - 0.3)) / (deviation * deviation);
        });

        Assert.True(deviation > 1 ? count == fewest : count >= fewest, $"The pilot took {count} points.");
    }

    [Fact]
    public void EachRoundHasPointsOfItsOwn()
    {
        var proposal = StructuralProposal.Create(2, _ => 0);
        var first = Enumerable.Range(0, 256).Select(i => proposal.At(i, 256).Point).ToArray();
        var second = Enumerable.Range(0, 512).Select(i => proposal.At(i, 512).Point).ToArray();

        // Unrelated points come this near by chance about twice.
        var near = first.Count(p => second.Any(q => Math.Abs(p[0] - q[0]) < 0.002 && Math.Abs(p[1] - q[1]) < 0.002));
        Assert.InRange(near, 0, 16);
    }

    [Fact]
    public void EveryCopyOfTheSequenceFillsEachAxisEvenly()
    {
        for (var run = 0u; run < 8; run++)
        {
            for (var axis = 0; axis < SobolSequence.LargestDimension; axis++)
            {
                var cells = Enumerable.Range(0, 256)
                    .Select(i => (int)(256 * SobolSequence.GetPoint((uint)i, SobolSequence.LargestDimension, run)[axis]));
                Assert.Equal(Enumerable.Range(0, 256), cells.Order());
            }
        }

        // The first points of the published sequence, less the half step.
        double[] expected = [0.375, 0.375, 0.625, 0.875, 0.375, 0.125];
        Assert.Equal(expected, SobolSequence.GetPoint(6, 6, scramble: 0).Select(v => Math.Round(v, 6)));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AChangeOfUnitAndOriginChangesOnlyTheUnitOfTheResult()
    {
        var expected = ReferenceFile.Find(s_cases, "season_quarters");
        var history = Readings(expected);
        var first = Create(expected).Average().Average;
        var second = new StructuralEstimation(Array.ConvertAll(history, v => Math.ScaleB(v + 1024, 300)), Trend.None, 4)
            .Average().Average;

        Assert.Equal(first.Count, second.Count);
        Assert.Equal(first.EffectiveCount, second.EffectiveCount, 1e-6);
        var tolerance = 1e-9 * (first.Year.Upper - first.Year.Lower);
        Assert.Equal(first.Year.Lower + 12 * 1024, Math.ScaleB(second.Year.Lower, -300), tolerance);
        Assert.Equal(first.Year.Upper + 12 * 1024, Math.ScaleB(second.Year.Upper, -300), tolerance);
    }

    [Theory]
    [InlineData(Trend.Damped, 12, 15, "A season of 12 with a trend needs at least 16 known values")]
    [InlineData(Trend.None, 4, 6, "A season of 4 needs at least 7 known values")]
    [InlineData(Trend.Linear, 1, 4, "A trend needs at least 5 known values, and the history has 4.")]
    public void TooLittleHistorySaysHowMuchIsNeeded(Trend trend, int season, int length, string message)
    {
        double[] history = [.. Enumerable.Range(0, length + 1).Select(i => i + (i * 7 % 5))];
        var exception = Assert.Throws<ArgumentException>(
            "history", () => new StructuralEstimation(history.AsSpan(0, length), trend, season));

        Assert.StartsWith(message, exception.Message, StringComparison.Ordinal);
        _ = new StructuralEstimation(history, trend, season);
    }

    [Fact]
    public void AHistoryThatTheModelFollowsExactlyIsRefused() => Assert.Throws<InvalidOperationException>(() =>
        new StructuralEstimation([.. Enumerable.Range(0, 24).Select(i => 10 + 2.0 * i + (i % 4))], Trend.Linear, 4));

    [Fact]
    public void AHistoryThatADampedTrendFollowsExactlyIsRefused()
    {
        // Each step is 0.875 of the one before, which is not at an end of the range.
        Assert.Throws<InvalidOperationException>(
            () => new StructuralEstimation([0, 512, 960, 1352, 1695], Trend.Damped, 1));
        _ = new StructuralEstimation([0, 512, 960, 1352, 1700], Trend.Damped, 1);
    }

    // The search in structural_settings.py gives the values. From one start, the first stops at a peak that is lower by 0.065. The
    // second needs more than one attempt.
    [Theory]
    [InlineData(Trend.Damped, 4, -42.303955643860206, new double[] { -2, 12, 13, 9, 6, 18, 24, 28, 20, 22, 34, 41, 43, 33, 40 })]
    [InlineData(Trend.Linear, 4, -61.63529397022719,
        new double[] { 5, -4, 0, 12, 5, 15, 18, 19, 16, 32, 32, 37, 42, 33, 45, 40, 43, 48, 48, 53, 62 })]
    public void TheSearchFindsTheHighestPeak(Trend trend, int season, double expected, double[] history) =>
        Assert.Equal(expected, new StructuralEstimation(history, trend, season).FindBest().Model.LogLikelihood,
            LikelihoodTolerance);

    [Fact]
    public void ASlopeNearItsLimitIsNotAtIt()
    {
        // The search in structural_settings.py gives the values. The slope is at 91% of its range.
        double[] history = [3, 4, -8, 1, 4, 2, -3, -2, -4, 1, 2, -11, -7, 0, 9, -5, 2, 3, 7, 17, 19];
        var best = new StructuralEstimation(history, Trend.Linear, 4).FindBest();

        Assert.Equal(-63.755614807467126, best.Model.LogLikelihood, LikelihoodTolerance);
        Assert.Equal(0.18247, best.Setting.Slope, 0.0005);
        Assert.False(best.SlopeAtLimit);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheSearchFollowsAThinRidge()
    {
        // The best damping moves with the other settings by far more than the width of the peak. A search with 150 digits gives the
        // value, and a search over everything at once stops 0.32 below it.
        double[] pattern = [0, 5, -3, 8];
        double[] history =
            [.. Enumerable.Range(0, 24).Select(i => Math.Round(1000 * (1 - Math.Pow(0.9, i)) + pattern[i % 4], 3))];

        Assert.Equal(116.979803256, new StructuralEstimation(history, Trend.Damped, 4).FindBest().Model.LogLikelihood,
            LikelihoodTolerance);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheSearchFindsTheHigherPeakOfAThinRidge()
    {
        // SciPy's method of Nelder and Mead, with the damping fitted at each trial, gives the value. Eight starts all lead to a peak
        // that is lower by 0.145.
        double[] history = [.. Enumerable.Range(0, 48).Select(i => Math.Round(1000 * (1 - Math.Pow(0.97, i)), 2))];

        Assert.Equal(202.789984627, new StructuralEstimation(history, Trend.Damped, 1).FindBest().Model.LogLikelihood,
            LikelihoodTolerance);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheSearchFindsANarrowPeakInTheDamping()
    {
        // The exact filter at this damping and measurement variance alone. The peak is about a millionth of the range wide.
        double[] history = [0, 51200, 96000, 135200, 169501];
        var reference = new StructuralForecaster(Trend.Damped, 1, new StructuralVariances(0, 0, 0, 0.04907788997843874),
            0.87500617).Filter(history).LogLikelihood;
        var best = new StructuralEstimation(history, Trend.Damped, 1).FindBest();

        Assert.True(best.Model.LogLikelihood >= reference - LikelihoodTolerance,
            $"{best.Model.LogLikelihood} is less than {reference} at {best.Setting}");
    }

    [Fact]
    public void ALevelAloneIsLeftToItsOwnCalculation() => Assert.Throws<ArgumentException>(
        "trend", () => new StructuralEstimation([1, 3, 2, 5, 4, 6], Trend.None, 1));

    private static StructuralEstimation Create(JsonElement expected) =>
        Create(expected, expected.GetProperty("season").GetInt32());

    private static StructuralEstimation Create(JsonElement expected, int season) => new(Readings(expected),
        Enum.Parse<Trend>(expected.GetProperty("trend").GetString()!, ignoreCase: true), season);

    private static double[] Readings(JsonElement expected) =>
    [
        .. expected.GetProperty("history").EnumerateArray()
            .Select(v => v.ValueKind == JsonValueKind.Null ? double.NaN : v.GetDouble()),
    ];

    private static void CheckRange(JsonElement expected, LevelInterval actual)
    {
        var range = ReferenceFile.Doubles(expected);
        var tolerance = RangeTolerance * (range[2] - range[1]);
        Assert.Equal(range[0], actual.Mean, tolerance);
        Assert.Equal(range[1], actual.Lower, tolerance);
        Assert.Equal(range[2], actual.Upper, tolerance);
    }
}
