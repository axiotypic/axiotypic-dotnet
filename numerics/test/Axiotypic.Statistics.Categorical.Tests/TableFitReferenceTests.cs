// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableFitReferenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C05IndependenceMatchesTheOuterProductIncludingAnObservedZero()
    {
        var a = TableAxis.Create<int>("row", [1, 2, 3]);
        var b = TableAxis.Create<int>("column", [1, 2, 3]);
        var table = CountTable.Create([a, b], [12, 0, 8, 4, 10, 6, 5, 8, 7]);
        var terms = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal);
        var fit = Regular(LogLinear.Fit(spec));
        Assert.Equal(4, fit.DegreesOfFreedom);
        Assert.Equal(4, fit.ParameterCount);
        double[] means = [7, 6, 7];
        double deviance = 0, pearson = 0;
        for (var cell = 0; cell < 9; cell++)
        {
            var n = table.Counts[cell];
            var mean = means[cell % 3];
            Near(mean, fit.FittedCounts[cell]);
            var residual = (n - mean) / Math.Sqrt(mean);
            Near(residual, fit.PearsonResiduals[cell]);
            pearson += residual * residual;
            var contribution = 2 * ((n == 0 ? 0 : n * Math.Log(n / mean)) - n + mean);
            Near(Math.Sign(n - mean) * Math.Sqrt(contribution), fit.DevianceResiduals[cell]);
            deviance += contribution;
        }

        Near(deviance, fit.Deviance);
        Near(pearson, fit.Pearson);
    }

    [Theory]
    [InlineData(1, 11, 39.37595909310634)]
    [InlineData(2, 5, 10.935312790352018)]
    [InlineData(3, 1, 9.034742600436356)]
    public void C11AllInteractionsOfTheRequestedOrderRecoverTheGeneratingMargins(int order, int df, double deviance)
    {
        var source = Tension();
        var axes = source.Axes;
        var table = source.Reorder(axes[3], axes[0], axes[1], axes[2]);
        var positions = table.Axes.ToArray();
        var generators = Enumerable.Range(1, 15).Where(i => BitOperations.PopCount((uint)i) == order)
            .Select(mask => Generator.Of(table.Axes.Where((_, i) => (mask & (8 >> i)) != 0).ToArray())).ToArray();
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(generators), SamplingPlan.Poisson);
        foreach (var coding in new[] { CodingOptions.Treatment, CodingOptions.Sum })
        {
            var fit = Regular(LogLinear.Fit(spec, new LogLinearOptions { Coding = coding }, Token));
            Assert.Equal(df, fit.DegreesOfFreedom);
            Assert.Empty(fit.Basis.ColumnRank.AliasedColumns);
            Near(deviance, fit.Deviance);
            foreach (var generator in generators)
            {
                var margin = table.Margin(generator.Axes.ToArray());
                var totals = new double[margin.Length];
                for (var cell = 0; cell < 16; cell++)
                {
                    var coordinates = table.GetCoordinates(cell);
                    var key = 0;
                    foreach (var axis in generator.Axes)
                        key = 2 * key + coordinates[Array.IndexOf(positions, axis)];
                    totals[key] += fit.FittedCounts[cell];
                }

                for (var i = 0; i < totals.Length; i++)
                    Near(margin[i], totals[i]);
            }
        }
    }

    [Theory]
    [InlineData("WM WD MD", 1, 9.034742600436367)]
    [InlineData("WM WD", 2, 9.29218011670562)]
    [InlineData("WM MD", 2, 10.128171728756334)]
    [InlineData("WD MD", 2, 9.272998039064522)]
    [InlineData("WM D", 3, 10.554170557131037)]
    [InlineData("WD M", 3, 9.568798122222523)]
    [InlineData("MD W", 3, 10.318741930911209)]
    [InlineData("W M D", 4, 10.775585965055829)]
    [InlineData("W M", 5, 11.346346642493806)]
    [InlineData("W D", 5, 12.212107365920504)]
    [InlineData("M D", 5, 33.34349176474056)]
    public void C14TheElevenFixedProfileFitsAgreeWithGroupedLogit(string model, int df, double deviance)
    {
        ArgumentNullException.ThrowIfNull(model);
        var table = Tension();
        var predictors = table.Axes.Take(3).ToArray();
        var outcome = table.Axes[3];
        var terms = model.Split(' ');
        var generators = terms.Select(term => Generator.Of(
            [.. predictors.Where(axis => term.Contains(axis.Name, StringComparison.Ordinal)), outcome])).ToArray();
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(generators), SamplingPlan.FixedBy(predictors));
        var fit = Regular(LogLinear.Fit(spec));

        var builder = new DesignMatrixBuilder().Intercept();
        for (var axis = 0; axis < 3; axis++)
        {
            var name = predictors[axis].Name;
            if (model.Contains(name, StringComparison.Ordinal))
                builder.Continuous<int>(name, Enumerable.Range(0, 8).Select(i => (i >> (2 - axis)) & 1).ToArray());
        }

        foreach (var term in terms.Where(term => term.Length == 2))
            builder.Interaction(term[..1], term[1..]);
        var grouped = new RegressionSpec(builder.Build(), Response.Binomial(High, Totals), Link.Logit);
        var logistic = GeneralizedLinearModel.FitBinomial(grouped, Token).GetFitOrThrow();
        Assert.Equal(df, fit.DegreesOfFreedom);
        Assert.Equal(logistic.Rank, fit.ParameterCount);
        Near(deviance, fit.Deviance);
        Near(deviance, logistic.Deviance);
        Near(logistic.LogLikelihood, fit.LogLikelihood);
        var probability = fit.ConditionalProbabilities(outcome, 1);
        for (var i = 0; i < 8; i++)
        {
            Near(logistic.FittedValues[i], probability[i]);
            Near(Totals[i] * probability[i], fit.FittedCounts[2 * i + 1]);
            Near(Totals[i] * (1 - probability[i]), fit.FittedCounts[2 * i]);
        }
    }

    [Fact]
    public void C29ARepeatedColumnDoesNotRemoveAnActiveZero()
    {
        var original = TableBasisTests.StructuralTable();
        var axes = original.Table.Axes.ToArray();
        // Alternating perturbation on the first 2 by 2 by 2 subtable preserves every pair margin.
        var counts = original.Table.Counts.ToArray();
        foreach (var i in new[] { 0, 1, 4, 5, 8, 9, 12, 13 })
            counts[i] += BitOperations.PopCount((uint)i) % 2 == 0 ? -5 : 5;
        var table = CountTable.Create(axes, counts, original.Table.Support);
        var pairs = GeneratorSet.Maximal(Generator.Of(axes[0], axes[1]), Generator.Of(axes[0], axes[2]),
            Generator.Of(axes[1], axes[2]));
        var reduced = GeneratorSet.Maximal(Generator.Of(axes[0], axes[1]), Generator.Of(axes[2]));
        foreach (var model in new[] { pairs, reduced })
        {
            var fit = Regular(LogLinear.Fit(LogLinearSpec.Create(table, model, SamplingPlan.Poisson)));
            Assert.Equal(14, fit.Poisson.ObservationCount);
            Assert.Equal(model == pairs ? 2 : 7, fit.DegreesOfFreedom);
            for (var cell = 0; cell < 16; cell++)
                Near(table.Support[cell] ? 5 : 0, fit.FittedCounts[cell]);
            Near(80 * Math.Log(2), fit.Deviance);
            Near(40, fit.Pearson);
        }
    }

    [Fact]
    public void C38ChangingExposureUnitsShiftsOnlyTheIntercept()
    {
        var axis = TableAxis.Create<int>("time", [1, 2, 3]);
        var table = CountTable.Create([axis], [2, 4, 9]);
        foreach (var factor in new[] { 1, 5 })
        {
            var offset = Offset.LogExposure([factor, 2 * factor, 3 * factor]);
            var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson, offset);
            var fit = Regular(LogLinear.Fit(spec));
            Assert.Equal(2, fit.DegreesOfFreedom);
            Near(Math.Log(2.5 / factor), fit.Poisson.Coefficients[0]);
            for (var i = 0; i < 3; i++)
                Near(2.5 * (i + 1), fit.FittedCounts[i]);
        }
    }

    [Fact]
    public void FixedTotalsCanExceedTheRangeOfOneObservation()
    {
        const int n = 1_500_000_000;
        var axis = TableAxis.Create<int>("x", [0, 1]);
        var table = CountTable.Create([axis], [n, n]);
        var fit = Regular(LogLinear.Fit(LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedTotal)));
        Assert.Equal(3_000_000_000L, fit.Spec.Sample.FixedTotals[0]);
        Near(n, fit.FittedCounts[0]);
        Near(n, fit.FittedCounts[1]);
        // Central binomial probability C(2n,n)/4^n, with the first correction to Stirling's approximation.
        Near(-0.5 * Math.Log(Math.PI * n) - 1.0 / (8.0 * n), fit.LogLikelihood);
    }

    [Theory]
    [InlineData(0, 11.829877596039712)]
    [InlineData(27_000, 11.951376867044631)]
    [InlineData(-27_000, 11.951378325044631)]
    [InlineData(3_000_000, 1510.8306269965392)]
    [InlineData(-3_000_000, 1512.8306281965401)]
    public void ALargeFixedTotalIsNormalizedAtTheFittedSum(int excess, double expected)
    {
        // Fitted sums differ from the fixed total when a caller accepts a loose tolerance. The expected value is
        // −log P(N) for a Poisson count N of 3e9 whose mean is N + excess, from N log s − s − log N! in 60-digit decimals.
        const int n = 1_500_000_000;
        var axis = TableAxis.Create<int>("x", [0, 1]);
        var sample = LogLinearSpec.Create(CountTable.Create([axis], [n, n]), GeneratorSet.Maximal(), SamplingPlan.FixedTotal).Sample;
        Near(expected, TableMargins.LogLikelihood(sample, [n + excess, n], joint: 0, Token));
    }

    internal static readonly int[] Totals = [34, 26, 39, 41, 32, 37, 29, 38];
    internal static readonly int[] High = [6, 10, 18, 11, 19, 21, 14, 28];

    internal static CountTable Tension()
    {
        string[] names = ["W", "M", "D", "T"];
        var axes = names.Select(name => TableAxis.Create<int>(name, [0, 1])).ToArray();
        var counts = Totals.SelectMany((n, i) => new long[] { n - High[i], High[i] }).ToArray();
        return CountTable.Create(axes, counts);
    }
}
