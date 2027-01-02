// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A row without trials can only have a count of 0, so no check of calibration counts it.</summary>
public sealed class CalibrationWithoutTrialsTests
{
    private const int Draws = 200;

    // Half of the counts are low and half are high, so predictions near 5 of 10 are too narrow.
    private static readonly int[] s_hits = [1, 9, 3, 8, 2, 9, 0, 7, 1, 8, 2, 9, 3, 7, 1, 8, 2, 9, 0, 7, 3, 10, 1, 8];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    public void RowsWithoutTrialsChangeNoLeaveOneOutResult(int emptyPerRow)
    {
        var random = new Philox(2463);
        var spacing = emptyPerRow + 1;
        var expected = Check(1);
        var report = Check(spacing);
        Assert.True(report.RejectsUniformity);
        Assert.Equal(CalibrationDirection.TooNarrow, report.Direction);
        Assert.Equal((expected.PValue, expected.Direction), (report.PValue, report.Direction));
        Assert.NotEmpty(report.LeadingObservations);
        Assert.Equal(expected.LeadingObservations.Select(row => (Spread(row.Position), row.Pit, row.Contribution)),
            report.LeadingObservations.Select(row => (row.Position, row.Pit, row.Contribution)));

        // One row with trials keeps its warning. The same terms give an empty row none.
        Assert.Equal(0, Assert.Single(expected.ParetoWarnings).Unit);
        Assert.Equal(Spread(0), Assert.Single(report.ParetoWarnings).Unit);
        Assert.Empty(expected.OmittedPositions);
        Assert.Equal(Enumerable.Range(0, s_hits.Length * spacing).Where(i => i % spacing != emptyPerRow), report.OmittedPositions);

        int Spread(int row) => (row * spacing) + emptyPerRow;

        // Each row with trials comes after the empty rows. It keeps its predictions, its uniform and its likelihoods.
        CalibrationReport Check(int step)
        {
            var source = new Philox(2463);
            var rows = s_hits.Length * step;
            var (hits, trials, uniforms) = (new int[rows], new int[rows], new double[rows]);
            var (terms, predictions) = (new double[Draws * rows], new double[Draws * rows]);
            for (var i = 0; i < rows; i++)
            {
                var full = i % step == step - 1;
                (hits[i], trials[i]) = full ? (s_hits[i / step], 10) : (0, 0);
                uniforms[i] = full ? source.NextDouble() : random.NextDouble();
                for (var draw = 0; draw < Draws; draw++)
                {
                    var at = (draw * rows) + i;
                    predictions[at] = full ? 4 + (draw % 3) : 0;

                    // The likelihood of the first rows varies so much that one draw has nearly all of the weight.
                    terms[at] = i < step ? -0.5 * draw : -1;
                }
            }

            string[] keys = [.. Enumerable.Range(0, rows).Select(i => $"row {i}")];
            var target = new ObservationTarget("hits", keys, "successes", "known trial counts");
            ReadOnlySpan<nint> shape = [1, Draws, rows];
            var likelihood = PointwiseLogLikelihood.FromValues(Fit(Draws), target, new ReadOnlyTensorSpan<double>(terms, shape),
                Response.Binomial(hits, trials), []);
            var pit = likelihood.LooPit(new ReadOnlyTensorSpan<double>(predictions, shape), uniforms, Token);

            // There is still one value for each row, and the value of an empty one is its uniform.
            Assert.Equal(Enumerable.Range(0, rows), pit.Select(row => row.Unit));
            Assert.Equal(trials.Select(count => count == 0), pit.Select(row => row.HasNoTrials));
            Assert.All(pit.Where(row => row.HasNoTrials), row =>
            {
                Assert.Equal(uniforms[row.Unit], row.Value);
                Assert.False(row.HasWarning);
            });
            return pit.CheckCalibration(Draws, uniforms);
        }
    }

    [Fact]
    public void ARowWithoutTrialsNeedsPredictionsOfZeroAndReturnsItsUniform()
    {
        // A weighted average of three equal values of 0.1 can round to another number.
        Assert.Equal(0.1, LooPit([0, 0, 0], 0.1).Value);
        var error = Assert.Throws<ArgumentException>("predictions", () => LooPit([0, 1, 0], 0.3));
        Assert.Contains("chain 0, draw 1, row 0", error.Message, StringComparison.Ordinal);

        static LooPitValue LooPit(double[] predictions, double uniform)
        {
            ReadOnlySpan<nint> shape = [1, 3, 1];
            var target = new ObservationTarget("hits", ["row 0"], "successes", "known trial counts");
            return Assert.Single(PointwiseLogLikelihood.FromValues(Fit(3), target, new ReadOnlyTensorSpan<double>([0.0, 0, 0], shape),
                Response.Binomial([0], [0]), []).LooPit(new ReadOnlyTensorSpan<double>(predictions, shape), [uniform], Token));
        }
    }

    [Fact]
    public void WithASeedAnEmptyRowShiftsTheRandomNumbersOfLaterRows()
    {
        // The simulated counts of the row with a trial are the same each time. Only its random number differs.
        var alone = Check([1]);
        Assert.Equal(alone.PValue, Check([1, 0]).PValue);

        // The documentation warns that this can change the verdict.
        Assert.True(alone.RejectsUniformity);
        Assert.False(Check([0, 1]).RejectsUniformity);

        static CalibrationReport Check(int[] trials)
        {
            var model = new Model();
            model.Parameter("x", new Normal(0, 1));
            model.Observe("hits", new Binomial(0.5), Response.Binomial(new int[trials.Length], trials));
            var check = model.CheckPredictions(model.SamplePrior(Draws, 3, Token), "hits", 4, cancellationToken: Token);
            return check.CheckCalibration(0, cancellationToken: Token);
        }
    }

    [Theory]
    [InlineData("hits", new[] { 0, 2, 4 })]
    [InlineData("words", new[] { 0, 1, 2, 6, 7, 8 })]
    public void APredictiveCheckLeavesOutTheRowsOrCellsWithoutTrials(string name, int[] omitted)
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Observe("hits", new Binomial(0.5), Response.Binomial([0, 9, 0, 1, 0, 10], [0, 10, 0, 10, 0, 10]));
        model.Observe("words", new DirichletMultinomial(1, 1, 1), Response.Multinomial([[0, 0, 0], [4, 0, 1], [0, 0, 0], [0, 7, 0]]));
        var check = model.CheckPredictions(model.SamplePrior(Draws, 3, Token), name, 4, cancellationToken: Token);
        var report = check.CheckCalibration(5, cancellationToken: Token);

        // Every observation keeps the uniform for its position, as in Pit.
        var random = new Philox(5);
        var corrected = check.Pit(5, Token).Select(x => ((Draws * x) + random.NextDouble()) / (Draws + 1)).ToArray();
        int[] kept = [.. Enumerable.Range(0, corrected.Length).Except(omitted)];
        var test = UniformityTest.PitValues([.. kept.Select(i => corrected[i])]);
        Assert.Equal(test.PValue, report.PValue);
        Assert.Equal(omitted, report.OmittedPositions);
        var shares = test.Contributions.ToArray();
        Assert.Equal(Enumerable.Range(0, kept.Length).Where(i => shares[i] > 0).OrderByDescending(i => shares[i]).Take(3)
            .Select(i => (kept[i], corrected[kept[i]], shares[i])),
            report.LeadingObservations.Select(row => (row.Position, row.Pit, row.Contribution)));
        Assert.NotEqual(UniformityTest.PitValues(corrected).PValue, report.PValue);
    }

    [Fact]
    public void WithoutAnyTrialsThereIsNothingToCheck()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Observe("hits", new Binomial(0.5), Response.Binomial([0, 0], [0, 0]));
        var check = model.CheckPredictions(model.SamplePrior(Draws, 3, Token), "hits", 4, cancellationToken: Token);
        Assert.Equal(2, check.Pit(5, Token).Count);
        var error = Assert.Throws<InvalidOperationException>(() => check.CheckCalibration(5, cancellationToken: Token));
        Assert.Contains("No observation of 'hits' has trials", error.Message, StringComparison.Ordinal);

        LooPitValue[] rows = [new(0, 0.3, 0, false) { HasNoTrials = true }, new(1, 0.6, 0, false) { HasNoTrials = true }];
        Assert.Throws<ArgumentException>("values", () => rows.CheckCalibration(Draws, [0.3, 0.6]));
        Assert.Throws<ArgumentException>("values", () => rows.CheckCalibration(Draws, 5));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "This leaves out 1 observation that has no trials.")]
    [InlineData(1200, "This leaves out 1200 observations that have no trials.")]
    public void TheReportSaysHowManyObservationsItLeavesOut(int omitted, string? expected)
    {
        LooPitValue[] rows = [new(7, 0.4, 0, false),
            .. Enumerable.Range(8, omitted).Select(unit => new LooPitValue(unit, 0.5, 0.9, true) { HasNoTrials = true })];
        var report = rows.CheckCalibration(Draws, 5);
        Assert.Equal(expected, report.ToContent(ContentOptions.Default).Blocks.OfType<CalloutBlock>().SingleOrDefault()?.Text.ToString());
        Assert.Equal(Enumerable.Range(8, omitted), report.OmittedPositions);
        Assert.Empty(report.ParetoWarnings);
    }

    private static Posterior Fit(int draws)
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        return model.Sample(new NutsOptions(1) { Chains = 1, Warmup = 10, Draws = draws }, cancellationToken: Token);
    }
}
