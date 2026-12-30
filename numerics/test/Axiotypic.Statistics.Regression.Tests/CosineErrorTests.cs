// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class CosineErrorTests
{
    // The script solves the normal equations with condition numbers below 100, so it keeps about 13 digits.
    private const double Tolerance = 1e-11;

    private static readonly string[] s_cases = ["gaussian", "gaussianNoInterceptOffset", "short", "binomial", "poisson"];

    public static TheoryData<string> Cases() => new(s_cases);

    [Fact]
    public void TheReferenceFileHasExactlyTheCasesThatTheTestsRead() =>
        Assert.Equal(s_cases, ModelReference.CosineNames());

    [Theory]
    [MemberData(nameof(Cases))]
    public void ErrorsTestsAndIntervalsAgreeWithTheSeparateScript(string name)
    {
        var reference = ModelReference.Cosine(name);
        var fit = RobustErrorTests.FitCase(name, reference);
        var errors = fit.WithErrors(ErrorMethod.NearbyPeriods(Months(fit.ObservationCount)));
        var terms = (int)reference.Number("terms");
        Assert.Equal(terms, errors.DegreesOfFreedom);
        reference.CheckVector("coefficients", fit.Coefficients.AsReadOnlySpan(), Tolerance);
        reference.CheckMatrix("covariance", errors.Covariance, Tolerance);
        var standardErrors = reference.Vector("standardErrors");
        var pValues = reference.Vector("pValues");
        for (var i = 0; i < fit.Rank; i++)
        {
            var test = errors.GetCoefficientTest(i);
            RobustErrorTests.CheckRelative(standardErrors[i], test.StandardError);
            RobustErrorTests.CheckRelative(pValues[i], test.PValue);
            var (lower, upper) = test.GetConfidenceInterval();
            RobustErrorTests.CheckRelative(2 * reference.Number("quantile") * standardErrors[i], upper - lower);
            Assert.Equal("Equal-weighted cosine", test.Method);
        }

        var both = Contrast.Stack(Contrast.ForTerm(fit.Schema.Term("x")), Contrast.ForTerm(fit.Schema.Term("z")));
        var joint = errors.WaldTest(both.EqualTo());
        RobustErrorTests.CheckRelative(reference.Number("joint.statistic"), joint.Statistic);
        RobustErrorTests.CheckRelative(reference.Number("joint.pValue"), joint.PValue);
        Assert.Equal((2, (int?)reference.Number("joint.denominator"), (terms - 1.0) / terms, "Equal-weighted cosine"),
            (joint.NumeratorDegreesOfFreedom, joint.DenominatorDegreesOfFreedom, joint.Scaling, joint.Method));
    }

    [Fact]
    public void TheNumberOfTermsIsRoundedDownFromTheExactPower()
    {
        // The file has 0.4 n^(2/3) to 50 digits. For 125 rows it is exactly 10, and in double precision it is below 10.
        var terms = ReferenceFile.Load("cosine_errors.json").GetProperty("terms");
        Assert.Equal(1331, terms.GetArrayLength());
        Assert.Equal(10, terms[124].GetInt32());
        for (var rows = 4; rows <= terms.GetArrayLength(); rows++)
        {
            var values = new double[rows];
            values[0] = 1;
            var errors = FitMean(values).WithErrors(ErrorMethod.NearbyPeriods(Months(rows)));
            Assert.Equal(terms[rows - 1].GetInt32(), errors.DegreesOfFreedom);
        }
    }

    [Fact]
    public void AMeanOfFourMonthsHasOneTerm()
    {
        // The residuals are -3, 1, -1 and 3. The single term adds them with the weights cos(pi/8), cos(3 pi/8) and
        // their negatives, and the variance of the mean is 2 / 4² times its square.
        var errors = FitMean([1, 5, 3, 7]).WithErrors(ErrorMethod.NearbyPeriods(Months(4)));
        var sum = 6 * Math.Cos(Math.PI / 8) - 2 * Math.Cos(3 * Math.PI / 8);
        Assert.Equal(sum * sum / 8, errors.Covariance[0, 0], 13);
        Assert.Equal(1, errors.DegreesOfFreedom);
    }

    [Fact]
    public void ThreeRowsAreTooFew()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => FitMean([1, 5, 3]).WithErrors(ErrorMethod.NearbyPeriods(Months(3))));
        Assert.Contains("at least 4 rows", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFitNeedsAsManyResidualDegreesOfFreedomAsTerms()
    {
        // Twelve rows give two terms, and eleven coefficients leave one residual degree of freedom.
        double[] y = [1, 4, 2, 8, 5, 7, 1, 3, 9, 2, 6, 4];
        var builder = new DesignMatrixBuilder().Intercept();
        for (var j = 0; j < 10; j++)
        {
            builder = builder.Continuous($"x{j}", [.. Enumerable.Range(0, 12).Select(i => i == j ? 1d : 0)]);
        }

        var fit = GeneralizedLinearModel.FitGaussian(
            new RegressionSpec(builder.Build(), Response.Gaussian(y), Link.Identity)).GetFitOrThrow();
        var error = Assert.Throws<InvalidOperationException>(
            () => fit.WithErrors(ErrorMethod.NearbyPeriods(Months(12))));
        Assert.Contains("only 1 residual degrees of freedom", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AJointTestNeedsAsManyTermsAsRestrictions()
    {
        var reference = ModelReference.Cosine("short");
        var fit = RobustErrorTests.FitCase("short", reference);
        var errors = fit.WithErrors(ErrorMethod.NearbyPeriods(Months(14)));
        var all = Contrast.Stack([.. fit.Schema.Columns.Select(Contrast.ForColumn)]);
        Assert.Throws<ArgumentException>("hypothesis", () => errors.WaldTest(all.EqualTo()));
    }

    [Fact]
    public void ThePeriodsMustCoverEveryRow() => Assert.Throws<ArgumentException>("method",
        () => FitMean([1, 5, 3, 7]).WithErrors(ErrorMethod.NearbyPeriods(Months(5))));

    [Fact]
    public void MonthsWithAMuchLargerVarianceDoNotChangeTheErrorOfAnotherCoefficient()
    {
        // Each coefficient is the mean of six months of its own.
        var alone = First(1);
        Assert.True(alone > 0.1);
        Assert.Equal(alone, First(1e11), 1e-3 * alone);

        static double First(double scale)
        {
            double[] y = [1, 4, 2, 8, 5, 7, scale, 3 * scale, 9 * scale, 2 * scale, 6 * scale, 4 * scale];
            var design = new DesignMatrixBuilder()
                .Continuous("early", [1d, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0])
                .Continuous("late", [0d, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1]).Build();
            var fit = GeneralizedLinearModel.FitGaussian(
                new RegressionSpec(design, Response.Gaussian(y), Link.Identity)).GetFitOrThrow();
            return fit.WithErrors(ErrorMethod.NearbyPeriods(Months(12))).GetCoefficientTest(0).StandardError;
        }
    }

    [Fact]
    public void ACountWithAVanishingWeightKeepsItsScore()
    {
        // The scores are 2, -1, 0 and -1, and the information is 5. A mean of e to the power -1000 rounds to zero.
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var fit = GeneralizedLinearModel.FitPoisson(new RegressionSpec(design, Response.Poisson([2, 0, 1, 2]), Link.Log,
            Offset.Fixed([-1000d, 0, 0, Math.Log(3)]))).GetFitOrThrow();
        var errors = fit.WithErrors(ErrorMethod.NearbyPeriods(Months(4)));
        var term = 2 * Math.Cos(Math.PI / 8) - Math.Cos(3 * Math.PI / 8) + Math.Cos(Math.PI / 8);
        Assert.Equal(2 * term * term / 25, errors.Covariance[0, 0], 9);
    }

    [Fact]
    public void AMonthDroppedForAMissingValueIsNamed()
    {
        // The library never drops a row. A missing value gives no fit, so the caller has to drop March.
        var token = TestContext.Current.CancellationToken;
        double[] y = [1, 5, double.NaN, 3, 7, 4, 6, 2];
        DateTime[] dates = [.. Enumerable.Range(1, 8).Select(month => new DateTime(2024, month, 1))];
        var full = new RegressionSpec(new DesignMatrixBuilder(8).Intercept().Build(), Response.Gaussian(y), Link.Identity);
        var missing = Assert.IsType<MissingData>(GeneralizedLinearModel.Fit(full, token).Value);
        Assert.Equal(2, Assert.Single(missing.Observations).Row);

        int[] kept = [0, 1, 3, 4, 5, 6, 7];
        var fit = FitMean([.. kept.Select(row => y[row])]);
        var error = Assert.Throws<ArgumentException>("dates", () => PeriodSequence.Create(
            [.. kept.Select(row => dates[row])], ResamplingFrequency.Monthly));
        Assert.StartsWith("Row 2 skips a period. Its period starts on 2024-04-01,", error.Message, StringComparison.Ordinal);

        // Periods or groups that still have March do not line up with the rows of the fit.
        var all = PeriodSequence.Create(dates, ResamplingFrequency.Monthly);
        Assert.Throws<ArgumentException>("method", () => fit.WithErrors(ErrorMethod.NearbyPeriods(all)));
        Assert.Throws<ArgumentException>("method",
            () => fit.WithErrors(ErrorMethod.Groups(Series.Create([1, 1, 1, 1, 2, 2, 2, 2]))));
        Assert.Throws<ArgumentException>("periods",
            () => BlockBootstrap.ConfidenceIntervals(fit, all, 2, 9, 1, cancellationToken: token));
    }

    [Fact]
    public void ALoadedFitSaysThatItNeedsItsRows()
    {
        using var stream = new MemoryStream();
        FitMean([1, 5, 3, 7]).Save(stream);
        stream.Position = 0;
        var loaded = GeneralizedLinearModel.Load<GaussianFit>(stream);
        var error = Assert.Throws<InvalidOperationException>(
            () => loaded.WithErrors(ErrorMethod.NearbyPeriods(Months(4))));
        Assert.StartsWith("TrainingDataRequired.", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(1e4)]
    [InlineData(1e6)]
    [InlineData(1e9)]
    public void ASteepSlopeOverUnixTimeKeepsItsTests(double slope)
    {
        // Two kinds of month share a slope. With a time in Unix seconds and no intercept, the terms are up to 1e18 times the
        // residuals. The same rows with a time that starts at zero need no correction.
        var periods = ErrorMethod.NearbyPeriods(Months(60));
        var far = FitKinds(Unix, slope, last: 0);
        var near = FitKinds(0, slope, last: 0);
        var expected = near.WithErrors(periods);
        var actual = far.WithErrors(periods);
        double[] kinds = [-1, 1, 0];
        var difference = expected.Estimate(Contrast.Linear(near.Schema, kinds))[0];
        var test = actual.Estimate(Contrast.Linear(far.Schema, kinds))[0];
        Assert.Equal(difference.Statistic, test.Statistic, 0.01);
        Assert.Equal(1, test.StandardError / difference.StandardError, 0.01);

        // The mean in one month uses the large terms, and so does a joint test with the difference.
        Assert.Equal(1, Joint(actual, far.Schema, Unix) / Joint(expected, near.Schema, 0), 0.01);

        double Joint(RobustInference errors, DesignSchema schema, double origin) => errors.WaldTest(Contrast.Stack(
            Contrast.Linear(schema, kinds), Contrast.Linear(schema, [1, 0, origin + 5])).EqualTo([0, 5 * slope])).Statistic;
    }

    [Fact]
    public void AnErrorBelowTheRoundingOfTheFitIsRefused()
    {
        // The last month is so far from the others that the fit almost passes through it. Its mean then has an error far
        // below the usual one, and rounding of the large terms matters.
        const double Last = 1e5;
        const double Time = 59 + Last;
        var periods = ErrorMethod.NearbyPeriods(Months(60));
        var far = FitKinds(Unix, 300, Last);
        var near = FitKinds(0, 300, Last);
        var error = Assert.Throws<InvalidOperationException>(
            () => far.WithErrors(periods).Estimate(Contrast.Linear(far.Schema, [0, 1, Unix + Time])));
        Assert.StartsWith("Rounding could change the test of", error.Message, StringComparison.Ordinal);
        Assert.True(near.WithErrors(periods).Estimate(Contrast.Linear(near.Schema, [0, 1, Time]))[0].StandardError > 0);

        // The other coefficients hardly use that month.
        Assert.Equal(
            near.WithErrors(periods).Estimate(Contrast.Linear(near.Schema, [-1, 1, 0]))[0].StandardError,
            far.WithErrors(periods).Estimate(Contrast.Linear(far.Schema, [-1, 1, 0]))[0].StandardError, 1e-4);
    }

    private const double Unix = 1_750_000_000;

    private static GaussianFit FitKinds(double origin, double slope, double last)
    {
        var time = Enumerable.Range(0, 60).Select(i => i == 59 ? i + last : i).ToArray();
        var y = time.Select((t, i) => slope * t + i * 0.7548776662466927 % 1).ToArray();
        var design = new DesignMatrixBuilder()
            .Continuous("even", time.Select((_, i) => i % 2 == 0 ? 1d : 0).ToArray())
            .Continuous("odd", time.Select((_, i) => i % 2 == 1 ? 1d : 0).ToArray())
            .Continuous("time", time.Select(t => origin + t).ToArray()).Build();
        return GeneralizedLinearModel.FitGaussian(
            new RegressionSpec(design, Response.Gaussian(y), Link.Identity)).GetFitOrThrow();
    }

    internal static PeriodSequence Months(int count)
    {
        DateTime[] dates = [.. Enumerable.Range(0, count).Select(i => new DateTime(1900, 1, 1).AddMonths(i))];
        return PeriodSequence.Create(dates, ResamplingFrequency.Monthly);
    }

    private static GaussianFit FitMean(double[] y)
    {
        var design = new DesignMatrixBuilder(y.Length).Intercept().Build();
        return GeneralizedLinearModel.FitGaussian(
            new RegressionSpec(design, Response.Gaussian(y), Link.Identity)).GetFitOrThrow();
    }
}
