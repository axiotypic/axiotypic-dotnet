// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class LogLinearTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void C09SyntheticChecksEveryCellAndTheGroupedLikelihood(bool sum)
    {
        var counts = new CountFitOptions { RankTolerance = 2e-13, MaxIterations = 80, Tolerance = 1e-11 };
        var options = new LogLinearOptions { Counts = counts, Coding = sum ? CodingOptions.Sum : CodingOptions.Treatment };
        var a = TableAxis.Create<int>("rollover", [0, 1]);
        var b = TableAxis.Create<int>("ejection", [0, 1]);
        var c = TableAxis.Create<string>("severity", ["other", "severe"]);
        var table = CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]);
        var all = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c));
        var profiles = new DesignMatrixBuilder().Intercept()
            .Continuous<int>("a", [0, 0, 1, 1]).Continuous<int>("b", [0, 1, 0, 1]).Build();
        var grouped = new RegressionSpec(profiles, Response.Binomial([9, 29, 19, 37], [55, 63, 51, 65]), Link.Logit);
        var binomial = GeneralizedLinearModel.FitBinomial(grouped, Token).GetFitOrThrow();
        double[] expected = [44, 11, 36, 27, 34, 17, 26, 39];
        double[] probabilities = [1.0 / 5, 3.0 / 7, 1.0 / 3, 3.0 / 5];
        foreach (var sampling in new[] { SamplingPlan.Poisson, SamplingPlan.FixedTotal, SamplingPlan.FixedBy(a, b) })
        {
            var spec = LogLinearSpec.Create(table, all, sampling);
            var fit = Regular(LogLinear.Fit(spec, options, cancellationToken: Token));
            Assert.Same(spec, fit.Spec);
            Assert.Same(options, fit.Options);
            Assert.Equal(counts, fit.Record.Count);
            Assert.Equal(FitStatus.Success, fit.Record.Status);
            Assert.Equal(fit.Poisson.Iterations, fit.Record.Iterations);
            Assert.Equal(2e-13, fit.Basis.ColumnRank.Tolerance);
            Assert.Equal(7, fit.Rank);
            Assert.Equal(1, fit.DegreesOfFreedom);
            Assert.Equal(7 - spec.Sample.FixedTotals.Length, fit.ParameterCount);
            Assert.Empty(fit.Basis.ColumnRank.AliasedColumns);
            Assert.Equal(8, fit.FittedCounts.Length);
            var conditional = fit.ConditionalProbabilities(c);
            var severe = fit.ConditionalProbabilities(c, "severe");
            for (var i = 0; i < 8; i++)
            {
                Near(expected[i], fit.FittedCounts[i]);
                Near((table.Counts[i] - expected[i]) / Math.Sqrt(expected[i]), fit.PearsonResiduals[i]);
                Near(i % 2 == 1 ? probabilities[i / 2] : 1 - probabilities[i / 2], conditional[i]);
                foreach (var bit in new[] { 1, 2, 4 })
                    Near(table.Counts[i] + table.Counts[i ^ bit], fit.FittedCounts[i] + fit.FittedCounts[i ^ bit]);
            }

            for (var i = 0; i < 4; i++)
            {
                Near(probabilities[i], severe[i]);
                Near(binomial.FittedValues[i], severe[i]);
            }

            Near(86848.0 / 65637, fit.Pearson);
            Near(1.3363459086697887, fit.Deviance);
            Near(binomial.Deviance, fit.Deviance);
            var likelihood = 0.0;
            for (var i = 0; i < 8; i++)
                likelihood += table.Counts[i] * Math.Log(expected[i]) - expected[i] - LogFactorial(table.Counts[i]);
            Near(likelihood, fit.Poisson.LogLikelihood);
            foreach (var total in spec.Sample.FixedTotals)
                likelihood -= total * Math.Log(total) - total - LogFactorial(total);
            Near(likelihood, fit.LogLikelihood);
            if (sampling.Kind == SamplingKind.ProductMultinomial)
                Near(binomial.LogLikelihood, fit.LogLikelihood);
        }

        var reordered = table.Reorder(c, a, b);
        var rotated = Regular(LogLinear.Fit(LogLinearSpec.Create(reordered, all, SamplingPlan.FixedBy(b, a)), options, Token));
        for (var i = 0; i < 8; i++)
            Near(expected[i], rotated.FittedCounts[(i % 2) * 4 + i / 2]);
        var events = rotated.ConditionalProbabilities(c, "severe");
        for (var i = 0; i < 4; i++)
            Near(probabilities[i], events[i]);
        Assert.Throws<ArgumentException>("eventKey", () => rotated.ConditionalProbabilities(c, "unknown"));
        Assert.Throws<ArgumentException>("axis", () => rotated.ConditionalProbabilities(TableAxis.Create<int>("x", [0])));
    }

    [Fact]
    public void C38OffsetsFollowActiveCellsAndEmptyProfilesHaveNoProbability()
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        var b = TableAxis.Create<int>("b", [0, 1, 2]);
        var table = CountTable.Create([a, b], [3, 0, 9, 0, 0, 0, 4, 5, 3],
            CellMask.Create([true, false, true, true, true, true, true, true, true]));
        var offset = Offset.LogExposure([1, 100, 2, 120, 130, 140, 1, 2, 3]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedBy(a), offset);
        var fit = Regular(LogLinear.Fit(spec));
        Assert.Same(offset, fit.Spec.Offset);
        Assert.Equal(2, fit.Rank);
        Assert.Equal(0, fit.ParameterCount);
        Assert.Equal(3, fit.DegreesOfFreedom);
        Assert.Equal([0, 2, 6, 7, 8], fit.Basis.Design.RowToCell.ToArray());
        Assert.Equal([0, -1, 1, -1, -1, -1, 2, 3, 4], fit.Basis.Design.CellToRow.ToArray());
        double[] expected = [4, 0, 8, 0, 0, 0, 2, 4, 6];
        var probabilities = fit.ConditionalProbabilities(b);
        for (var i = 0; i < expected.Length; i++)
        {
            Near(expected[i], fit.FittedCounts[i]);
            if (i is >= 3 and <= 5)
                Assert.True(double.IsNaN(probabilities[i]));
            else
                Near(expected[i] / 12, probabilities[i]);
            Assert.Equal(expected[i] == 0, double.IsNaN(fit.PearsonResiduals[i]));
            Assert.Equal(expected[i] == 0, double.IsNaN(fit.DevianceResiduals[i]));
        }
    }

    internal static TableFit Regular(TableFitResult result)
    {
        var fit = Assert.IsType<TableFitResult.Regular>(result).Fit;
        Assert.InRange(fit.MaximumScaledMarginError, 0, 1e-9);
        return fit;
    }

    internal static void Near(double expected, double actual) =>
        Assert.Equal(expected, actual, 1e-10 + 1e-8 * Math.Abs(expected));

    internal static double LogFactorial(long count)
    {
        var sum = 0.0;
        for (var i = 2; i <= count; i++)
            sum += Math.Log(i);
        return sum;
    }
}
