// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class GskFitTests
{
    private static TableEstimate Shares()
    {
        var level = TableAxis.Create<int>("level", [1, 2, 3]);
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([level], [50, 30, 20]));
        return GskTransform.Proportions(sample, [0, 1, 2], [1, 0, 0, 0, 1, 0, 0, 0, 1]);
    }

    [Fact]
    public void C36TheFirstTwoFunctionsShareAnObservation()
    {
        // Linear functions of three Poisson counts. Subtracting the first function from the second whitens the rows.
        var level = TableAxis.Create<int>("level", [1, 2, 3]);
        var sample = SamplingPlan.Poisson.Apply(CountTable.Create([level], [100, 100, 100]));
        var functions = GskTransform.Delta(sample, [0, 1, 2], [1, 5, 4], [0.1, 0, 0, 0.1, 0.1, 0, 0, 0, 0.1]);
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2]).Build();
        var fit = CategoricalWls.FitCorrelated(functions, design).GetFitOrThrow();
        Assert.Same(functions, fit.Functions);
        Assert.Equal(3, fit.CovarianceRank);
        Assert.Equal(2, fit.ParameterCount);
        Assert.Equal(1, fit.DegreesOfFreedom);
        Near(25.0 / 6, fit.SumOfSquares);
        Near(0.0412268333371637, fit.PValue);
        Near(2.5, fit.FittedValues[1]);
        Near(2.5, fit.Residuals[1]);

        var estimate = fit.Estimate(Contrast.Stack(Contrast.ForColumn(design.Schema.Columns[0]),
            Contrast.ForColumn(design.Schema.Columns[1])));
        Near(1.0 / 6, estimate.Values[0]);
        Near(7.0 / 3, estimate.Values[1]);
        Near(5.0 / 6, estimate.Covariance[0, 0]);
        Near(-1.0 / 3, estimate.Covariance[0, 1]);
        Near(1.0 / 3, estimate.Covariance[1, 1]);
    }

    [Fact]
    public void C36DisjointSharesAgreeWithDiagonalWeights()
    {
        var sample = GskTransformTests.Injuries(SamplingKind.ProductMultinomial);
        var shares = GskTransform.Proportions(sample, [1, 3, 5, 7], [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);
        var design = new DesignMatrixBuilder().Intercept().Continuous("A", [0d, 0, 1, 1]).Continuous("B", [0d, 1, 0, 1]).Build();
        var diagonal = CategoricalWls.Fit(shares, design).GetFitOrThrow();
        var fit = CategoricalWls.FitCorrelated(shares, design).GetFitOrThrow();
        Near(0.67623863681863587, fit.SumOfSquares);
        Near(diagonal.SumOfSquares, fit.SumOfSquares);
        for (var i = 0; i < 4; i++)
            Near(diagonal.FittedValues[i], fit.FittedValues[i]);
        foreach (var column in design.Schema.Columns)
        {
            var contrast = Contrast.ForColumn(column);
            Near(diagonal.Estimate(contrast)[0].StandardError, fit.Estimate(contrast)[0].StandardError);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e10)]
    [InlineData(1e-10)]
    public void C36TheThreeProbabilitiesKeepTheirTotalAndCostOnlyTwoDirections(double unit)
    {
        // Under equal first and second probabilities the means are (t,t,1−2t). Minimize the weighted
        // squared deviations with weights 100/(0.5,0.3,0.2). The information for t is 7600/3.
        var functions = Shares();
        var design = new DesignMatrixBuilder().Continuous("first", [unit, unit, 0]).Continuous("last", [0d, 0, 1]).Build();
        var fit = CategoricalWls.FitCorrelated(functions, design).GetFitOrThrow();
        Assert.Equal(2, fit.CovarianceRank);
        Assert.Equal(1, fit.ParameterCount);
        Assert.Equal(1, fit.DegreesOfFreedom);
        Near(100.0 / 19, fit.SumOfSquares);
        Near(15.0 / 38, fit.FittedValues[0]);
        Near(15.0 / 38, fit.FittedValues[1]);
        Near(4.0 / 19, fit.FittedValues[2]);
        var estimate = fit.Estimate(Contrast.Stack(Contrast.Linear(design.Schema, [unit, 0]),
            Contrast.ForColumn(design.Schema.Columns[1]), Contrast.Linear(design.Schema, [2 * unit, 1])));
        Near(fit.FittedValues[0], estimate.Values[0]);
        Near(3.0 / 7600, estimate.Covariance[0, 0]);
        Near(-6.0 / 7600, estimate.Covariance[0, 1]);
        Near(12.0 / 7600, estimate.Covariance[1, 1]);
        Near(1, estimate.Values[2]);
        Assert.Equal(0, estimate[2].StandardError);
        Assert.True(double.IsNaN(estimate[2].PValue));
        Assert.Equal((estimate.Values[2], estimate.Values[2]), estimate[2].GetConfidenceInterval());
        Assert.Throws<ArgumentOutOfRangeException>(() => estimate[2].GetConfidenceInterval(1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void RepeatingAShareLeavesBothCoefficientsFreeInAnyRowOrder(int unique)
    {
        var level = TableAxis.Create<int>("level", [1, 2, 3]);
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([level], [50, 30, 20]));
        var single = new double[3];
        single[unique] = 1;
        var repeated = Array.ConvertAll(single, x => 1 - x);
        var shares = GskTransform.Proportions(sample, [0, 1],
            [repeated[0], single[0], repeated[1], single[1], repeated[2], single[2]]);
        var design = new DesignMatrixBuilder().Continuous("single", single).Continuous("repeated", repeated).Build();
        var fit = CategoricalWls.FitCorrelated(shares, design).GetFitOrThrow();
        Assert.Equal(2, fit.CovarianceRank);
        Assert.Equal(2, fit.ParameterCount);
        Near(0, fit.SumOfSquares);
        for (var i = 0; i < 3; i++)
            Near(i == unique ? 0.3 : 0.5, fit.FittedValues[i]);
        var contrast = Contrast.ForColumn(design.Schema.Columns[0]);
        Near(0.0021, fit.Estimate(contrast).Covariance[0, 0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e12)]
    [InlineData(-1e12)]
    public void ACommonShiftPreservesTheVariationAboutAFixedMean(double shift)
    {
        var level = TableAxis.Create<int>("level", [1, 2]);
        var sample = SamplingPlan.FixedTotal.Apply(CountTable.Create([level], [75, 25]));
        var scores = GskTransform.Proportions(sample, [0, 1], [shift + 1, shift - 1, shift - 1, shift + 1]);
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var fit = CategoricalWls.FitCorrelated(scores, design).GetFitOrThrow();
        Assert.Equal(0, fit.ParameterCount);
        Near(100.0 / 3, fit.SumOfSquares);
        Near(0.5, fit.Residuals[0]);
        Near(-0.5, fit.Residuals[1]);
        Near(shift, fit.Estimate(Contrast.ForColumn(design.Schema.Columns[0])).Values[0]);
    }

    [Fact]
    public void C36TwoFixedStrataImposeTheSameEquationOnCommonProbabilities()
    {
        var group = TableAxis.Create<int>("group", [0, 1]);
        var choice = TableAxis.Create<int>("choice", [0, 1]);
        var sample = SamplingPlan.FixedBy(group).Apply(CountTable.Create([group, choice], [30, 70, 60, 40]));
        var shares = GskTransform.Proportions(sample, [0, 1, 2, 3], [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);
        var design = new DesignMatrixBuilder().Continuous("a", [1d, 0, 1, 0]).Continuous("b", [0d, 1, 0, 1]).Build();
        var fit = CategoricalWls.FitCorrelated(shares, design).GetFitOrThrow();

        // The two independent observations of a have variances 21/10000 and 24/10000.
        Assert.Equal(2, fit.CovarianceRank);
        Assert.Equal(1, fit.ParameterCount);
        Near(0.44, fit.FittedValues[0]);
        Near(0.56, fit.FittedValues[3]);
        Near(0.00112, fit.Estimate(Contrast.ForColumn(design.Schema.Columns[0])).Covariance[0, 0]);
        Near(20, fit.SumOfSquares);

        // A single coefficient would have to be both 1/2 and 1/4.
        var incompatible = new DesignMatrixBuilder().Continuous("x", [1d, 1, 2, 2]).Build();
        Assert.Throws<ArgumentException>("design", () => CategoricalWls.FitCorrelated(shares, incompatible));
    }

    [Fact]
    public void C38SaturatedAliasesAllowOnlyEstimableContrasts()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("a", [1d, 0, 0])
            .Continuous("b", [0d, 1, 0]).Continuous("c", [0d, 0, 1]).Build();
        var fit = CategoricalWls.FitCorrelated(Shares(), design).GetFitOrThrow();
        Assert.Equal(3, fit.ColumnRank.Rank);
        Assert.Equal(2, fit.ParameterCount);
        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.True(double.IsNaN(fit.PValue));
        Near(0, fit.SumOfSquares);
        Assert.Throws<ArgumentException>("contrast", () => fit.Estimate(Contrast.ForColumn(design.Schema.Columns[1])));
        var difference = fit.Estimate(Contrast.Difference(design, 0, 1));
        Near(0.2, difference.Values[0]);
        Near(0.0076, difference.Covariance[0, 0]);
    }

    [Fact]
    public void C38AConstraintCanDetermineTheEntireModelOrRefuteIt()
    {
        var shares = Shares();
        var common = new DesignMatrixBuilder(3).Intercept().Build();
        var fit = CategoricalWls.FitCorrelated(shares, common).GetFitOrThrow();
        Assert.Equal(0, fit.ParameterCount);
        Assert.Equal(2, fit.DegreesOfFreedom);
        Near(1.0 / 3, fit.FittedValues[2]);
        Near(400.0 / 27, fit.SumOfSquares);
        Assert.Equal(0, fit.Estimate(Contrast.ForColumn(common.Schema.Columns[0]))[0].StandardError);
        var impossible = new DesignMatrixBuilder().Continuous("zero sum", [1d, 0, -1]).Build();
        Assert.Throws<ArgumentException>("design", () => CategoricalWls.FitCorrelated(shares, impossible));
    }

    [Fact]
    public void IdenticalFunctionsDoNotDoubleTheInformation()
    {
        var sample = GskTransformTests.Injuries(SamplingKind.ProductMultinomial);
        var functions = GskTransform.Proportions(sample, [1], [1, 1]);
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var fit = CategoricalWls.FitCorrelated(functions, design).GetFitOrThrow();
        Assert.Equal(1, fit.CovarianceRank);
        Assert.Equal(1, fit.ParameterCount);
        var estimate = fit.Estimate(Contrast.ForColumn(design.Schema.Columns[0]));
        Near(9.0 / 55, estimate.Values[0]);
        Near(9.0 * 46 / (55 * 55 * 55), estimate.Covariance[0, 0]);
    }

    [Fact]
    public void ZeroVarianceAndIndefiniteCovarianceAreRefused()
    {
        var sum = GskTransform.Proportions(GskTransformTests.Scores(), [0, 1, 2], [1, 1, 1]);
        Assert.Throws<ArgumentException>("functions", () =>
            CategoricalWls.FitCorrelated(sum, new DesignMatrixBuilder(1).Intercept().Build()));

        // Every pair alone is valid. The variance in the direction (1,1,1) would be negative.
        double[] indefinite = [1, -0.75, -0.75, -0.75, 1, -0.75, -0.75, -0.75, 1];
        Assert.Throws<ArgumentException>("functions", () =>
            GskProjection.Decompose(new ReadOnlyTensorSpan<double>(indefinite, [3, 3]), new double[3], "functions"));
    }
}
