// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Bayesian;

public sealed class CalibrationReportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0, 2, CalibrationDirection.TooWide, "too wide")]
    [InlineData(0, 0.5, CalibrationDirection.TooNarrow, "too narrow")]
    [InlineData(1, 1, CalibrationDirection.TooHigh, "too high")]
    [InlineData(-1, 1, CalibrationDirection.TooLow, "too low")]
    public void PredictiveChecksDescribeTheFourDepartures(double shift, double scale, CalibrationDirection direction,
        string words)
    {
        var observations = NormalDistribution.Standard.Sample(512, new Philox(685));
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(shift, scale), observations);
        var prior = model.SamplePrior(128, 34, Token);
        var check = model.CheckPredictions(prior, "y", 56, cancellationToken: Token);
        var report = check.CheckCalibration(92, cancellationToken: Token);
        Assert.False(report.IsLeaveOneOut);
        Assert.True(report.RejectsUniformity);
        Assert.Equal(direction, report.Direction);
        Assert.Contains(words, report.ToString(), StringComparison.Ordinal);
        Assert.Empty(report.ParetoWarnings);

        var random = new Philox(92);
        var corrected = check.Pit(92, Token).Select(x => (128 * x + random.NextDouble()) / 129).ToArray();
        var test = UniformityTest.PitValues(corrected);
        Assert.Equal(test.PValue, report.PValue);
        var shares = test.Contributions.ToArray();
        var expected = Enumerable.Range(0, shares.Length).Where(i => shares[i] > 0)
            .OrderByDescending(i => shares[i]).Take(3);
        Assert.Equal(expected, report.LeadingObservations.Select(row => row.Position));
        Assert.All(report.LeadingObservations, row =>
        {
            Assert.Equal(corrected[row.Position], row.Pit);
            Assert.Equal(shares[row.Position], row.Contribution);
        });
    }

    [Fact]
    public void AnUnusualObservationAloneCannotEstablishADirection()
    {
        LooPitValue[] rows = [new(83, 0, 0.2, false)];
        var report = rows.CheckCalibration(99, [0.5]);
        Assert.True(report.RejectsUniformity);
        Assert.Equal(CalibrationDirection.Unclear, report.Direction);
        Assert.Contains("direction is unclear", report.ToString(), StringComparison.Ordinal);
        Assert.Equal(83, Assert.Single(report.LeadingObservations).Position);
        var stricter = rows.CheckCalibration(99, [0.5], level: 0.001);
        Assert.Equal(0.001, stricter.Level);
        Assert.False(stricter.RejectsUniformity);
        Assert.Equal(CalibrationDirection.Unclear, stricter.Direction);
    }

    [Fact]
    public void ParetoWarningsSurviveEvenWhenAnotherRowDominates()
    {
        LooPitValue[] rows = [new(47, 0.5, 0.98, true), new(88, 0, 0.12, false)];
        var report = rows.CheckCalibration(999, [0.5, 0.5]);
        Assert.True(report.IsLeaveOneOut);
        Assert.Equal(88, Assert.Single(report.LeadingObservations).Position);
        Assert.Equal(rows[0], Assert.Single(report.ParetoWarnings));
        Assert.Contains("Pareto k warning at position 47", report.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TextMatchesFSharpRegardlessOfCulture()
    {
        LooPitValue[] rows = [new(9, 0, 0.9, true)];
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("") { NumberFormat = { NumberDecimalSeparator = "," } };
            var report = rows.CheckCalibration(3, [0.5]);
            Assert.Equal("The leave-one-out PIT test does not reject an even spread (p = 0.25, level = 0.05). " +
                "Pareto k warning at position 9 (k = 0.9). The leave-one-out percentiles may be unreliable. " +
                "Position 9 (PIT 0.125) contributes 1.", report.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void InvalidPitsLevelsAndUniformsCannotProduceAReport()
    {
        LooPitValue[] values = [new(0, 0.75, 0.2, false)];
        Assert.Throws<ArgumentException>(() => Array.Empty<LooPitValue>().CheckCalibration(10, 0UL));
        Assert.Throws<ArgumentOutOfRangeException>(() => values.CheckCalibration(0, 0UL));
        Assert.Throws<ArgumentOutOfRangeException>(() => values.CheckCalibration(10, 0UL, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => values.CheckCalibration(10, 0UL, 0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => values.CheckCalibration(10, 0UL, 0));
        Assert.Throws<ArgumentException>(() => values.CheckCalibration(10, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => values.CheckCalibration(10, [double.NaN]));
        values[0] = values[0] with { Value = 1.01 };
        Assert.Throws<ArgumentOutOfRangeException>(() => values.CheckCalibration(10, 0UL));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void CorrectLeaveOneOutPredictionsRejectNearTheNominalRate()
    {
        // A known normal model. Leaving out any row leaves the law unchanged. With only 16 draws,
        // the uncorrected share would hit an endpoint in about two rows out of every twenty.
        const int Trials = 10_000;
        var random = new Philox(685);
        var fit = Fit(16);
        var rejected = 0;
        for (var i = 0; i < Trials; i++)
        {
            var report = CheckNormal(fit, 20, 1, random, (ulong)i + 1);
            if (report.RejectsUniformity)
            {
                rejected++;
            }
        }

        // Use the tolerance set for the PIT test in #683, 2.5 percentage points on either side of 5%.
        Assert.InRange((double)rejected / Trials, 0.025, 0.075);
    }

    [Fact]
    public void HalfTheTrueSpreadFailsTheLeaveOneOutCheck()
    {
        var report = CheckNormal(Fit(128), 512, 0.5, new Philox(685), 62);
        Assert.True(report.IsLeaveOneOut);
        Assert.Empty(report.ParetoWarnings);
        Assert.True(report.RejectsUniformity);
        Assert.Equal(CalibrationDirection.TooNarrow, report.Direction);
        Assert.Contains("leave-one-out", report.ToString(), StringComparison.Ordinal);
    }

    private static Posterior Fit(int draws)
    {
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        return model.Sample(new NutsOptions(685) { Chains = 1, Warmup = 50, Draws = draws }, cancellationToken: Token);
    }

    private static CalibrationReport CheckNormal(Posterior fit, int rows, double scale, Philox random, ulong seed)
    {
        var observed = NormalDistribution.Standard.Sample(rows, random);
        var predictive = new NormalDistribution(0, scale);
        var simulated = predictive.Sample(rows * fit.Draws, random);
        // No unknown parameter enters the prediction. Each observation has the same likelihood at every draw.
        var terms = new double[simulated.Length];
        for (var i = 0; i < rows; i++)
        {
            terms[i] = predictive.LogDensity(observed[i]);
        }

        for (var draw = 1; draw < fit.Draws; draw++)
        {
            Array.Copy(terms, 0, terms, rows * draw, rows);
        }

        var likelihood = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Density,
            new ReadOnlyTensorSpan<double>(terms, [1, fit.Draws, rows]), observed);
        var predictions = new ReadOnlyTensorSpan<double>(simulated, [1, fit.Draws, rows]);
        return likelihood.LooPit(predictions, cancellationToken: Token).CheckCalibration(fit.Draws, seed);
    }
}
