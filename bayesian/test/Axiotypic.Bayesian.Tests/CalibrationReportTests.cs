// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Content;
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
        Assert.Contains("\n      47      0.98\n", report.ToString(), StringComparison.Ordinal);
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
            Assert.Equal("""
                The leave-one-out PIT test does not reject an even spread (p = 0.25, level = 0.05).

                Warning: 1 observation has a Pareto k warning. The leave-one-out percentiles may be unreliable.

                Pareto k warnings

                Position  Pareto k
                --------  --------
                       9       0.9

                Largest contributions to the test

                Position    PIT  Contribution
                --------  -----  ------------
                       9  0.125             1

                """.ReplaceLineEndings("\n"), report.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void TheContentHoldsEveryNumberAndEveryParetoWarning()
    {
        var random = new Philox(911);
        LooPitValue[] rows = [.. Enumerable.Range(0, 60).Select(i =>
            new LooPitValue(100 + i, random.NextDouble() / 4, i == 7 ? double.PositiveInfinity : 0.7 + i / 1000.0, i % 2 == 1))];
        var report = rows.CheckCalibration(400, 3UL);
        Assert.True(report.RejectsUniformity);
        Assert.Equal(CalibrationDirection.TooHigh, report.Direction);
        Assert.Equal(30, report.ParetoWarnings.Count);

        var blocks = report.ToContent(new() { MaxRows = null, MaxDigits = 1 }).Blocks;
        Assert.Equal(4, blocks.Length);
        Assert.Equal($"The leave-one-out PIT test rejects an even spread (p = {Digits(report.PValue)}, level = 0.05). " +
            "Predictions look too high.", Assert.Single(Assert.IsType<ParagraphBlock>(blocks[0]).Lines).ToString());
        var warning = Assert.IsType<CalloutBlock>(blocks[1]);
        Assert.Equal(CalloutKind.Warning, warning.Kind);
        Assert.StartsWith("30 observations have", warning.Text.ToString(), StringComparison.Ordinal);
        var warnings = Assert.IsType<TableBlock>(blocks[2]);
        Assert.Null(warnings.Omitted);
        Assert.Equal(report.ParetoWarnings.Select(row => (row.Unit.ToString(CultureInfo.InvariantCulture), Digits(row.ParetoK))),
            warnings.Rows.Select(row => (row[0].ToString(), row[1].ToString())));
        Assert.Equal(report.LeadingObservations.Select(row =>
                (row.Position.ToString(CultureInfo.InvariantCulture), Digits(row.Pit), Digits(row.Contribution))),
            Assert.IsType<TableBlock>(blocks[3]).Rows.Select(row => (row[0].ToString(), row[1].ToString(), row[2].ToString())));

        // The table says how many it leaves out, and the callout still counts them all.
        var shorter = Assert.IsType<TableBlock>(report.ToContent(ContentOptions.Default).Blocks[2]);
        Assert.Equal(20, shorter.Rows.Length);
        Assert.Equal(new OmittedRows(20, 10), shorter.Omitted);
        Assert.Contains("(10 rows not shown)", report.ToString(), StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("options", () => report.ToContent(null!));

        static string Digits(double value) => value.ToString("G4", CultureInfo.InvariantCulture);
    }

    [Fact]
    public void APosteriorCheckSaysThatItReusesTheData()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), [-1, 0, 1, 2]);
        var fit = model.Sample(new NutsOptions(911) { Chains = 1, Warmup = 50, Draws = 50 }, cancellationToken: Token);
        Assert.Equal("This posterior check reuses the training data.", Reuse(fit));
        Assert.Null(Reuse(model.SamplePrior(50, 1, Token)));

        string? Reuse(ParameterDraws draws) => model.CheckPredictions(draws, "y", 2, cancellationToken: Token)
            .CheckCalibration(3, cancellationToken: Token).ToContent(ContentOptions.Default)
            .Blocks.OfType<CalloutBlock>().SingleOrDefault()?.Text.ToString();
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
