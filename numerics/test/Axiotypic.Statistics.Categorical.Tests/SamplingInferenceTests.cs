// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class SamplingInferenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void C09TheCovarianceMatchesItsClosedFormForEachSamplingPlan(bool sum)
    {
        var (table, all) = Injuries();
        double[] means = [44, 11, 36, 27, 34, 17, 26, 39];

        // One residual degree of freedom leaves one direction outside the model, and its signs alternate.
        var length = means.Sum(mean => 1 / mean);
        foreach (var plan in new[] { SamplingPlan.Poisson, SamplingPlan.FixedTotal, SamplingPlan.FixedBy(table.Axes[0], table.Axes[1]) })
        {
            var fit = Fit(table, all, plan, sum ? CodingOptions.Sum : CodingOptions.Treatment);
            var inference = SamplingInference.From(fit, Token);
            Assert.Same(fit, inference.Fit);
            Check(inference, (i, j) => (i == j ? means[i] : 0) - Sign(i) * Sign(j) / length - Fixed(fit, means, i, j));
        }

        static int Sign(int cell) => (cell ^ (cell >> 1) ^ (cell >> 2)) % 2 == 0 ? 1 : -1;
    }

    [Fact]
    public void C10AMarginThatThePlanDoesNotFixKeepsItsVariance()
    {
        var (table, all) = Injuries();
        var inference = SamplingInference.From(Fit(table, all, SamplingPlan.FixedBy(table.Axes[0])), Token);
        var counts = inference.ExpectedCovariance([0, 1, 2, 3, 4, 5, 6, 7]);

        // The fitted pair margins equal the observed ones, so each has the variance of a binomial count.
        Near(0, Sum(counts, [0, 1, 2, 3]));
        Near(0, Sum(counts, [4, 5, 6, 7]));
        Near(55.0 * 63 / 118, Sum(counts, [0, 1]));
        Near(51.0 * 65 / 116, Sum(counts, [4, 5]));
        Near((55.0 * 63 / 118) + (51.0 * 65 / 116), Sum(counts, [0, 1, 4, 5]));
    }

    [Fact]
    public void C15LogOddsHaveTheirLogisticCovariance()
    {
        var (table, all) = Injuries();
        var profiles = new DesignMatrixBuilder().Intercept()
            .Continuous<int>("a", [0, 0, 1, 1]).Continuous<int>("b", [0, 1, 0, 1]).Build();
        var grouped = new RegressionSpec(profiles, Response.Binomial([9, 29, 19, 37], [55, 63, 51, 65]), Link.Logit);
        var logistic = GeneralizedLinearModel.FitBinomial(grouped, Token).GetFitOrThrow();
        var expected = logistic.Estimate(Contrast.Stack([.. Enumerable.Range(0, 4)
            .Select(i => Contrast.Linear(profiles.Schema, profiles.RowSpan(i), $"profile {i}"))])).Covariance;

        // A log contrast inside a profile has the same variance whether or not the profile totals are fixed.
        foreach (var plan in new[] { SamplingPlan.Poisson, SamplingPlan.FixedBy(table.Axes[0], table.Axes[1]) })
        {
            var logs = SamplingInference.From(Fit(table, all, plan), Token)
                .ExpectedCovariance([0, 1, 2, 3, 4, 5, 6, 7], MeanScale.Log);
            for (var i = 0; i < 4; i++)
            {
                for (var j = 0; j < 4; j++)
                {
                    int r = 2 * i, s = 2 * j;
                    Near(expected[i, j], logs[r + 1, s + 1] - logs[r + 1, s] - logs[r, s + 1] + logs[r, s]);
                }
            }
        }
    }

    [Fact]
    public void C25AFittedCountHasThePublishedLeverageAndStandardError()
    {
        // Two columns are independent in each level of O. The counts are made up. The totals of the first cell are those of
        // the worked example: 80 and 281 of the 1548 in its level, and 2385 in all.
        var o = TableAxis.Create<int>("O", [0, 1]);
        var r = TableAxis.Create<int>("R", [0, 1]);
        var a = TableAxis.Create<int>("A", [0, 1]);
        var table = CountTable.Create([o, r, a], [14, 66, 267, 1201, 200, 217, 210, 210]);
        var terms = GeneratorSet.Maximal(Generator.Of(o, r), Generator.Of(o, a));

        var poisson = Fit(table, terms, SamplingPlan.Poisson);
        Near(80.0 * 281 / 1548, poisson.FittedCounts[0]);
        var variance = SamplingInference.From(poisson, Token).ExpectedCovariance([0])[0, 0];
        Assert.Equal(0.2238230208, variance / poisson.FittedCounts[0], 5e-11);
        Near(poisson.Poisson.Leverage[0], variance / poisson.FittedCounts[0]);

        var total = SamplingInference.From(Fit(table, terms, SamplingPlan.FixedTotal), Token).ExpectedCovariance([0])[0, 0];
        Assert.Equal(1.778180926, Math.Sqrt(total), 5e-10);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void C35AnAliasedColumnAndTheCodingDoNotChangeTheCovariance(bool sum)
    {
        var source = TableBasisTests.StructuralTable();
        var axes = source.Table.Axes;
        var terms = GeneratorSet.Maximal(
            Generator.Of(axes[0], axes[1]), Generator.Of(axes[0], axes[2]), Generator.Of(axes[1], axes[2]));
        var means = source.Table.Counts.ToArray().Select(n => (double)n).ToArray();
        foreach (var plan in new[] { SamplingPlan.Poisson, SamplingPlan.FixedTotal, SamplingPlan.FixedBy(axes[0], axes[1]) })
        {
            var fit = Fit(source.Table, terms, plan, sum ? CodingOptions.Sum : CodingOptions.Treatment);
            Assert.Single(fit.Basis.ColumnRank.AliasedColumns);
            var inference = SamplingInference.From(fit, Token);

            // Every fitted mean is five. Two directions are outside the model: signs that alternate over the first two axes,
            // times each contrast of the three levels that are possible everywhere.
            Check(inference, (i, j) =>
            {
                if (means[i] == 0 || means[j] == 0)
                    return 0;

                var outside = i % 4 < 3 && j % 4 < 3
                    ? Sign(i) * Sign(j) * ((i % 4 == j % 4 ? 1 : 0) - (1.0 / 3)) / 4 : 0;
                return 5 * ((i == j ? 1 : 0) - outside) - Fixed(fit, means, i, j);
            });
            Assert.Throws<ArgumentException>("cells", () => inference.ExpectedCovariance([0, 3], MeanScale.Log));
        }

        static int Sign(int cell) => (cell / 8 + cell / 4) % 2 == 0 ? 1 : -1;
    }

    [Fact]
    public void C38ASaturatedFitHasTheCovarianceAndTheLikelihoodOfTheObservedCounts()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1, 2]);
        var table = CountTable.Create([a, b], [2, 4, 9, 7, 1, 12]);
        var terms = GeneratorSet.Maximal(Generator.Of(a, b));
        var one = new MultinomialDistribution(15, [2.0 / 15, 4.0 / 15, 9.0 / 15]);
        var two = new MultinomialDistribution(20, [7.0 / 20, 1.0 / 20, 12.0 / 20]);
        var law = new ProductMultinomialDistribution(one, two);

        var fit = Fit(table, terms, SamplingPlan.FixedBy(a));
        var inference = SamplingInference.From(fit, Token);
        Assert.Equal(4, fit.ParameterCount);
        Near(law.LogProbability([2, 4, 9, 7, 1, 12]), fit.LogLikelihood);
        Check(inference, law.Covariance);
        Near((1.0 / 9) - (1.0 / 15), inference.ExpectedCovariance([2], MeanScale.Log)[0, 0]);

        Check(SamplingInference.From(Fit(table, terms, SamplingPlan.Poisson), Token), (i, j) => i == j ? table.Counts[i] : 0);
    }

    [Theory]
    [InlineData(SamplingKind.Poisson, 1.469933184855234, 1.2828507795100224, 3.247216035634744, 4.5300668151447665)]
    [InlineData(SamplingKind.Multinomial, 1.273211873379824, 0.7582606155755961, 2.066888166782285, 3.0546569790791924)]
    [InlineData(SamplingKind.ProductMultinomial, 0.84924352968282, -0.3723216342830812, -0.4769218953997389, 4.5300668151447665)]
    public void C38AnOffsetEntersThroughTheFittedMeans(SamplingKind kind, params double[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1, 2]);
        var table = CountTable.Create([a, b], [6, 16, 36, 45, 20, 60]);
        var terms = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b));
        var plan = kind switch
        {
            SamplingKind.Poisson => SamplingPlan.Poisson,
            SamplingKind.Multinomial => SamplingPlan.FixedTotal,
            _ => SamplingPlan.FixedBy(a)
        };

        // A constant factor in the exposure moves only the intercept.
        foreach (var factor in new[] { 1.0, 5 })
        {
            var exposure = new double[] { 1, 2, 3, 3, 1, 2 }.Select(value => value * factor).ToArray();
            var spec = LogLinearSpec.Create(table, terms, plan, Offset.LogExposure(exposure));
            var row = SamplingInference.From(Regular(LogLinear.Fit(spec, new LogLinearOptions(), Token)), Token)
                .ExpectedCovariance([0, 1, 2, 3]);
            for (var i = 0; i < 4; i++)
                Near(expected[i], row[0, i]);
        }
    }

    [Fact]
    public void AModelWithOnlyItsFixedTotalsHasNoVariance()
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        var table = CountTable.Create([a], [2, 4, 9]);
        var exposure = Offset.LogExposure([1, 2, 3]);
        var conditional = Regular(LogLinear.Fit(
            LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedTotal, exposure), new LogLinearOptions(), Token));
        Assert.Equal(0, conditional.ParameterCount);
        Check(SamplingInference.From(conditional, Token), (_, _) => 0);

        var poisson = Regular(LogLinear.Fit(
            LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson, exposure), new LogLinearOptions(), Token));
        double[] means = [2.5, 5, 7.5];
        Check(SamplingInference.From(poisson, Token), (i, j) => means[i] * means[j] / 15);
    }

    [Fact]
    public void AnEmptyProfileAddsNothingAndHasNoLogMean()
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var with = CountTable.Create([a, b], [3, 7, 0, 0, 8, 2]);
        var inference = SamplingInference.From(Fit(with, GeneratorSet.Maximal(Generator.Of(b)), SamplingPlan.FixedBy(a)), Token);

        // Both profiles have a total of 10 and share the probability 11/20.
        Assert.Equal(1, inference.Fit.ParameterCount);
        Check(inference, (i, j) => i / 2 == 1 || j / 2 == 1 ? 0 : (i % 2 == j % 2 ? 1 : -1) * 100 * (11.0 / 20) * (9.0 / 20) / 20);
        var exception = Assert.Throws<ArgumentException>("cells", () => inference.ExpectedCovariance([0, 2], MeanScale.Log));
        Assert.StartsWith("Cell 2 has a fitted count of zero", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACellWithNearlyAllOfALargeTotalKeepsItsPrecision()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var table = CountTable.Create([a], [1, 2_000_000_000]);
        var fit = Fit(table, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.FixedTotal);
        const double variance = 2e9 / 2_000_000_001;
        Check(SamplingInference.From(fit, Token), (i, j) => i == j ? variance : -variance);
    }

    [Fact]
    public void CellsCanRepeatAndCanBeInAnyOrder()
    {
        var (table, all) = Injuries();
        var inference = SamplingInference.From(Fit(table, all, SamplingPlan.FixedTotal), Token);
        var full = inference.ExpectedCovariance([0, 1, 2, 3, 4, 5, 6, 7]);
        int[] cells = [6, 0, 6];
        var part = inference.ExpectedCovariance(cells);
        for (var i = 0; i < 3; i++)
        {
            for (var j = 0; j < 3; j++)
                Assert.Equal(full[cells[i], cells[j]], part[i, j]);
        }

        Assert.Equal(0, inference.ExpectedCovariance([]).RowCount);
    }

    [Fact]
    public void InvalidRequestsAreArgumentErrors()
    {
        var (table, all) = Injuries();
        var fit = Fit(table, all, SamplingPlan.FixedTotal);
        var inference = SamplingInference.From(fit, Token);
        Assert.Throws<ArgumentNullException>("fit", () => SamplingInference.From(null!, Token));
        Assert.Throws<ArgumentOutOfRangeException>("cells", () => inference.ExpectedCovariance([-1]));
        Assert.Throws<ArgumentOutOfRangeException>("cells", () => inference.ExpectedCovariance([0, 8]));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => inference.ExpectedCovariance([0], (MeanScale)2));
        using var source = new CancellationTokenSource();
        source.Cancel();
        var canceled = Assert.Throws<OperationCanceledException>(() => SamplingInference.From(fit, source.Token));
        Assert.Equal(source.Token, canceled.CancellationToken);
    }

    [Fact]
    public void ColumnsWithoutTheFixedTotalsAreRefused()
    {
        // One constant column holds the grand total but not the two row totals.
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var table = CountTable.Create([a, b], [5, 5, 5, 5]);
        var constant = new NumericMatrix<double>([0.5, 0.5, 0.5, 0.5], 4, 1);
        double[] roots = [.. Enumerable.Repeat(Math.Sqrt(5), 4)];
        var direction = SamplingInference.FindFixedDirections(SamplingPlan.FixedTotal.Apply(table), constant, roots, out var count);
        Assert.Equal(1, count);
        Near(1, Assert.Single(direction));
        Assert.Throws<InvalidOperationException>(() =>
            SamplingInference.FindFixedDirections(SamplingPlan.FixedBy(a).Apply(table), constant, roots, out _));
    }

    // Checks every pair of cells on both scales, the zero variance of each fixed total and the number of parameters.
    private static void Check(SamplingInference inference, Func<int, int, double> expected)
    {
        var fit = inference.Fit;
        var means = fit.FittedCounts.ToArray();
        var cells = Enumerable.Range(0, means.Length).ToArray();
        var counts = inference.ExpectedCovariance(cells);
        var active = fit.Spec.Sample.ActiveCells.ToArray();
        var logs = inference.ExpectedCovariance(active, MeanScale.Log);
        foreach (var i in cells)
        {
            foreach (var j in cells)
            {
                Near(expected(i, j), counts[i, j]);
                Assert.Equal(counts[i, j], counts[j, i]);
            }
        }

        var share = 0.0;
        for (var i = 0; i < active.Length; i++)
        {
            share += counts[active[i], active[i]] / means[active[i]];
            for (var j = 0; j < active.Length; j++)
                Near(expected(active[i], active[j]) / (means[active[i]] * means[active[j]]), logs[i, j]);
        }

        Near(fit.ParameterCount, share);
        var sample = fit.Spec.Sample;
        for (var k = 0; k < sample.FixedTotals.Length; k++)
        {
            var profile = active.Where(cell => sample.StratumByCell[cell] == k).ToArray();
            foreach (var i in cells)
                Assert.InRange(profile.Sum(cell => counts[i, cell]), -1e-9, 1e-9);
        }
    }

    private static double Fixed(TableFit fit, double[] means, int i, int j)
    {
        var sample = fit.Spec.Sample;
        return sample.Kind != SamplingKind.Poisson && sample.StratumByCell[i] == sample.StratumByCell[j]
            ? means[i] * means[j] / sample.FixedTotals[sample.StratumByCell[i]] : 0;
    }

    private static double Sum(NumericMatrix<double> covariance, int[] cells) =>
        cells.Sum(i => cells.Sum(j => covariance[i, j]));

    private static TableFit Fit(CountTable table, GeneratorSet terms, SamplingPlan plan, CodingOptions? coding = null) =>
        Regular(LogLinear.Fit(LogLinearSpec.Create(table, terms, plan),
            new LogLinearOptions { Coding = coding ?? CodingOptions.Treatment }, Token));

    private static (CountTable Table, GeneratorSet Terms) Injuries()
    {
        var a = TableAxis.Create<int>("rollover", [0, 1]);
        var b = TableAxis.Create<int>("ejection", [0, 1]);
        var c = TableAxis.Create<string>("severity", ["other", "severe"]);
        var table = CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]);
        return (table, GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c)));
    }
}
