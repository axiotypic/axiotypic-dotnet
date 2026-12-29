// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Reference;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Regression;

public sealed class GaussianFitTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("nist_least_squares.json").GetProperty("cases");
    public static TheoryData<string> Standards => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Standards))]
    public void CertifiedDesignsRetainTheirColumnOrderAndInterceptConvention(string name)
    {
        var test = ReferenceFile.Find(s_cases, name);
        var x = ReferenceFile.Doubles(test.GetProperty("x"));
        var y = ReferenceFile.Doubles(test.GetProperty("y"));
        var builder = new DesignMatrixBuilder();
        if (test.GetProperty("intercept").GetBoolean())
        {
            builder.Intercept();
        }

        var p = x.Length / y.Length;
        var column = new double[y.Length];
        for (var j = 0; j < p; j++)
        {
            for (var i = 0; i < y.Length; i++)
            {
                column[i] = x[i * p + j];
            }

            builder.Continuous($"x{j}", column);
        }

        var spec = new RegressionSpec(builder.Build(), Response.Gaussian(y), Link.Identity);
        var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        Assert.Equal(test.GetProperty("df").GetInt32(), fit.DegreesOfFreedom);
        var expected = ReferenceFile.Doubles(test.GetProperty("coefficients"));
        Assert.Equal(expected.Length, fit.Rank);
        // Same certified-value thresholds as the underlying Numerics NIST suite.
        var tolerance = name == "Filip" ? 2e-7 : 2e-12;
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], fit.Coefficients[i], tolerance * Math.Abs(expected[i]));
        }

        Assert.Equal(test.GetProperty("r2").GetDouble(), fit.RSquared, tolerance);
        // Wampler1 is exact in binary arithmetic. The decimal Wampler2 data leave
        // a small nonzero residual after conversion to double.
        if (name == "Wampler1")
        {
            Assert.Equal(0, fit.ResidualSumOfSquares);
            Assert.Null(fit.OverallTest);
        }
        else
        {
            Assert.Equal(p, fit.OverallTest!.Value.NumeratorDegreesOfFreedom);
        }
    }

    [Fact]
    public void FormulaMatchesSharedDesignAndScalarFitWithOffsets()
    {
        var x = Series.Create(GaussianExample.X.ToArray(), name: "x");
        var y = Series.Create([2d, 3, 6], name: "y");
        var spec = Gaussian(y).On(Intercept + x, offset: Offset.Fixed([1d, -1, 2]));
        var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var scalar = LinearRegression.Fit(GaussianExample.X, GaussianExample.Y);
        var explicitFit = LeastSquares.Solve(spec.Design.AsTensorSpan(), GaussianExample.Y);
        Assert.Same(spec.Design.Schema, fit.Coefficients.Schema);
        Assert.Equal(3, fit.ObservationCount);
        Assert.Equal(2, fit.Rank);
        Assert.Equal(1, fit.DegreesOfFreedom);
        Assert.True(fit.HasResidualVariance);
        Assert.Equal(3, fit.Coefficients[0], 1e-12);
        Assert.Equal(1.5, fit.Coefficients[1], 1e-12);
        Assert.Equal(scalar.Intercept, fit.Coefficients[0], 12);
        Assert.Equal(scalar.Slope, fit.Coefficients[1], 12);
        Assert.Equal(1.5, fit.ResidualSumOfSquares, 12);
        Assert.Equal(1.5, fit.ResidualVariance, 12);
        Assert.Equal(0.75, fit.RSquared, 12);
        Assert.Equal(-1.5 * (Math.Log(Math.PI) + 1), fit.LogLikelihood, 12);
        Assert.Equal(0.5, fit.Covariance[0, 0], 12);
        Assert.Equal(0.75, fit.Covariance[1, 1], 12);
        Assert.Equal(0, fit.Covariance[0, 1], 12);
        Check([2.5, 2, 6.5], fit.FittedValues);
        Check([-0.5, 1, -0.5], fit.Residuals);
        Check(explicitFit.Coefficients, fit.Coefficients.AsReadOnlySpan());
        Check(explicitFit.Residuals, fit.Residuals);

        var slope = Contrast.ForColumn(fit.Schema.Columns[1]);
        var t = fit.TTest(slope.EqualTo());
        Assert.Equal(Math.Sqrt(3), t.Statistic, 12);
        Assert.Equal(t.Statistic, fit.GetCoefficientTest(1).Statistic, 12);
        Assert.Equal(1.0 / 3, t.PValue, 12);
        Assert.Equal(t.Statistic * t.Statistic, fit.WaldTest(slope.EqualTo()).Statistic, 12);
        Assert.Equal(t.PValue, fit.OverallTest!.Value.PValue, 12);
        var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(fit.Schema.Term("x"))).GetFitOrThrow();
        Assert.Equal(3, fit.WaldTest(slope.EqualTo()).Statistic, 1e-12);
        Assert.Equal(3, fit.CompareNested(reduced).Statistic, 1e-12);
        var shuffled = RegressionPermutationTest.Compare(reduced, spec, 6, 17, scheme: PermutationScheme.FreedmanLane,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(3, shuffled.Statistic, 1e-12);
        Assert.Equal(6, shuffled.Permutations);
        Assert.Equal(0, shuffled.Failed);
        Assert.Equal(0, fit.TTest(slope.EqualTo([1.5])).Statistic, 12);
        Assert.Equal(1.5, fit.TTest(slope.EqualTo([1])).Estimate, 12);

        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d], name: "x")];
        var rows = fit.Schema.Transform(frame);
        Assert.Throws<ArgumentException>(() => fit.PredictMean(rows));
        var shifts = Offset.Fixed([2d]);
        Check([8], fit.PredictMean(rows, shifts));
        // With df = 1 the 75th percentile of Student's t is 1.
        var mean = fit.GetConfidenceIntervals(rows, shifts, level: 0.5)[0];
        var observation = fit.GetPredictionIntervals(rows, shifts, level: 0.5)[0];
        Assert.Equal(8, mean.Mean, 12);
        Assert.Equal(8 - Math.Sqrt(3.5), mean.Lower, 12);
        Assert.Equal(8 - Math.Sqrt(5), observation.Lower, 12);
        Assert.Equal(8 + Math.Sqrt(5), observation.Upper, 12);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-0.5)]
    [InlineData(95)]
    [InlineData(double.NaN)]
    public void EveryIntervalRejectsALevelThatIsNotBetweenZeroAndOne(double level)
    {
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var fit = GeneralizedLinearModel.FitGaussian(new(design, Response.Gaussian([1, 2, 3]), Link.Identity)).GetFitOrThrow();
        Action[] intervals =
        [
            () => fit.GetConfidenceIntervals(design, level: level),
            () => fit.GetPredictionIntervals(design, level: level),
            () => new MarginalEstimate(2, 1, 2, 5, 0.1).GetConfidenceInterval(level),
            () => new SatterthwaiteTTest(2, 1, 2, 5, 0.1).GetConfidenceInterval(level),
            () => PairsBootstrap.ConfidenceIntervals(fit, 10, 1, level: level,
                cancellationToken: TestContext.Current.CancellationToken),
        ];

        foreach (var interval in intervals)
        {
            var exception = Assert.Throws<ArgumentOutOfRangeException>(nameof(level), interval);
            Assert.Equal<object>(level, exception.ActualValue);
        }
    }

    [Theory]
    [InlineData(1e8)]
    [InlineData(1e12)]
    [InlineData(4e12)]
    public void TranslationPreservesIntervalsAndJointContrastCovariance(double origin)
    {
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous<double>("x", [origin - 1, origin, origin + 1]).Build();
        var fit = GeneralizedLinearModel.FitGaussian(new RegressionSpec(design, Response.Gaussian(GaussianExample.Y), Link.Identity)).GetFitOrThrow();
        var intervals = fit.GetConfidenceIntervals(design, level: 0.5);
        Assert.Equal(3, intervals[1].Mean, 12);
        Assert.Equal(Math.Sqrt(0.5), intervals[1].Upper - intervals[1].Mean, 12);
        var estimate = fit.Estimate(Contrast.Stack(Contrast.Linear(fit.Schema, [1, origin]),
            Contrast.Linear(fit.Schema, [1, origin + 1])));
        Check([3, 4.5], estimate.Values);
        Assert.Equal(0.5, estimate.Covariance[0, 0], 12);
        Assert.Equal(0.5, estimate.Covariance[0, 1], 12);
        Assert.Equal(1.25, estimate.Covariance[1, 1], 12);
        Assert.Equal(10.5, fit.WaldTest(estimate.Contrast.EqualTo()).Statistic, 12);
    }

    [Fact]
    public void InterceptOnlyIncludesOffsetsAndHasNoOverallTest()
    {
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian([2, 5, 8]), Link.Identity, Offset.Fixed([1d, 2, 3]));
        var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        Assert.Equal(3, fit.Coefficients[0], 12);
        Assert.Equal(2, fit.DegreesOfFreedom);
        Assert.Equal(8, fit.ResidualSumOfSquares, 12);
        Assert.Equal(4, fit.ResidualVariance, 12);
        Assert.Equal(4.0 / 3, fit.Covariance[0, 0], 12);
        Assert.Equal(0, fit.RSquared);
        Assert.Null(fit.OverallTest);
        Check([4, 5, 6], fit.FittedValues);
        Check([5], fit.PredictMean(fit.Schema.Transform(1), Offset.Fixed([2d])));
        var test = fit.Estimate(Contrast.ForColumn(fit.Schema.Columns[0]))[0];
        Assert.Equal(2, test.DegreesOfFreedom);
        var coefficient = fit.GetCoefficientTest(0);
        Assert.Equal(test.Estimate, coefficient.Estimate);
        Assert.Equal(test.StandardError, coefficient.StandardError);
        Assert.Equal(test.Statistic, coefficient.Statistic);
        Assert.Equal(test.PValue, coefficient.PValue);
        Assert.Equal(test.GetConfidenceInterval(), coefficient.GetConfidenceInterval());
        Assert.Equal(3 - Math.Sqrt(4.0 / 3) * Math.Sqrt(2.0 / 3), test.GetConfidenceInterval(0.5).Lower, 12);
    }

    [Fact]
    public void JointTestIsInvariantToRowScalingAndOrderWithNonzeroTargets()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", GaussianExample.X).Build();
        var fit = GeneralizedLinearModel.FitGaussian(new RegressionSpec(design, Response.Gaussian(GaussianExample.Y), Link.Identity)).GetFitOrThrow();
        // Compare the slope with 0.5 and intercept with 2. The test is (1/0.75 + 1/0.5)/2.
        var contrast = Contrast.Stack(Contrast.Linear(fit.Schema, [0, 1e120]),
            Contrast.Linear(fit.Schema, [1e-120, 0]));
        Assert.Equal(5.0 / 3, fit.WaldTest(contrast.EqualTo([0.5e120, 2e-120])).Statistic, 12);
    }

    [Fact]
    public void AnInterceptOrFullIndicatorsFitEveryGroupMean()
    {
        var y = Series.Create([10d, 11, 12, 13, 14, 15], name: "y");
        var g = Series.Create(["A", "A", "B", "B", "C", "C"], name: "g", categories: new CategorySet<string>(["A", "B", "C"]));
        DataFrame frame = [y, g];
        var named = Formula.Gaussian("y");
        var response = Response.Gaussian(y);

        // The residual sum of squares is 1.5. The squares add to 17.5 about the mean and to 955 about zero.
        Check(1 - (1.5 / 17.5),
            new RegressionSpec(new DesignMatrixBuilder().Categorical(g).Intercept().Build(), response, Link.Identity),
            named.On(Formula.Intercept + Formula.Categorical<string>("g")).Bind(frame),
            Gaussian(y).On(Intercept + g));
        Check(1 - (1.5 / 955),
            new RegressionSpec(new DesignMatrixBuilder().Categorical(g, Coding.Indicators()).Build(), response, Link.Identity),
            named.On(Formula.Categorical<string>("g", Coding.Indicators())).Bind(frame),
            Gaussian(y).On(Categorical(g, Coding.Indicators())));

        static void Check(double rSquared, params RegressionSpec[] specs)
        {
            foreach (var spec in specs)
            {
                var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
                double[] expected = [10.5, 10.5, 12.5, 12.5, 14.5, 14.5];
                for (var row = 0; row < expected.Length; row++)
                {
                    Assert.Equal(expected[row], fit.FittedValues[row], 12);
                }

                Assert.Equal(rSquared, fit.RSquared, 12);
            }
        }
    }

    [Fact]
    public void BirthRatesMatchThePublishedTests()
    {
        // Table 2.1 of Rodríguez (2007), https://grodri.github.io/glms/notes/c2.pdf: the decline of the birth rate in 20 countries,
        // with scores for the social setting and for the effort in family planning. Section 2.5 prints the expected results.
        double[] setting = [46, 74, 89, 77, 84, 89, 68, 70, 60, 55, 35, 51, 87, 83, 68, 84, 74, 73, 84, 91];
        double[] effort = [0, 0, 16, 16, 21, 15, 14, 6, 13, 9, 3, 7, 23, 4, 0, 19, 3, 0, 15, 7];
        double[] decline = [1, 10, 29, 25, 29, 40, 21, 0, 13, 4, 0, 7, 21, 9, 7, 22, 6, 2, 29, 11];
        var design = new DesignMatrixBuilder().Intercept().Continuous("setting", setting).Continuous("effort", effort).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(decline), Link.Identity);
        var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        Assert.Equal(694.0, fit.ResidualSumOfSquares, 1);
        Assert.Equal(-2.04, fit.GetCoefficientTest(0).Statistic, 2);
        Assert.Equal(2.51, fit.GetCoefficientTest(1).Statistic, 2);
        Assert.Equal(4.30, fit.GetCoefficientTest(2).Statistic, 2);
        Assert.Equal(24.0, fit.OverallTest!.Value.Statistic, 1);

        var slopes = fit.Estimate(Contrast.Stack(
            Contrast.ForColumn(fit.Schema.Columns[1]), Contrast.ForColumn(fit.Schema.Columns[2])));
        Assert.Equal(24.0, fit.WaldTest(slopes.Contrast.EqualTo()).Statistic, 1);
        var (lower, upper) = slopes[0].GetConfidenceInterval();
        Assert.Equal((0.04, 0.50), (Math.Round(lower, 2), Math.Round(upper, 2)));
        (lower, upper) = slopes[1].GetConfidenceInterval();
        Assert.Equal((0.49, 1.44), (Math.Round(lower, 2), Math.Round(upper, 2)));

        var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(fit.Schema.Term("effort"))).GetFitOrThrow();
        Assert.Equal(18.5, fit.CompareNested(reduced).Statistic, 1);
    }

    [Fact]
    public void JointTestAgreesWithNestedFitAndRetainsOffDiagonalCovariance()
    {
        var design = new DesignMatrixBuilder().Intercept()
            .Categorical<string>("group", ["A", "A", "B", "B", "C", "C"], ["A", "B", "C"]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1, 3, 4, 6, 7, 9]), Link.Identity);
        var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var group = fit.Schema.Term("group");
        var contrast = Contrast.ForTerm(group);
        var effects = fit.Estimate(contrast);
        Check([3, 6], effects.Values);
        Assert.Equal(2, effects.Covariance[0, 0], 12);
        Assert.Equal(1, effects.Covariance[1, 0], 12);
        var change = Contrast.Difference(design, 4, 2);
        var difference = fit.Estimate(change)[0];
        Assert.Equal(3, difference.Estimate, 12);
        Assert.Equal(Math.Sqrt(2), difference.StandardError, 12);
        var joint = fit.WaldTest(contrast.EqualTo());
        var nested = fit.CompareNested(GeneralizedLinearModel.FitGaussian(spec.Without(group)).GetFitOrThrow());
        Assert.Equal(9, joint.Statistic, 12);
        Assert.Equal(2, joint.NumeratorDegreesOfFreedom);
        Assert.Equal(3, joint.DenominatorDegreesOfFreedom);
        Assert.Equal(1 / Math.Pow(7, 1.5), joint.PValue, 12);
        Assert.Equal(joint.Statistic, nested.Statistic, 12);
        Assert.Equal(1, fit.WaldTest(contrast.EqualTo([3, 6])).PValue, 12);
        Assert.Throws<ArgumentException>(() => fit.WaldTest(Contrast.Stack(change, change).EqualTo()));
        Assert.Throws<ArgumentException>(() => fit.TTest(contrast.EqualTo()));
        Assert.Throws<ArgumentException>(() => fit.CompareNested(fit));
        var altered = new RegressionSpec(new DesignMatrixBuilder(6).Intercept().Build(),
            Response.Gaussian([1, 3, 4, 6, 7, 10]), Link.Identity);
        Assert.Throws<ArgumentException>(() => fit.CompareNested(GeneralizedLinearModel.FitGaussian(altered).GetFitOrThrow()));
        var unrelated = new DesignMatrixBuilder().Continuous<double>("z", [2, 1, 2, 3, 4, 5]).Build();
        var other = GeneralizedLinearModel.FitGaussian(new RegressionSpec(unrelated, spec.Response, Link.Identity)).GetFitOrThrow();
        Assert.Throws<ArgumentException>(() => fit.CompareNested(other));
        Assert.Throws<ArgumentException>(() => fit.Estimate(Contrast.ForColumn(other.Schema.Columns[0])));
        Assert.Throws<ArgumentException>(() => fit.PredictMean(unrelated));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void SaturatedModelsHaveEstimatesButNoVarianceInference(int n)
    {
        var builder = new DesignMatrixBuilder(n).Intercept();
        if (n == 2)
        {
            builder.Continuous<double>("x", [0, 1]);
        }

        var fit = GeneralizedLinearModel.FitGaussian(new RegressionSpec(builder.Build(), Response.Gaussian(new double[n]), Link.Identity)).GetFitOrThrow();
        Assert.Equal(0, fit.Coefficients[0]);
        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.False(fit.HasResidualVariance);
        Assert.True(double.IsNaN(fit.Covariance[0, 0]));
        Assert.True(double.IsNaN(fit.ResidualVariance));
        Assert.Null(fit.OverallTest);
        Assert.Throws<InvalidOperationException>(() => fit.Estimate(Contrast.ForColumn(fit.Schema.Columns[0])));
        Assert.Throws<InvalidOperationException>(() => fit.GetPredictionIntervals(fit.Specification.Design));
    }

    [Fact]
    public void MissingInputsAreRetainedEvenWhenTheAffectedTermIsRemoved()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [0, double.NaN, 2]).Build();
        var original = new RegressionSpec(design, Response.Gaussian(GaussianExample.Y), Link.Identity);
        var fit = GeneralizedLinearModel.FitGaussian(original.Without(design.Schema.Term("x")));
        var missing = Assert.IsType<MissingData>(fit.Value);
        Assert.Equal(new MissingObservation("x", 1), Assert.Single(missing.Observations));
    }

    [Fact]
    public void WideAndAliasedDesignsDoNotReturnAnArbitrarySolution()
    {
        foreach (var n in new[] { 2, 3, 4 })
        {
            var x = Enumerable.Range(0, n).ToArray();
            var matrix = new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous("copy", x).Build();
            var fit = GeneralizedLinearModel.FitGaussian(new RegressionSpec(matrix, Response.Gaussian(x), Link.Identity));
            Assert.IsType<RankDeficient>(fit.Value);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(100)]
    [InlineData(1e15)]
    public void ColumnThatIsConstantApartFromRoundingIsRankDeficient(double total)
    {
        // The shares 0.6, 0.3 and 0.1 add up to the double just below 1.
        var sum = 0.6 + 0.3 + 0.1;
        Assert.Equal(Math.BitDecrement(1.0), sum);
        double[] totals = [total, total, sum * total, total, total, total];
        Assert.NotEqual(total, totals[2]);

        Assert.IsType<RankDeficient>(FitWithTotal(totals).Value);
    }

    [Fact]
    public void AColumnFitsOnceItVariesByMoreThanTheTolerance()
    {
        // The intercept and the first predictor rebuild a part of the change, and 0.905 of its size is left. The column and the
        // constant that rebuilds it have a size of √6 each. So the limit is a change of 2√6 × 1e-13 / 0.905 = 5.4e-13.
        Assert.IsType<RankDeficient>(FitWithTotal([1, 1, 1 + 5e-13, 1, 1, 1]).Value);
        Assert.IsType<GaussianFit>(FitWithTotal([1, 1, 1 + 7e-13, 1, 1, 1]).Value);
    }

    [Fact]
    public void NearlyConstantColumnFitsWithoutAnIntercept()
    {
        double[] totals = [1, 1, Math.BitDecrement(1.0), 1, 1, 1];
        var fit = FitWithTotal(totals, intercept: false).GetFitOrThrow();
        var expected = FitWithTotal([1, 1, 1, 1, 1, 1], intercept: false).GetFitOrThrow();
        Assert.Equal(expected.Coefficients[0], fit.Coefficients[0], 12);
        Assert.Equal(expected.Coefficients[1], fit.Coefficients[1], 12);
    }

    [Fact]
    public void TimeStampsWithinOneMinuteFit()
    {
        // Milliseconds since 1970. The response rises by 2 per second.
        const double Start = 1_766_534_400_000;
        double[] offsets = [0, 7_000, 15_000, 31_000, 46_000, 59_000];
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("time", offsets.Select(offset => Start + offset).ToArray()).Build();
        var y = offsets.Select(offset => 5 + 0.002 * offset).ToArray();
        var fit = GeneralizedLinearModel.FitGaussian(new RegressionSpec(design, Response.Gaussian(y), Link.Identity))
            .GetFitOrThrow();
        Assert.Equal(0.002, fit.Coefficients[1], 12);
        Check(y, fit.FittedValues);
    }

    [Fact]
    public void OverflowWhileSubtractingAnOffsetIsNotRankDeficiency()
    {
        var spec = new RegressionSpec(new DesignMatrixBuilder(1).Intercept().Build(),
            Response.Gaussian([double.MaxValue]), Link.Identity, Offset.Fixed([-double.MaxValue]));
        Assert.Throws<OverflowException>(() => GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow());
    }

    private static FitResult<GaussianFit> FitWithTotal(double[] totals, bool intercept = true)
    {
        var builder = new DesignMatrixBuilder();
        if (intercept)
        {
            builder.Intercept();
        }

        var design = builder.Continuous<double>("x", [1, 2, 3, 4, 5, 6]).Continuous("total", totals).Build();
        return GeneralizedLinearModel.FitGaussian(
            new RegressionSpec(design, Response.Gaussian([1.1, 1.9, 3.2, 3.9, 5.1, 5.8]), Link.Identity));
    }

    private static void Check(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 12);
        }
    }
}
