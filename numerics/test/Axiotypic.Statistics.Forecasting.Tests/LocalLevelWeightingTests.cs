// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

public sealed class LocalLevelWeightingTests
{
    private static readonly double[] s_gaps = [double.NaN, 1, 3, double.NaN, 2, 5, 4, double.NaN, double.NaN, 7, 6, double.NaN];

    [Fact]
    public void OnlyObservedReadingsCountTowardFiniteVarianceMeans()
    {
        Assert.Throws<ArgumentException>(() => LocalLevelWeighting.Fit([]));
        Assert.Throws<ArgumentException>(() => LocalLevelWeighting.Fit([1, 2, double.NaN, 3, double.NaN]));
        Assert.Throws<ArgumentException>(() => LocalLevelWeighting.Fit([1, 2, 3, 4, double.NegativeInfinity]));
        Assert.Throws<InvalidOperationException>(() => LocalLevelWeighting.Fit([3, 3, double.NaN, 3, 3]));
        Assert.Throws<ArgumentOutOfRangeException>(() => LocalLevelWeighting.Fit(s_gaps, (GainPrior)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => LocalLevelWeighting.Fit(s_gaps, maxDraws: 8192));
        Assert.Throws<ArgumentOutOfRangeException>(() => LocalLevelWeighting.Fit(s_gaps, maxDraws: 64));

        double[] readings = [1, 2, 3, 4];
        var fit = LocalLevelWeighting.Fit(readings);
        readings[0] = double.NaN;
        var posterior = Assert.IsType<LocalLevelMixture>(fit.Posterior);
        Assert.Equal(3, posterior.DegreesOfFreedom);
        Check(fit, new(0.6340853511285, 1.8523558816437, 1.8839008552734, 3.4261779408218,
            0.32246120463425, 6.3384248616033, -6.9226011730926, 93.494681489487));
        Assert.Equal(1, fit.Best.Gain);
        Assert.True(fit.Rounds[^1].Gain < fit.Best.Gain);
    }

    [Fact]
    public void FixedWeightsIntegrateTheConditionalScaleAndSelectOneSettingPerPath()
    {
        // Log weights far beyond the exponential range retain a 1 to 3 ratio.
        var mixture = new LocalLevelMixture([new(0.25, 3, 1, 0.25, 1, 6), new(0.75, 6, 3, 0.5, 2, 12)],
            [800, 800 + Math.Log(3)], 3, default);
        var summary = mixture.Summary;
        Assert.Equal(1, mixture.Weights[0] + mixture.Weights[1], 1e-14);
        Assert.Equal(0.25, mixture.Weights[0], 1e-12);
        Assert.Equal(1.6, summary.EffectiveCount, 1e-12);
        Assert.Equal(0.75, summary.LargestWeight, 1e-12);
        Assert.Equal(0.625, summary.Gain, 1e-12);
        Assert.Equal(2.578125, summary.LevelVariance, 1e-12);
        Assert.Equal(1.6875, summary.MeasurementVariance, 1e-12);
        Assert.Equal(2.5, summary.Month.Mean, 1e-12);
        Assert.Equal(30, summary.Year.Mean, 1e-12);
        Assert.Equal(-1.5783833166810297, summary.Month.Lower, 1e-12);
        Assert.Equal(7.13694274267517, summary.Month.Upper, 1e-12);
        Assert.Equal(2.165148513443657, summary.Year.Lower, 1e-12);
        Assert.Equal(60.669497251856015, summary.Year.Upper, 1e-12);
        Assert.Equal(0.271625832108414, mixture.MonthProbability(1), 1e-12);
        Assert.Equal(0.379210086038559, mixture.YearProbability(24), 1e-12);
        Assert.Equal(0, mixture.MonthProbability(double.NegativeInfinity));
        Assert.Equal(1, mixture.YearProbability(double.PositiveInfinity), 1e-14);

        Assert.Equal(new LocalLevelDraw(0.25, 0.125, 1.5, 1, 0.5), mixture.Draw(0, 1.5));
        Assert.Equal(new LocalLevelDraw(0.75, 0.84375, 0.375, 3, 0.75), mixture.Draw(mixture.Weights[0], 4));
        Assert.Equal(0.75, mixture.Draw(Math.BitDecrement(1), 2).Gain);
        Assert.Throws<ArgumentOutOfRangeException>(() => mixture.Draw(1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixture.Draw(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixture.Draw(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixture.Draw(0, double.PositiveInfinity));
    }

    [Fact]
    public void ZeroWeightsCannotBeDrawnEvenAtAnExactCumulativeBoundary()
    {
        var first = new LevelComponent(0.2, 3, 1, 0.25, 1, 6);
        var last = new LevelComponent(0.8, 6, 3, 0.5, 2, 12);
        var empty = first with { Gain = 0.5 };
        var mixture = new LocalLevelMixture([empty, first, empty, last, empty],
            [double.NegativeInfinity, 0, -1000, 0, double.NegativeInfinity], 3, default);
        Assert.Equal(0.2, mixture.Draw(0, 3).Gain);
        Assert.Equal(0.2, mixture.Draw(Math.BitDecrement(0.5), 3).Gain);
        Assert.Equal(0.8, mixture.Draw(0.5, 3).Gain);
        Assert.Equal(0.8, mixture.Draw(Math.BitDecrement(1), 3).Gain);
        Assert.Throws<ArgumentException>(() => new LocalLevelMixture([first], [double.NegativeInfinity], 3, default));
        Assert.Throws<ArgumentException>(() => new LocalLevelMixture([first], [], 3, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LocalLevelMixture([first], [0], 2, default));
    }

    [Fact]
    public void AFailedDoublingRequiresTwoMoreSuccessfulRefinements()
    {
        var fit = LocalLevelWeighting.Fit([1, 1, 1, 1, 1, 1, 1, 0], GainPrior.BetaTwo);
        Assert.Equal(4, fit.Rounds.Length);
        Assert.False(fit.Rounds[1].Passes(fit.Rounds[0]));
        Assert.Equal(1024, fit.Rounds[^1].Count);
        Check(fit, new(0.53228331733618, 0.066114779223131, 0.092845006298881, 0.4642250314944,
            -0.33099549772044, 1.2596931186412, -7.5034994263987, 16.162910313903));
    }

    [Fact]
    public void BothBoundaryMaximaStillGiveContinuousGainPosteriors()
    {
        var alternating = LocalLevelWeighting.Fit(Enumerable.Range(0, 24).Select(i => (double)(i % 2)).ToArray());
        Assert.Equal(0, alternating.Best.Gain);
        Check(alternating, new(0.11007686058134, 0.0078227484520624, 0.2831065751758, 0.52738498386991,
            -0.40343030669357, 1.4626806409941, 0.78722145387756, 12.198741884852));
        var increasing = LocalLevelWeighting.Fit(Enumerable.Range(0, 24).Select(i => (double)i).ToArray());
        Assert.Equal(1, increasing.Best.Gain);
        Check(increasing, new(0.95828421793328, 1.0909030979611, 0.054137160975335, 22.954482528591,
            21.160443835583, 24.742039406383, 231.59303169736, 319.30715804123));
    }

    [Fact]
    public void ASecondSuccessfulDoublingIsRequiredAndExhaustionHasNoForecast()
    {
        var fit = LocalLevelWeighting.Fit(s_gaps, maxDraws: 256);
        Assert.False(fit.IsStable);
        Assert.Null(fit.Posterior);
        Assert.Equal(2, fit.Rounds.Length);
        Assert.Equal(128, fit.Rounds[0].Count);
        Assert.Equal(256, fit.Rounds[1].Count);
        Assert.True(fit.Rounds[1].Passes(fit.Rounds[0]));
        Assert.Equal(0.6067655351135233, fit.Rounds[0].Gain, 1e-12);
        Assert.Equal(0.6067640023943285, fit.Rounds[1].Gain, 1e-12);
        Assert.Equal(126.20327193911552, fit.Rounds[0].EffectiveCount, 1e-12);
        Assert.Equal(0.00422276889823059, fit.Rounds[1].LargestWeight, 1e-12);
    }

    [Fact]
    public void EachDiagnosticCanVetoConvergence()
    {
        var month = new LevelInterval(0, -1, 1);
        var year = new LevelInterval(0, -5, 5);
        var current = new LocalLevelRound(1024, 103, 10.0 / 1024, 0, 1, 3, month, year);
        Assert.True(current.Passes(current with { Gain = 1e-4 }));
        Assert.False(current.Passes(current with { Gain = Math.BitIncrement(1e-4) }));
        Assert.False((current with { EffectiveCount = 102 }).Passes(current));
        Assert.False((current with { LargestWeight = 0.01 }).Passes(current));
        Assert.False((current with { Count = 256, EffectiveCount = 63 }).Passes(current));
        Assert.False((current with { Count = 256, LargestWeight = 0.021 }).Passes(current));
        Assert.True(current.Passes(current with { LevelVariance = 1.003, MeasurementVariance = 3.003 }));
        Assert.False(current.Passes(current with { LevelVariance = 1.004001 }));
        Assert.False(current.Passes(current with { MeasurementVariance = 3.004001 }));
        Assert.False(current.Passes(current with { Month = month with { Mean = 0.000201 } }));
        Assert.False(current.Passes(current with { Year = year with { Mean = 0.001001 } }));
        Assert.False(current.Passes(current with { Month = month with { Lower = -1.00020001 } }));
        Assert.False(current.Passes(current with { Month = month with { Upper = 1.00020001 } }));
        Assert.False(current.Passes(current with { Year = year with { Lower = -5.00100001 } }));
        Assert.False(current.Passes(current with { Year = year with { Upper = 5.00100001 } }));
        var point = new LevelInterval(0, 0, 0);
        Assert.True(point.CloseTo(point));
        Assert.False(point.CloseTo(point with { Upper = double.Epsilon }));
    }

    [Fact]
    public void MissingMonthsRetainTheirElapsedTimeInTheFilterAndForecast()
    {
        var fit = LocalLevelWeighting.Fit(s_gaps);
        var mixture = Assert.IsType<LocalLevelMixture>(fit.Posterior);
        Assert.Equal(6, mixture.DegreesOfFreedom);
        Check(fit, new(0.60676369542744, 1.8519593788811, 2.00135111178, 5.87072924878,
            1.6731424806648, 10.012849578408, 8.4051713237304, 136.3815156966));
        // Independent reproduction of the frozen proposal and fresh 512 midpoints.
        Assert.Equal(512, mixture.Weights.Length);
        Assert.Equal(0.00250003445692352, mixture.Gain(0), 1e-12);
        Assert.Equal(0.001191409262824145, mixture.Weights[0], 1e-12);
        Assert.Equal(0.9989326159384986, mixture.Gain(511), 1e-12);
        Assert.Equal(0.001908330942523248, mixture.Weights[511], 1e-12);
        var draw = mixture.Draw(0, 4);
        var batch = LevelDifferences.Solve(s_gaps, draw.Gain * draw.Gain, 1 - draw.Gain);
        Assert.Equal(batch.Squares / 4 * draw.Gain * draw.Gain, draw.LevelVariance, 1e-12);
        Assert.Equal(batch.Squares / 4 * (1 - draw.Gain), draw.MeasurementVariance, 1e-12);
        Assert.Equal(batch.Level, draw.Level, 1e-12);
        Assert.Equal(batch.Variance * batch.Squares / 4, draw.Variance, 1e-12);
    }

    [Fact]
    public void BothSeparatedModesKeepTheirIntegratedMass()
    {
        var fit = LocalLevelWeighting.Fit([-3, -2, 7, 4, 6, 7, 1, 5, -6]);
        Check(fit, new(0.49152102693983, 12.848756464817, 18.576402069919, -1.0927219061605,
            -11.980739429918, 9.5050929614977, -195.06701333782, 128.32219434256));
        var mixture = Assert.IsType<LocalLevelMixture>(fit.Posterior);
        var masses = new double[2];
        for (var i = 0; i < mixture.Weights.Length; i++)
        {
            masses[mixture.Gain(i) < 0.22075854 ? 0 : 1] += mixture.Weights[i];
        }

        Assert.Equal(0.21821876424658, masses[0], 0.005);
        Assert.Equal(0.78178123575342, masses[1], 0.005);
    }

    [Fact]
    public void RescalingAndTranslatingTheReadingsPreservesTheWeights()
    {
        var baseline = LocalLevelWeighting.Fit(s_gaps);
        var mixture = Assert.IsType<LocalLevelMixture>(baseline.Posterior);
        var expected = baseline.Rounds[^1];
        foreach (var exponent in new[] { -500, 0, 500 })
        {
            var origin = Math.ScaleB(1, 50);
            var history = Array.ConvertAll(s_gaps, x => Math.ScaleB(origin + x, exponent));
            var fit = LocalLevelWeighting.Fit(history);
            var posterior = Assert.IsType<LocalLevelMixture>(fit.Posterior);
            Assert.True(mixture.Weights.SequenceEqual(posterior.Weights));
            var actual = fit.Rounds[^1];
            Assert.Equal(Math.ScaleB(expected.LevelVariance, 2 * exponent), actual.LevelVariance);
            Assert.Equal(Math.ScaleB(expected.MeasurementVariance, 2 * exponent), actual.MeasurementVariance);
            Assert.Equal(Math.ScaleB(origin + expected.Month.Mean, exponent), actual.Month.Mean);
            Assert.Equal(Math.ScaleB(12 * origin + expected.Year.Lower, exponent), actual.Year.Lower);
            Assert.Equal(mixture.MonthProbability(6), posterior.MonthProbability(Math.ScaleB(origin + 6, exponent)));
            Assert.Equal(mixture.YearProbability(72), posterior.YearProbability(Math.ScaleB(12 * origin + 72, exponent)));
        }

        Assert.Throws<OverflowException>(() => LocalLevelWeighting.Fit([0, double.Epsilon, 0, 0]));
        Assert.Throws<OverflowException>(() => LocalLevelWeighting.Fit([0, -double.MaxValue, 0, double.MaxValue]));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ShortHistoriesRemainSensitiveToTheGainPrior()
    {
        CheckPriors(24,
            new(0.27118669957572, 590.69200526868, 3777.4150898024, -51.778947106215,
                -170.92587271765, 68.081416686495, -1780.3490610632, 601.71728821215),
            new(0.32441874360185, 742.3510643273, 3557.5801239265, -51.120506537772,
                -171.10526180088, 69.693958971651, -1897.4738183384, 757.92059573055),
            new(0.21722364611988, 463.5532802831, 4005.0324801257, -51.064987704787,
                -169.72292117942, 68.131064034118, -1659.2431155256, 447.43320850981));
        CheckPriors(36,
            new(0.24122538927468, 361.81450608017, 3584.7907602454, -99.255428286013,
                -212.62037183707, 14.354320203516, -2209.7897988862, -196.37314379608),
            new(0.27360008245502, 447.84541704297, 3452.7077985423, -100.09190281066,
                -213.7345642143, 13.744843984278, -2293.7736143514, -108.29278367679),
            new(0.21936905061437, 312.63928705688, 3688.6933332746, -97.938939441139,
                -211.49862780244, 16.062951167678, -2154.8501773557, -244.24115023474));
    }

    private static void CheckPriors(int count, Reference uniform, Reference two, Reference half)
    {
        var readings = History(count);
        var standard = LocalLevelWeighting.Fit(readings);
        var center = LocalLevelWeighting.Fit(readings, GainPrior.BetaTwo);
        var edges = LocalLevelWeighting.Fit(readings, GainPrior.BetaHalf);
        Check(standard, uniform);
        Check(center, two);
        Check(edges, half);
        Assert.True(edges.Rounds[^1].Gain < standard.Rounds[^1].Gain);
        Assert.True(standard.Rounds[^1].Gain < center.Rounds[^1].Gain);
        Assert.Equal(standard.Best.Gain, center.Best.Gain);
        Assert.Equal(standard.Best.Gain, edges.Best.Gain);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void MoreReadingsConcentrateGainAroundTheGeneratingSetting()
    {
        var first = LocalLevelWeighting.Fit(History(120));
        var second = LocalLevelWeighting.Fit(History(240));
        Check(first, new(0.32309684281188, 412.43848664527, 2535.3176897777, -259.86392533985,
            -360.63558106908, -159.15750876211, -4177.2317910206, -2069.9172904191));
        Check(second, new(0.25162090034228, 236.72883588126, 2714.7824444807, -271.60433410927,
            -370.67677675377, -172.51740576952, -4131.1721769789, -2381.4668409894));
        Assert.Equal(0.072267942877213, GainDeviation(first), 2e-4);
        Assert.Equal(0.043156574563942, GainDeviation(second), 2e-4);
        Assert.True(GainDeviation(second) < GainDeviation(first));
    }

    private static double GainDeviation(LocalLevelWeightedFit fit)
    {
        var mixture = Assert.IsType<LocalLevelMixture>(fit.Posterior);
        var variance = 0.0;
        for (var i = 0; i < mixture.Weights.Length; i++)
        {
            var delta = mixture.Gain(i) - fit.Rounds[^1].Gain;
            variance += mixture.Weights[i] * delta * delta;
        }

        return Math.Sqrt(variance);
    }

    // Deterministic integer innovations and a gain of 0.3, so every prefix
    // has exactly the same readings in the independent calculation.
    private static double[] History(int count)
    {
        var readings = new double[count];
        var level = 0;
        long state = 17;
        for (var i = 0; i < count; i++)
        {
            state = state * 16807 % 2147483647;
            var surprise = (int)(state % 21) - 10;
            readings[i] = level + 10 * surprise;
            level += 3 * surprise;
        }

        return readings;
    }

    // See ReferenceValues/README.md for the first-difference integration.
    private sealed record Reference(double Gain, double Q, double R, double Level,
        double MonthLower, double MonthUpper, double YearLower, double YearUpper);

    private static void Check(LocalLevelWeightedFit fit, Reference expected)
    {
        Assert.True(fit.IsStable);
        var posterior = Assert.IsType<LocalLevelMixture>(fit.Posterior);
        var estimate = fit.Rounds[^1];
        Assert.Equal(estimate, posterior.Summary);
        Assert.InRange(estimate.Count, 512, 4096);
        Assert.Equal(estimate.Count, posterior.Weights.Length);
        Assert.True(estimate.Passes(fit.Rounds[^2]));
        Assert.True(fit.Rounds[^2].Passes(fit.Rounds[^3]));
        var mass = 0.0;
        for (var i = 0; i < posterior.Weights.Length; i++)
        {
            Assert.InRange(posterior.Gain(i), double.Epsilon, Math.BitDecrement(1));
            Assert.InRange(posterior.Weights[i], 0, estimate.LargestWeight);
            mass += posterior.Weights[i];
        }

        Assert.Equal(1, mass, 1e-14);
        Assert.Equal(expected.Gain, estimate.Gain, 2e-4);
        Assert.Equal(expected.Q, estimate.LevelVariance, 0.002 * expected.Q);
        Assert.Equal(expected.R, estimate.MeasurementVariance, 0.002 * expected.R);
        CheckInterval(expected.Level, expected.MonthLower, expected.MonthUpper, estimate.Month, posterior.MonthProbability);
        CheckInterval(12 * expected.Level, expected.YearLower, expected.YearUpper, estimate.Year, posterior.YearProbability);
    }

    private static void CheckInterval(double mean, double lower, double upper, LevelInterval interval, Func<double, double> cdf)
    {
        var tolerance = 0.0005 * (upper - lower);
        Assert.Equal(mean, interval.Mean, tolerance);
        Assert.Equal(lower, interval.Lower, tolerance);
        Assert.Equal(upper, interval.Upper, tolerance);
        Assert.Equal(0.05, cdf(lower), 2e-4);
        Assert.Equal(0.95, cdf(upper), 2e-4);
        Assert.Equal(0.05, cdf(interval.Lower), 1e-12);
        Assert.Equal(0.95, cdf(interval.Upper), 1e-12);
    }
}
