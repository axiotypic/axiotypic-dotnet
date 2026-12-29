// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Benchmarks;
using Axiotypic.Numerics.Conditioning;
using Axiotypic.Statistics.Forecasting;
using static Axiotypic.Numerics.Benchmarks.BenchmarkCheck;

namespace ConditioningStudy;

/// <summary>Known answers for the timed cases. Every check throws if a result is out of bounds.</summary>
internal static class Checks
{
    private const double Small = 1e-12;

    internal static void Run()
    {
        HandResults();
        foreach (var states in new[] { 1, 2, 4, 12 })
        {
            foreach (var (periods, gaps) in Works.Histories)
            {
                new ConditioningSequence(states, periods, gaps).Check();
            }
        }

        foreach (var (periods, gaps) in Works.Histories)
        {
            FixedFit(periods, gaps);
        }

        // Independent integrations of first differences, from LocalLevelWeightingTests.
        Weighted(24, new(0.27118669957572, 590.69200526868, 3777.4150898024, -51.778947106215,
            -170.92587271765, 68.081416686495, -1780.3490610632, 601.71728821215));
        Weighted(120, new(0.32309684281188, 412.43848664527, 2535.3176897777, -259.86392533985,
            -360.63558106908, -159.15750876211, -4177.2317910206, -2069.9172904191));
        Weighted(240, new(0.25162090034228, 236.72883588126, 2714.7824444807, -271.60433410927,
            -370.67677675377, -172.51740576952, -4131.1721769789, -2381.4668409894));
    }

    private static ReadOnlyTensorSpan<double> View(double[] values, int rows) =>
        new(values, [rows, values.Length / rows]);

    // From GaussianConditioningTests and LocalLevelTests, where the calculations are done by hand.
    private static void HandResults()
    {
        var two = GaussianConditioning.Linear([0, 0], View([4, 1, 1, 2], 2), View([1, 0], 1), [0],
            View([1], 1), [5]).Update!;
        Near(5, two.Residual[0], 0);
        Near(4, two.Mean[0], Small);
        Near(1, two.Mean[1], Small);
        Near(0.8, two.Covariance[0, 0], Small);
        Near(0.2, two.Covariance[0, 1], Small);
        Near(1.8, two.Covariance[1, 1], Small);
        Near(-4.223657489421723, two.LogDensity, Small);

        var block = GaussianConditioning.Linear([1], View([1], 1), View([1, 1], 2), [1, -1], View([4, 1, 1, 3], 2),
            [3, -1]).Update!;
        Near(15.0 / 16, block.Mean[0], Small);
        Near(11.0 / 16, block.Covariance[0, 0], Small);
        Near(-3.630421427529236, block.LogDensity, Small);

        // The worked example has a total of 36 with a variance of 14.5, both exact.
        var worked = new LocalLevelForecaster(0.5, 1, 10, 1).Filter([10, 12, 11, 13]);
        Near(12, worked.Level, 0);
        Near(36, worked.Forecast(3).Total.Point, 0);
        Near(14.5, worked.TotalVariance(3), 0);
    }

    private static void FixedFit(int periods, bool gaps)
    {
        var history = ConditioningSequence.Readings(periods, gaps);
        var fit = new LocalLevelForecaster(ConditioningSequence.LevelVariance, 1, 100, 1).Filter(history);
        var updates = ScalarUpdates.Record(history, ConditioningSequence.LevelVariance, 1, 100, 1);
        Near(history.Count(double.IsFinite), updates.Count, 0);
        Near(fit.LogLikelihood, updates.LogDensity, 1e-10);
        Near(fit.Variance, updates.Variance, Small);
        if (periods == 60 && !gaps)
        {
            // The point that #958 reported on other hardware.
            Near(109.68170130441456, fit.Level, Small);
        }
    }

    private sealed record Reference(double Gain, double Q, double R, double Level, double MonthLower, double MonthUpper,
        double YearLower, double YearUpper);

    // The tolerances agreed in docs/forecasting-plan.md.
    private static void Weighted(int periods, Reference expected)
    {
        var fit = LocalLevelWeighting.Fit(Works.Surprises(periods, gaps: false));
        var posterior = fit.Posterior ?? throw new InvalidOperationException("The weighted fit is not stable.");
        var actual = fit.Rounds[^1];
        var mass = 0.0;
        foreach (var weight in posterior.Weights)
        {
            mass += weight;
        }

        Near(1, mass, 1e-14);
        Near(expected.Gain, actual.Gain, 2e-4);
        Near(expected.Q, actual.LevelVariance, 0.002 * expected.Q);
        Near(expected.R, actual.MeasurementVariance, 0.002 * expected.R);
        Interval(expected.Level, expected.MonthLower, expected.MonthUpper, actual.Month);
        Interval(12 * expected.Level, expected.YearLower, expected.YearUpper, actual.Year);
        Near(0.05, posterior.MonthProbability(expected.MonthLower), 2e-4);
        Near(0.95, posterior.MonthProbability(expected.MonthUpper), 2e-4);
        Near(0.05, posterior.YearProbability(expected.YearLower), 2e-4);
        Near(0.95, posterior.YearProbability(expected.YearUpper), 2e-4);
    }

    private static void Interval(double mean, double lower, double upper, LevelInterval actual)
    {
        var tolerance = 0.0005 * (upper - lower);
        Near(mean, actual.Mean, tolerance);
        Near(lower, actual.Lower, tolerance);
        Near(upper, actual.Upper, tolerance);
    }

    /// <summary>
    /// The round must continue the doublings of the library's fit, and agree with a separate solution on differences.
    /// </summary>
    internal static void Settings(double[] history, LocalLevelMixture mixture)
    {
        var fit = LocalLevelWeighting.Fit(history).Posterior
            ?? throw new InvalidOperationException("The weighted fit is not stable.");
        if (!mixture.Normalized.Passes(fit.Normalized))
        {
            throw new InvalidOperationException("The larger round moved by more than the limits for a doubling.");
        }

        var values = Works.Prepare(history).Values;
        for (var i = 0; i < mixture.Weights.Length; i += mixture.Weights.Length / 20)
        {
            var gain = mixture.Gain(i);
            var (profile, model) = LocalLevelProfile.Integrate(values, gain);
            var batch = LevelDifferences.Solve(values, gain * gain, 1 - gain);
            Near(1, profile.Squares / batch.Squares, 1e-10);
            Near(batch.LogDeterminant, profile.LogDeterminant, 1e-10);
            Near(batch.Level, model.Level, 1e-10);
            Near(batch.Variance, model.Variance, 1e-10);
        }
    }
}
