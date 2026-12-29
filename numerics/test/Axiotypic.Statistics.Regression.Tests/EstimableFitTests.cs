// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class EstimableFitTests
{
    // Groups A, B and C have 2, 3 and 3 rows with means 2, 6 and 12. The residual sum of squares is 24 on 5 degrees of
    // freedom, so the variance is 4.8.
    private static readonly string[] s_groups = ["A", "A", "B", "B", "B", "C", "C", "C"];
    private static readonly double[] s_y = [1, 3, 4, 6, 8, 10, 11, 15];

    [Fact]
    public void GroupDifferencesMatchTheHandCalculationAndTheFullRankFit()
    {
        var spec = new RegressionSpec(EveryGroup(), Response.Gaussian(s_y), Link.Identity);
        var fit = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow();
        Assert.Same(spec, fit.Specification);
        Assert.Equal(3, fit.DesignRank.Rank);
        Assert.Equal(5, fit.DegreesOfFreedom);
        var differences = Contrast.Stack(
            Contrast.Linear(spec.Design.Schema, [0, -1, 1, 0], "B - A"),
            Contrast.Linear(spec.Design.Schema, [0, -1, 0, 1], "C - A"),
            Contrast.Linear(spec.Design.Schema, [0, 0, -1, 1], "C - B"),
            Contrast.Linear(spec.Design.Schema, [1, 1, 0, 0], "mean of A"));
        var estimate = fit.Estimate(differences);
        Assert.Same(differences, estimate.Contrast);
        Check(4, 2, estimate[0]);
        Check(10, 2, estimate[1]);
        Check(6, Math.Sqrt(3.2), estimate[2]);
        Check(2, Math.Sqrt(2.4), estimate[3]);
        Assert.Equal(5, estimate[0].DegreesOfFreedom);

        // Both differences share the mean of A, so their covariance is 4.8 / 2.
        Assert.Equal(2.4, estimate.Covariance[0, 1], 1e-12);

        var treatment = new DesignMatrixBuilder().Intercept().Categorical<string>("group", s_groups, ["A", "B", "C"]).Build();
        var full = GeneralizedLinearModel.FitGaussian(new(treatment, Response.Gaussian(s_y), Link.Identity)).GetFitOrThrow();
        for (var i = 0; i < 2; i++)
        {
            var expected = full.GetCoefficientTest(i + 1);
            Check(expected.Estimate, expected.StandardError, estimate[i]);
            Assert.Equal(expected.PValue, estimate[i].PValue, 1e-12);
        }

        // The sum of squares between the groups is 127.5 on 2 degrees of freedom, so F is 63.75 / 4.8.
        var equal = Contrast.Stack(Contrast.Linear(spec.Design.Schema, [0, -1, 1, 0]),
            Contrast.Linear(spec.Design.Schema, [0, -1, 0, 1])).EqualTo();
        var test = fit.WaldTest(equal);
        Assert.Equal(13.28125, test.Statistic, 1e-11);
        Assert.Equal(2, test.NumeratorDegreesOfFreedom);
        Assert.Equal(5, test.DenominatorDegreesOfFreedom);
        Assert.Equal(0, fit.WaldTest(Contrast.Linear(spec.Design.Schema, [0, -1, 1, 0]).EqualTo([4])).Statistic, 1e-12);

        static void Check(double value, double error, MarginalEstimate actual)
        {
            Assert.Equal(value, actual.Estimate, 1e-12);
            Assert.Equal(error, actual.StandardError, 1e-12);
            Assert.Equal(value / error, actual.Statistic, 1e-11);
        }
    }

    [Fact]
    public void ACoefficientThatIsNotEstimableIsRefusedByName()
    {
        var spec = new RegressionSpec(EveryGroup(), Response.Gaussian(s_y), Link.Identity);
        var fit = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow();
        var difference = Contrast.Linear(spec.Design.Schema, [0, 1, -1, 0]);
        foreach (var column in spec.Design.Schema.Columns)
        {
            var single = Contrast.ForColumn(column);
            foreach (var error in new[]
            {
                Assert.Throws<ArgumentException>(() => fit.Estimate(single)),
                Assert.Throws<ArgumentException>(() => fit.Estimate(Contrast.Stack(difference, single))),
                Assert.Throws<ArgumentException>(() => fit.WaldTest(single.EqualTo())),
            })
            {
                Assert.Contains($"'{column.DisplayName}' is not estimable", error.Message, StringComparison.Ordinal);
                Assert.Contains("'in C' is a combination", error.Message, StringComparison.Ordinal);
            }
        }

        // An ordinary fit of the same design still fails.
        Assert.IsType<RankDeficient>(GeneralizedLinearModel.FitGaussian(spec).Value);
        Assert.IsType<RankDeficient>(GeneralizedLinearModel.Fit(spec, TestContext.Current.CancellationToken).Value);
    }

    [Fact]
    public void ErrorsNameTheParameterOfTheCallerAndTheReason()
    {
        var design = EveryGroup();
        var schema = design.Schema;
        var fit = GeneralizedLinearModel.FitEstimable(new(design, Response.Gaussian(s_y), Link.Identity)).GetFitOrThrow();
        var single = Contrast.ForColumn(schema.Columns[1]);
        Contrast first = Contrast.Linear(schema, [0, 1, -1, 0]), second = Contrast.Linear(schema, [0, 0, 1, -1]),
            third = Contrast.Linear(schema, [0, 1, 0, -1]), mean = Contrast.Linear(schema, [1, 1, 0, 0]);
        var other = Contrast.Linear(EveryGroup().Schema, [0, 1, -1, 0]);
        var zero = Contrast.Linear(schema, [0, 0, 0, 0]);

        Assert.Throws<ArgumentNullException>("contrast", () => fit.Estimate(null!));
        Assert.Throws<ArgumentNullException>("hypothesis", () => fit.WaldTest(null!));
        Assert.Throws<ArgumentException>("contrast", () => fit.Estimate(single));
        Assert.Throws<ArgumentException>("contrast", () => fit.Estimate(other));
        Refuses("'in A' is not estimable", single.EqualTo());
        Refuses("schema of the design", other.EqualTo());
        Refuses("independent contrast rows", Contrast.Stack(first, second, third).EqualTo());

        // There are four restrictions and four coefficients, but only three independent columns.
        Refuses("more restrictions than independent columns", Contrast.Stack(first, second, third, mean).EqualTo());

        // Zero cannot be equal to 1, and a test that it is zero says nothing.
        Refuses("positive standard error", zero.EqualTo([1]));
        Refuses("positive standard error", zero.EqualTo());
        var marginal = fit.Estimate(zero)[0];
        Assert.Equal((0, 0), (marginal.Estimate, marginal.StandardError));
        Assert.Equal((double.NaN, double.NaN), (marginal.Statistic, marginal.PValue));

        void Refuses(string reason, LinearHypothesis restrictions) => Assert.Contains(reason,
            Assert.Throws<ArgumentException>("hypothesis", () => fit.WaldTest(restrictions)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AColumnOfZerosIsRefusedForWhatItIs()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("zero", [0, 0, 0]).Build();
        var fit = GeneralizedLinearModel.FitEstimable(new(design, Response.Gaussian([1d, 2, 4]), Link.Identity)).GetFitOrThrow();
        var error = Assert.Throws<ArgumentException>(() => fit.Estimate(Contrast.ForColumn(design.Schema.Columns[1])));
        Assert.Contains("the column 'zero' is zero in every row", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNamesOfTheDataDoNotMatter()
    {
        // The fit makes up names for the columns that it keeps. They must differ from the names of the response, the trials
        // and the offset.
        int[] successes = [1, 2, 1, 3, 2, 4, 3, 5], trials = [6, 7, 5, 8, 6, 9, 7, 8];
        foreach (var name in new[] { "0", "1", "|0", "||0", "0|0" })
        {
            var offset = Offset.Fixed(ReadOnlySeries.Create(Array.ConvertAll(s_y, value => value / 10), name: name + "|"));
            Assert.Equal(3, Rank(Response.Gaussian(ReadOnlySeries.Create(s_y, name: name)), Link.Identity, offset));
            Assert.Equal(3, Rank(Response.Binomial(ReadOnlySeries.Create(successes, name: name),
                ReadOnlySeries.Create(trials, name: name + "0")), Link.Logit, offset));
        }

        static int Rank(Response response, Link link, Offset offset) =>
            GeneralizedLinearModel.FitEstimable(new(EveryGroup(), response, link, offset)).GetFitOrThrow().DesignRank.Rank;
    }

    [Fact]
    public void TheOrderOfTheColumnsCanDecideWhetherACountModelFits()
    {
        // The documented limit: requests over one day in .NET ticks, which take 50 to 500 ms. The start and the end are too
        // close together for the solver, whose limit grows with the number of rows.
        const int Rows = 5000;
        var random = new Philox(3);
        double[] start = new double[Rows], end = new double[Rows], duration = new double[Rows];
        var counts = new int[Rows];
        for (var i = 0; i < Rows; i++)
        {
            start[i] = 6.39e17 + Math.Round(8.64e11 * random.NextDouble() / 128) * 128;
            duration[i] = Math.Round(5e5 + 4.5e6 * random.NextDouble());
            end[i] = start[i] + duration[i];
            counts[i] = random.NextInt32(0, 5);
        }

        var refused = Fit(("start", start), ("end", end), ("duration", duration));
        Assert.IsType<RankDeficient>(refused.Value);
        Assert.Contains("too close to it for the solver", Assert.Throws<InvalidOperationException>(refused.GetFitOrThrow).Message, StringComparison.Ordinal);
        Assert.Equal(3, Fit(("start", start), ("duration", duration), ("end", end)).GetFitOrThrow().DesignRank.Rank);

        FitResult<EstimableFit> Fit(params (string Name, double[] Values)[] columns)
        {
            var builder = new DesignMatrixBuilder().Intercept();
            foreach (var (name, values) in columns)
            {
                builder.Continuous(name, values);
            }

            return GeneralizedLinearModel.FitEstimable(new(builder.Build(), Response.Poisson(counts), Link.Log));
        }
    }

    [Fact]
    public void ASlopeOverTimeStampsMatchesTheSlopeOverElapsedTime()
    {
        double[] elapsed = [0, 7_000, 12_000, 21_000, 33_000, 45_000, 52_000, 59_000];
        var time = Array.ConvertAll(elapsed, value => 1_766_000_000_000 + value);
        var design = new DesignMatrixBuilder().Intercept().Continuous("ms", time)
            .Continuous("s", Array.ConvertAll(time, value => value / 1000)).Build();
        var fit = GeneralizedLinearModel.FitEstimable(new(design, Response.Gaussian(s_y), Link.Identity)).GetFitOrThrow();
        var change = fit.Estimate(Contrast.Linear(design.Schema, [0, 1000, 1]))[0];
        var line = LinearRegression.Fit(elapsed, s_y);
        Assert.Equal(1000 * line.Slope, change.Estimate, 1e-9 * Math.Abs(1000 * line.Slope));
        Assert.Equal(1000 * line.SlopeStandardError, change.StandardError, 1e-9 * 1000 * line.SlopeStandardError);
        Assert.Throws<ArgumentException>(() => fit.Estimate(Contrast.ForColumn(design.Schema.Columns[1])));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CountModelsMatchTheirFullRankFit(bool binomial)
    {
        Response response = binomial ? Response.Binomial([1, 3, 4, 6, 5, 7, 8, 6], 10) : Response.Poisson([1, 3, 4, 6, 8, 10, 11, 15]);
        var link = binomial ? Link.Logit : Link.Log;
        var offset = binomial ? null : Offset.LogExposure([1d, 2, 1, 1, 2, 1, 1, 3]);
        var design = EveryGroup();
        var treatment = new DesignMatrixBuilder().Intercept().Categorical<string>("group", s_groups, ["A", "B", "C"]).Build();
        var full = GeneralizedLinearModel.Fit(new(treatment, response, link, offset),
            TestContext.Current.CancellationToken).GetFitOrThrow();
        var fit = GeneralizedLinearModel.FitEstimable(new(design, response, link, offset)).GetFitOrThrow();
        var expected = full.Estimate(Contrast.ForTerm(treatment.Schema.Term("group")));
        var actual = fit.Estimate(Contrast.Stack(Contrast.Linear(design.Schema, [0, -1, 1, 0]),
            Contrast.Linear(design.Schema, [0, -1, 0, 1])));
        for (var i = 0; i < 2; i++)
        {
            Assert.Null(actual[i].DegreesOfFreedom);
            Assert.Equal(expected[i].Estimate, actual[i].Estimate, 1e-9);
            Assert.Equal(expected[i].StandardError, actual[i].StandardError, 1e-9);
            Assert.Equal(expected[i].PValue, actual[i].PValue, 1e-9);
        }

        var test = fit.WaldTest(actual.Contrast.EqualTo());
        Assert.Null(test.DenominatorDegreesOfFreedom);
        Assert.Equal(full.WaldTest(expected.Contrast.EqualTo()).Statistic, test.Statistic, 1e-8);
        Assert.Throws<ArgumentException>(() => fit.Estimate(Contrast.ForColumn(design.Schema.Columns[1])));
    }

    [Fact]
    public void AFullRankDesignGivesTheOrdinaryEstimates()
    {
        var design = new DesignMatrixBuilder().Intercept().Categorical<string>("group", s_groups, ["A", "B", "C"]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(s_y), Link.Identity);
        var fit = GeneralizedLinearModel.FitEstimable(spec, rankTolerance: 1e-10).GetFitOrThrow();
        Assert.Equal(1e-10, fit.DesignRank.Tolerance);
        Assert.Empty(fit.DesignRank.AliasedColumns);
        var contrast = Contrast.ForTerm(design.Schema.Term("group"));
        var expected = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow().Estimate(contrast);
        Assert.Equal(expected[0], fit.Estimate(contrast)[0]);
        Assert.Equal(expected[1], fit.Estimate(contrast)[1]);
    }

    [Fact]
    public void ADesignWithoutAnInterceptKeepsItsColumns()
    {
        // x and its double repeat each other. Through the origin, the slope over x is 14 / 14.
        var design = new DesignMatrixBuilder().Continuous<double>("x", [1, 2, 3]).Continuous<double>("double", [2, 4, 6]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([2d, 0, 4]), Link.Identity);
        var fit = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow();
        // The residuals are 1, -2 and 1, so the variance is 3 and the standard error is the root of 3 / 14.
        var slope = fit.Estimate(Contrast.Linear(design.Schema, [1, 2]))[0];
        Assert.Equal(1, slope.Estimate, 1e-14);
        Assert.Equal(Math.Sqrt(3.0 / 14), slope.StandardError, 1e-14);
        Assert.Throws<ArgumentException>(() => fit.Estimate(Contrast.Linear(design.Schema, [1, 1])));
    }

    // The arguments are the units of the two columns, the size of the response and the length of the contrast. The last two
    // rows have weights near the limits of a double.
    [Theory]
    [InlineData(1e-300, 1, 1e10, 1)]
    [InlineData(1, 1e-300, 1e10, 1)]
    [InlineData(1e-300, 1e300, 1e10, 1)]
    [InlineData(1e300, 1e-300, 1e-10, 1)]
    [InlineData(1, 2, 1e-200, 1e290)]
    [InlineData(1, 2, 1e200, 1e-290)]
    public void ACoefficientOutOfRangeDoesNotStopAContrastWithinIt(double first, double second, double size, double length)
    {
        // Both columns repeat x = 0..4 in other units. The slope for y = 1, 3, 4, 6, 8 is 1.7, and the residual sum of
        // squares is 0.3 on 3 degrees of freedom, so its standard error is the root of 0.1 / 10.
        double[] x = [0, 1, 2, 3, 4];
        var design = new DesignMatrixBuilder().Intercept().Continuous("first", Array.ConvertAll(x, value => value * first))
            .Continuous("second", Array.ConvertAll(x, value => value * second)).Build();
        var response = Response.Gaussian(Array.ConvertAll([1d, 3, 4, 6, 8], value => value * size));
        var fit = GeneralizedLinearModel.FitEstimable(new(design, response, Link.Identity)).GetFitOrThrow();
        var difference = Contrast.Linear(design.Schema, [0, first * length, second * length]);
        var actual = fit.Estimate(difference)[0];
        Assert.Equal(1.7, actual.Estimate / size / length, 1e-12);
        Assert.Equal(0.1, actual.StandardError / size / length, 1e-12);
        Assert.Equal(17, actual.Statistic, 1e-10);
        Assert.Equal(289, fit.WaldTest(difference.EqualTo()).Statistic, 1e-8);
        Assert.Equal(49, fit.WaldTest(difference.EqualTo([size * length])).Statistic, 1e-8);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1e307, 1e307)]
    [InlineData(1e-307, 1e-307)]
    [InlineData(1e307, 1e300)]
    [InlineData(1e-300, 1e-307)]
    public void ATargetFarFromTheEstimateKeepsItsTestInAnyUnits(double unitOfX, double unitOfY)
    {
        // Both columns repeat x. The slope for y = 1, 3, 4, 6, 8 is 1.7 with a standard error of 0.1, and the mean of y at
        // x = 0 is 1. A target of 10 is 83 standard errors away.
        var x = Array.ConvertAll([0d, 1, 2, 3, 4], value => value * unitOfX);
        var y = Response.Gaussian(Array.ConvertAll([1d, 3, 4, 6, 8], value => value * unitOfY));
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Continuous<double>("again", x).Build();
        var fit = GeneralizedLinearModel.FitEstimable(new(design, y, Link.Identity)).GetFitOrThrow();
        var slope = Contrast.Linear(design.Schema, [0, 1, 1]);
        var unit = unitOfY / unitOfX;
        Assert.Equal(1.7 * unit, fit.Estimate(slope)[0].Estimate, 1e-12 * unit);
        Assert.Equal(83 * 83, fit.WaldTest(slope.EqualTo([10 * unit])).Statistic, 1e-8);

        // The intercept alone, and with the slope. Their variances are 0.06 and 0.01, and their covariance is -0.02.
        var both = Contrast.Stack(Contrast.Linear(design.Schema, [1, 0, 0]), slope);
        double first = 1 - 5, second = 1.7 - 10, determinant = 0.06 * 0.01 - 0.02 * 0.02;
        var expected = (0.01 * first * first + 2 * 0.02 * first * second + 0.06 * second * second) / determinant / 2;
        Assert.Equal(expected, fit.WaldTest(both.EqualTo([5 * unitOfY, 10 * unit])).Statistic, 1e-8);
    }

    [Fact]
    public void FailuresKeepTheirReason()
    {
        var response = Response.Gaussian([1d, 2, 4]);
        var missing = new DesignMatrixBuilder().Intercept().Continuous("x", [1, double.NaN, 3]).Build();
        Assert.IsType<MissingData>(GeneralizedLinearModel.FitEstimable(new(missing, response, Link.Identity)).Value);
        var zero = new DesignMatrixBuilder().Continuous<double>("x", [0, 0, 0]).Build();
        Assert.IsType<RankDeficient>(GeneralizedLinearModel.FitEstimable(new(zero, response, Link.Identity)).Value);
        var separated = new RegressionSpec(EveryGroup(), Response.Bernoulli([0, 0, 1, 1, 1, 1, 1, 1]), Link.Logit);
        Assert.IsType<Separated>(GeneralizedLinearModel.FitEstimable(separated).Value);
        Assert.Throws<ArgumentOutOfRangeException>("rankTolerance",
            () => GeneralizedLinearModel.FitEstimable(new(missing, response, Link.Identity), 0));

        var groups = GroupIndex.Create(Series.Create([1, 1, 2], name: "school"), [1, 2]);
        var local = new DesignMatrixBuilder(3).Intercept().Build();
        Assert.Throws<ArgumentException>("spec",
            () => GeneralizedLinearModel.FitEstimable(new RegressionSpec(local, response, Link.Identity).WithVarying(groups, local)));
    }

    [Fact]
    public void AWideDesignHasNoStandardErrors()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [1, 2]).Continuous<double>("z", [3, 7]).Build();
        var fit = GeneralizedLinearModel.FitEstimable(new(design, Response.Gaussian([1d, 2]), Link.Identity)).GetFitOrThrow();
        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.Equal(2, fit.DesignRank.Rank);
        var difference = Contrast.Difference(design, 1, 0);
        Assert.True(fit.DesignRank.IsEstimable(difference));
        Assert.Throws<InvalidOperationException>(() => fit.Estimate(difference));
    }

    private static DesignMatrix EveryGroup()
    {
        var builder = new DesignMatrixBuilder().Intercept();
        foreach (var group in new[] { "A", "B", "C" })
        {
            builder.Continuous($"in {group}", Array.ConvertAll(s_groups, value => value == group ? 1d : 0));
        }

        return builder.Build();
    }
}
