// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Gaussian fits whose terms nearly cancel, so that rounding can change the residuals and the tests.</summary>
/// <remarks>
/// Three groups have ten rows each. The noise has a standard deviation of about one. The fit with time from zero has the
/// same groups, residuals and tests as the others, and its terms do not cancel.
/// </remarks>
public sealed class GaussianLostDigitsTests
{
    private const int Groups = 3;
    private const int Times = 10;
    private const double Unix = 1.75e9;

    private static readonly double[] s_noise =
    [
        0.3, -1.1, 0.8, 1.4, -0.2, -0.9, 0.1, 0.6, -1.7, 0.5, 1.2, -0.4, -0.7, 0.9, 0.2,
        -1.3, 1.6, -0.1, 0.4, -0.8, 1.1, -0.6, 0.7, -1.5, 1.0, 0.0, -0.3, 1.3, -1.0, -0.5,
    ];

    public static TheoryData<double, double, double> SteepTrends => new()
    {
        { 2016, 1, 1e13 },
        { Unix, 86400, 1e11 },
        { Unix, 60, 1e9 },
        { Unix, 1, 1e6 },
        { Unix, 1, 1e9 },
        { 1000 * Unix, 1, 1e6 },
    };

    [Theory]
    [MemberData(nameof(SteepTrends))]
    public void EveryTestOfASteepTrendFarFromZeroIsRefused(double origin, double step, double slope)
    {
        var fit = Fit(origin, step, slope);
        var difference = Difference(fit.Schema);
        var spec = fit.Specification;
        var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(fit.Schema.Term("group"))).GetFitOrThrow();
        Refuses(() => fit.GetCoefficientTest(0));
        Refuses(() => fit.TTest(difference.EqualTo()));
        Refuses(() => fit.Estimate(difference));
        Refuses(() => fit.WaldTest(difference.EqualTo()));
        Refuses(() => fit.CompareNested(reduced));
        Refuses(() => fit.GetConfidenceIntervals(spec.Design));
        Refuses(() => fit.GetPredictionIntervals(spec.Design));
        Refuses(() => fit.WithErrors(ErrorMethod.UnequalVariance()));
        Refuses(() => PairsBootstrap.ConfidenceIntervals(fit, replicates: 2, seed: 1));
        Refuses(() => ParametricBootstrapTest.Compare(reduced, fit, replicates: 2, seed: 1));
        Refuses(() => RegressionPermutationTest.Compare(reduced, spec, 2, seed: 1, scheme: PermutationScheme.FreedmanLane));
        Assert.Null(fit.OverallTest);

        // The estimates and predictions stay available.
        Assert.True(double.IsFinite(fit.Coefficients[0]));
        Assert.Equal(spec.Design.RowCount, fit.PredictMean(spec.Design).Length);
    }

    [Theory]
    [MemberData(nameof(SteepTrends))]
    public void ASavedFitMakesTheSameDecision(double origin, double step, double slope)
    {
        var refused = Reload(Fit(origin, step, slope));
        Refuses(() => refused.WaldTest(Difference(refused.Schema).EqualTo()));
        Assert.Null(refused.OverallTest);

        // A trend that is a million times less steep loses few digits.
        var fit = Fit(origin, step, slope / 1e6);
        var accepted = Reload(fit);
        Assert.Equal(fit.TTest(Difference(fit.Schema).EqualTo()), accepted.TTest(Difference(accepted.Schema).EqualTo()));
        Assert.Equal(fit.OverallTest, accepted.OverallTest);
        Assert.NotNull(fit.OverallTest);
    }

    [Theory]
    [InlineData(2016, 1)]
    [InlineData(Unix, 86400)]
    [InlineData(Unix, 60)]
    [InlineData(Unix, 1)]
    [InlineData(1000 * Unix, 1)]
    public void ATestThatIsNotRefusedIsAccurate(double origin, double step)
    {
        var refused = 0;
        var answered = 0;
        for (var slope = 0.1; slope < 1e12; slope *= 1.7)
        {
            var fit = Fit(origin, step, slope);
            var near = Fit(0, 1, slope);
            var expected = near.TTest(Difference(near.Schema).EqualTo()).Statistic;
            double statistic;
            try
            {
                statistic = fit.TTest(Difference(fit.Schema).EqualTo()).Statistic;
            }
            catch (InvalidOperationException)
            {
                refused++;
                continue;
            }

            // Once the terms are large enough to refuse, every larger slope is refused too.
            Assert.Equal(0, refused);
            Assert.Equal(expected, statistic, 0.01);
            answered++;
        }

        Assert.True(answered > 0);
        Assert.True(refused > 0);
    }

    [Theory]
    [MemberData(nameof(SteepTrends))]
    public void AnInterceptKeepsTheDigits(double origin, double step, double slope)
    {
        // With an intercept, the solver measures each predictor from an origin of its own.
        var fit = Fit(origin, step, slope, intercept: true);
        var near = Fit(0, 1, slope, intercept: true);
        var expected = near.GetCoefficientTest(1).Statistic;
        Assert.Equal(expected, fit.GetCoefficientTest(1).Statistic, 1e-6);
        Assert.NotNull(fit.OverallTest);
    }

    [Fact]
    public void ALargeResponseWhoseTermsDoNotCancelIsTested()
    {
        // The largest response is 9e14, so a double still holds steps of an eighth. No origin would add digits.
        var fit = Fit(0, 1, 1e14);
        Assert.True(double.IsFinite(fit.TTest(Difference(fit.Schema).EqualTo()).Statistic));
        Assert.NotNull(fit.OverallTest);
    }

    [Fact]
    public void ManyUnrelatedPredictorsOfALargeResponseAreTested()
    {
        // Each pair of columns is at right angles. The lengths of their terms add up to eight times the length of the sum.
        const int Rows = 128;
        const int Columns = 64;
        var builder = new DesignMatrixBuilder();
        for (var j = 0; j < Columns; j++)
        {
            builder = builder.Continuous<double>("x" + j, [.. Enumerable.Range(0, Rows).Select(i => Sign(i, j))]);
        }

        double[] response = [.. Enumerable.Range(0, Rows).Select(i => s_noise[i % s_noise.Length] +
            Enumerable.Range(0, Columns).Sum(j => 1e13 * Sign(i, j)))];
        var fit = Fit(builder.Build(), response);
        Assert.True(double.IsFinite(fit.GetCoefficientTest(0).Statistic));

        static double Sign(int row, int column) => int.IsEvenInteger(int.PopCount(row & column)) ? 1 : -1;
    }

    [Fact]
    public void AMeanFarFromZeroDoesNotCountWithAnIntercept()
    {
        // The solver keeps zero as the origin here, because one value is more than twice the others. The mean of the
        // predictor makes its term 11 times as long as the fitted values, but those are measured from a mean too.
        double[] noise = [.. Enumerable.Range(0, 300).Select(i => s_noise[i % s_noise.Length])];
        double[] first = [.. noise.Select((_, i) => i == 0 ? 250.0 : 100)];
        double[] second = [.. noise.Select((_, i) => (double)(i % 7))];
        double[] response = [.. noise.Select((value, i) => 1e12 * first[i] + value)];
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("first", first)
            .Continuous<double>("second", second).Build();
        Assert.True(double.IsFinite(Fit(design, response).GetCoefficientTest(2).Statistic));
    }

    [Fact]
    public void AComparisonIsRefusedIfOnlyTheReducedFitLosesDigits()
    {
        // The extra predictor has nothing to do with the response. It uses a degree of freedom, so the larger fit has a
        // larger residual standard deviation. This slope puts only the reduced fit above the limit.
        int[] group = [0, 0, 0, 0, 1, 1, 1, 1];
        double[] noise = [1, -1, -1, 1, 1, -1, -1, 1];
        double[] response = [.. noise.Select((value, i) => 1e4 * (i % 4) + value)];
        double[] extra = [1, 1, 1, 1, -1, -1, -1, -1];
        double[] unrelated = [.. extra.Select((sign, i) => sign * noise[i])];
        var spec = new RegressionSpec(new DesignMatrixBuilder()
            .Categorical<int>("group", group, [0, 1], Coding.Indicators())
            .Continuous<double>("time", [.. group.Select((_, i) => Unix + i % 4)])
            .Continuous<double>("unrelated", unrelated).Build(), Response.Gaussian(response), Link.Identity);
        var full = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(full.Schema.Term("unrelated"))).GetFitOrThrow();
        Assert.True(double.IsFinite(full.GetCoefficientTest(0).Statistic));
        Refuses(() => reduced.GetCoefficientTest(0));
        Refuses(() => full.CompareNested(reduced));
    }

    [Fact]
    public void APermutationTestOfAPerfectFitStaysInfinite()
    {
        // Only rounding is left in the residuals, and the terms cancel. The permutation test counts such a fit as perfect.
        int[] group = [.. s_noise.Select((_, i) => i / Times)];
        double[] age = [.. s_noise.Select((_, i) => 40.0 + i % Times)];
        var spec = new RegressionSpec(new DesignMatrixBuilder()
            .Categorical<int>("group", group, [0, 1, 2], Coding.Indicators()).Continuous<double>("age", age).Build(),
            Response.Gaussian([.. age.Select((x, i) => 0.1 * (x - 40) + 0.3 * group[i])]), Link.Identity);
        var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(fit.Schema.Term("age"))).GetFitOrThrow();
        Refuses(() => fit.GetCoefficientTest(3));
        var test = RegressionPermutationTest.Compare(reduced, spec, 9, seed: 1, scheme: PermutationScheme.FreedmanLane,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(double.PositiveInfinity, test.Statistic);
    }

    [Fact]
    public void PredictorsThatNearlyRepeatEachOtherAreRefused()
    {
        // The two terms are about 1e15 times the noise, and their sum is about as large as the noise.
        double[] first = [.. Enumerable.Range(0, Groups * Times).Select(i => (double)i)];
        double[] second = [.. first.Select((x, i) => x + 1e-10 * s_noise[^(i + 1)])];
        double[] response = [.. first.Select((x, i) => 1e14 * (second[i] - x) + s_noise[i])];
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("first", first)
            .Continuous<double>("second", second).Build();
        var fit = Fit(design, response);
        var exception = Refuses(() => fit.GetCoefficientTest(1));
        Assert.Contains("keep only one", exception.Message, StringComparison.Ordinal);
    }

    private static InvalidOperationException Refuses(Func<object?> test)
    {
        var exception = Assert.Throws<InvalidOperationException>(test);
        Assert.Contains("Subtract an origin", exception.Message, StringComparison.Ordinal);
        return exception;
    }

    private static GaussianFit Reload(GaussianFit fit)
    {
        using var stream = new MemoryStream();
        fit.Save(stream);
        stream.Position = 0;
        return GeneralizedLinearModel.Load<GaussianFit>(stream);
    }

    private static Contrast Difference(DesignSchema schema) =>
        Contrast.Linear(schema, [-1, 1, .. new double[schema.Columns.Count - 2]]);

    private static GaussianFit Fit(double origin, double step, double slope, bool intercept = false)
    {
        int[] group = [.. Enumerable.Range(0, Groups * Times).Select(i => i / Times)];
        double[] time = [.. group.Select((_, i) => origin + step * (i % Times))];
        double[] response = [.. group.Select((level, i) => level + slope * (i % Times) + s_noise[i])];
        int[] levels = [.. Enumerable.Range(0, Groups)];
        var builder = new DesignMatrixBuilder();
        builder = intercept ? builder.Intercept().Categorical<int>("group", group, levels)
            : builder.Categorical<int>("group", group, levels, Coding.Indicators());
        return Fit(builder.Continuous<double>("time", time).Build(), response);
    }

    private static GaussianFit Fit(DesignMatrix design, double[] response) =>
        GeneralizedLinearModel.FitGaussian(new RegressionSpec(design, Response.Gaussian(response), Link.Identity))
            .GetFitOrThrow();
}
