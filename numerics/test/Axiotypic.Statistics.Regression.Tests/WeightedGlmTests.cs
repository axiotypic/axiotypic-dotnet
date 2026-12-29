// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

/// <summary>Checks what frequencies and precisions mean, by fits that do not use them.</summary>
public sealed class WeightedGlmTests
{
    private const int RowCount = 40;

    private static readonly int[] s_frequencies = [.. Enumerable.Range(0, RowCount).Select(i => i * i % 5)];
    private static readonly double[] s_precisions = [.. Enumerable.Range(0, RowCount).Select(i => 0.2 + i * 7 % 11)];

    public static TheoryData<Family> Families => [Family.Gaussian, Family.Binomial, Family.Poisson];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The data have no random numbers. The two waves are not proportional, so every coefficient is estimable.
    private static RegressionSpec Example(Family family)
    {
        var rows = Enumerable.Range(0, RowCount).ToArray();
        double[] x = [.. rows.Select(i => 1.5 * Math.Sin(i))];
        double[] z = [.. rows.Select(i => 20 + i * 3 % 13)];
        string[] group = [.. rows.Select(i => "abc"[i % 3].ToString())];
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x)
            .Continuous("z", z, Center.Mean, Scale.SampleStandardDeviation).Categorical("g", group, ["a", "b", "c"]).Build();
        double[] shifts = [.. rows.Select(i => 0.1 * (i % 4))];
        return family switch
        {
            Family.Gaussian => new(design, Response.Gaussian([.. rows.Select(i => x[i] + z[i] + Math.Cos(5 * i))]),
                Link.Identity, Offset.Fixed(shifts)),
            Family.Binomial => new(design, Response.Binomial([.. rows.Select(i => i * 5 % 7)], [.. rows.Select(i => 7 + i % 3)]),
                Link.Logit, Offset.Fixed(shifts)),
            _ => new(design, Response.Poisson([.. rows.Select(i => i * 5 % 9)]), Link.Log,
                Offset.LogExposure([.. rows.Select(i => 1 + 0.5 * (i % 4))])),
        };
    }

    private static double[] Roots(ReadOnlySpan<double> weights) => Array.ConvertAll(weights.ToArray(), Math.Sqrt);

    // Multiplies each row of a design and its response by a root weight, and fits the result without weights.
    private static GaussianFit FitWhitened(DesignMatrix design, ReadOnlySpan<double> response, double[] roots)
    {
        var builder = new DesignMatrixBuilder();
        for (var j = 0; j < design.ColumnCount; j++)
        {
            builder = builder.Continuous($"c{j}", [.. roots.Select((root, i) => root * design[i, j])]);
        }

        var scaled = new double[roots.Length];
        for (var i = 0; i < roots.Length; i++)
        {
            scaled[i] = roots[i] * response[i];
        }

        var spec = new RegressionSpec(builder.Build(), Response.Gaussian(scaled), Link.Identity);
        return GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
    }

    [Theory]
    [MemberData(nameof(Families))]
    public void AFrequencyRepeatsItsRow(Family family)
    {
        var spec = Example(family);
        int[] copies = [.. Enumerable.Range(0, RowCount).SelectMany(i => Enumerable.Repeat(i, s_frequencies[i]))];
        var expected = GeneralizedLinearModel.Fit(spec.SelectRows(copies), Token).GetFitOrThrow();
        var fit = Glm.Fit(GlmSpec.From(spec, ObservationWeights.Frequency(s_frequencies))).GetFitOrThrow();
        NearSummary(expected, fit);
        Assert.Contains(0, s_frequencies);
        Assert.Equal(RowCount, fit.FittedValues.Length);
        for (var k = 0; k < copies.Length; k++)
        {
            Near(expected.FittedValues[k], fit.FittedValues[copies[k]]);
            Near(expected.Residuals[k], fit.Residuals[copies[k]]);
        }

        // The rows without an observation have a mean too.
        Near(expected.PredictMean(spec.Design, spec.Offset), fit.FittedValues);
        Near(expected.PredictMean(spec.Design, spec.Offset), fit.PredictMean(spec.Design, spec.Offset));
    }

    [Theory]
    [MemberData(nameof(Families))]
    public void AFrequencyRepeatsARowWithItsPrecision(Family family)
    {
        var spec = Example(family);
        int[] copies = [.. Enumerable.Range(0, RowCount).SelectMany(i => Enumerable.Repeat(i, s_frequencies[i]))];
        var precision = ObservationWeights.Precision(s_precisions);
        var repeated = ObservationWeights.Precision([.. copies.Select(i => s_precisions[i])]);
        var expected = Glm.Fit(GlmSpec.From(spec.SelectRows(copies), repeated)).GetFitOrThrow();
        var fit = Glm.Fit(GlmSpec.From(spec,
            ObservationWeights.Combine(ObservationWeights.Frequency(s_frequencies), precision))).GetFitOrThrow();
        Near(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Near(expected.Covariance, fit.Covariance);
        Near(expected.Deviance, fit.Deviance);
        Near(expected.Dispersion!.Value, fit.Dispersion!.Value);
        Assert.Equal(expected.ObservationCount, fit.ObservationCount);
        Assert.Equal(family == Family.Gaussian, fit.LogLikelihood is not null);
        Assert.Equal(expected.LogLikelihood is null, fit.LogLikelihood is null);
        Near(expected.LogLikelihood ?? 0, fit.LogLikelihood ?? 0);
    }

    [Fact]
    public void APrecisionIsTheSquareOfARowScale()
    {
        var spec = Example(Family.Gaussian);
        var observations = ((GaussianResponse)spec.Response).Values;
        var adjusted = new double[RowCount];
        for (var i = 0; i < RowCount; i++)
        {
            adjusted[i] = observations[i] - spec.Offset!.Values[i];
        }

        var roots = Roots(s_precisions);
        var expected = FitWhitened(spec.Design, adjusted, roots);
        var fit = Glm.Fit(GlmSpec.From(spec, ObservationWeights.Precision(s_precisions))).GetFitOrThrow();
        Near(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Near(expected.Covariance, fit.Covariance);
        Near(expected.Deviance, fit.Deviance);
        Near(expected.ResidualVariance, fit.Dispersion!.Value);

        // Scaling an observation by r multiplies its density by 1/r.
        Near(expected.LogLikelihood + roots.Sum(Math.Log), fit.LogLikelihood!.Value);
        Assert.Equal(expected.DegreesOfFreedom, fit.DegreesOfFreedom);
        for (var i = 0; i < RowCount; i++)
        {
            Near(expected.Residuals[i], roots[i] * fit.Residuals[i]);
        }
    }

    [Theory]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void ACountFitSolvesItsOwnWhitenedStep(Family family)
    {
        // At the maximum, one more step from the fitted means must return the same coefficients. Build that step here.
        var spec = Example(family);
        var fit = Glm.Fit(GlmSpec.From(spec, ObservationWeights.Precision(s_precisions))).GetFitOrThrow();
        var weights = new double[RowCount];
        var working = new double[RowCount];
        for (var i = 0; i < RowCount; i++)
        {
            var mean = fit.FittedValues[i];
            var trials = spec.Response is BinomialResponse binomial ? binomial.Trials[i] : 1;
            var slope = family == Family.Binomial ? mean * (1 - mean) : mean;
            weights[i] = s_precisions[i] * trials * slope;
            var predictor = family == Family.Binomial ? Math.Log(mean / (1 - mean)) : Math.Log(mean);
            working[i] = predictor - spec.Offset!.Values[i] + fit.Residuals[i] / slope;
        }

        var step = FitWhitened(spec.Design, working, Roots(weights));
        Near(step.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Near(step.Covariance, fit.Covariance, 1 / step.ResidualVariance);
    }

    [Theory]
    [MemberData(nameof(Families))]
    public void TheUnitOfThePrecisionsDoesNotMatterToTheCoefficients(Family family)
    {
        var spec = Example(family);
        var fit = Glm.Fit(GlmSpec.From(spec, ObservationWeights.Precision(s_precisions))).GetFitOrThrow();
        foreach (var unit in new[] { 0.3, 7, Math.ScaleB(1, 200), Math.ScaleB(1, -200) })
        {
            var scaled = ObservationWeights.Precision([.. s_precisions.Select(value => value * unit)]);
            var other = Glm.Fit(GlmSpec.From(spec, scaled)).GetFitOrThrow();
            Near(fit.Coefficients.AsReadOnlySpan(), other.Coefficients.AsReadOnlySpan());
            if (double.IsPow2(unit))
            {
                Assert.Equal(fit.Coefficients.AsReadOnlySpan(), other.Coefficients.AsReadOnlySpan());
            }

            // Compare ratios, because the values are far from one.
            Near(1, other.Deviance / unit / fit.Deviance);
            Near(1, other.Dispersion!.Value / fit.Dispersion!.Value / (family == Family.Gaussian ? unit : 1));
            for (var i = 0; i < fit.Rank; i++)
            {
                Near(1, other.Covariance[i, i] * (family == Family.Gaussian ? 1 : unit) / fit.Covariance[i, i]);
            }

            if (family == Family.Gaussian)
            {
                Near(fit.LogLikelihood!.Value, other.LogLikelihood!.Value);
            }
        }
    }

    [Fact]
    public void ARowWithoutObservationsCanHoldAnyValue()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, 3, 2.5]).Build();
        var frequency = ObservationWeights.Frequency([2, 1, 3, 1, 0]);
        int[] used = [0, 1, 2, 3];

        var gaussian = new RegressionSpec(design, Response.Gaussian([1d, 4, 4, 8, 1e300]), Link.Identity);
        var fit = Glm.Fit(GlmSpec.From(gaussian, frequency)).GetFitOrThrow();
        var expected = Glm.Fit(GlmSpec.From(gaussian.SelectRows(used), ObservationWeights.Frequency([2, 1, 3, 1]))).GetFitOrThrow();
        Assert.Equal(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Assert.Equal((7, 5), (fit.ObservationCount, fit.DegreesOfFreedom));
        Near(fit.Coefficients[0] + 2.5 * fit.Coefficients[1], fit.FittedValues[4]);
        Assert.Equal(1e300, fit.Residuals[4]);

        // The last row has no trials. That is a mistake only for a row that has an observation.
        var binomial = new RegressionSpec(design, Response.Binomial([1, 2, 2, 4, 0], [5, 5, 5, 5, 0]), Link.Logit);
        var proportions = Glm.Fit(GlmSpec.From(binomial, frequency)).GetFitOrThrow();
        Assert.InRange(proportions.FittedValues[4], proportions.FittedValues[2], proportions.FittedValues[3]);
        Assert.Equal(double.NaN, proportions.Residuals[4]);
        Assert.Throws<ArgumentException>("spec",
            () => Glm.Fit(GlmSpec.From(binomial, ObservationWeights.Frequency([1, 1, 1, 1, 1]))));
        Assert.Throws<ArgumentException>("spec", () => Glm.Fit(GlmSpec.From(binomial)));
    }

    [Fact]
    public void ColumnsMustBeIndependentOnTheRowsThatWereObserved()
    {
        // Only the last row separates the two columns.
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 2, 3, 4]).Continuous("z", [2d, 4, 6, 9]).Build();
        var gaussian = new RegressionSpec(design, Response.Gaussian([1d, 2, 4, 4]), Link.Identity);
        var poisson = new RegressionSpec(design, Response.Poisson([1, 2, 4, 4]), Link.Log);
        var without = ObservationWeights.Frequency([1, 2, 3, 0]);
        var failure = Assert.IsType<ExtendedGlmResult.Failure>(Glm.Fit(GlmSpec.From(gaussian, without)));
        Assert.Equal(ExtendedGlmError.RankDeficient, failure.Error);
        Assert.Equal("z", failure.AliasedColumn!.DisplayName);
        failure = Assert.IsType<ExtendedGlmResult.Failure>(Glm.Fit(GlmSpec.From(poisson, without)));
        Assert.Equal(ExtendedGlmError.RankDeficient, failure.Error);
        foreach (var spec in new[] { gaussian, poisson })
        {
            Assert.IsType<ExtendedGlmResult.Fitted>(Glm.Fit(GlmSpec.From(spec, ObservationWeights.Frequency([1, 2, 3, 1]))));
        }

        // Two observed rows are too few for three columns, although there are four observations.
        failure = Assert.IsType<ExtendedGlmResult.Failure>(
            Glm.Fit(GlmSpec.From(gaussian, ObservationWeights.Frequency([2, 0, 0, 2]))));
        Assert.Equal((ExtendedGlmError.RankDeficient, null), (failure.Error, failure.AliasedColumn));
    }

    [Fact]
    public void TheDispersionNeedsMoreObservationsThanCoefficients()
    {
        // Two rows determine a line. Repeated observations leave degrees of freedom, a precision does not.
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 3]), Link.Identity);
        var precise = Glm.Fit(GlmSpec.From(spec, ObservationWeights.Precision([5d, 3]))).GetFitOrThrow();
        Near([1, 2], precise.Coefficients.AsReadOnlySpan());
        Assert.Equal(0, precise.DegreesOfFreedom);
        Assert.Null(precise.Dispersion);
        Assert.Throws<InvalidOperationException>(() => precise.Covariance.Rank);

        var repeated = Glm.Fit(GlmSpec.From(spec, ObservationWeights.Frequency([5, 3]))).GetFitOrThrow();
        Assert.Equal(6, repeated.DegreesOfFreedom);
        Near(0, repeated.Dispersion!.Value);
        Near(0, repeated.Covariance[0, 0]);

        // A count model fixes its dispersion, so its covariance needs no degrees of freedom.
        var counts = new RegressionSpec(design, Response.Poisson([4, 9]), Link.Log);
        var saturated = Glm.Fit(GlmSpec.From(counts, ObservationWeights.Precision([2d, 3]))).GetFitOrThrow();
        Assert.Equal((0, 1), (saturated.DegreesOfFreedom, saturated.Dispersion));
        Near(1 / (2d * 4), saturated.Covariance[0, 0]);
        Near(1 / (2d * 4) + 1 / (3d * 9), saturated.Covariance[1, 1]);
    }

    [Fact]
    public void TheNumberOfObservationsCanExceedAnInt32()
    {
        // 2 × 10⁹ observations of each count have a third of 6 × 10⁹ as the sum of their means.
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        const int Copies = 2_000_000_000;
        var weights = ObservationWeights.Frequency([Copies, Copies, Copies]);
        var fit = Glm.Fit(GlmSpec.From(new RegressionSpec(design, Response.Poisson([1, 2, 6]), Link.Log), weights)).GetFitOrThrow();
        Assert.Equal((6_000_000_000, 5_999_999_999), (fit.ObservationCount, fit.DegreesOfFreedom));
        Near(Math.Log(3), fit.Coefficients[0]);
        Near(1, fit.Covariance[0, 0] * 18e9);

        // The solver starts from the weighted mean count, which is the solution here. So the first step is the last.
        Assert.Equal(1, fit.Iterations);
    }

    [Theory]
    [InlineData(1e150)]
    [InlineData(1e-140)]
    public void TheUnitOfAGaussianResponseScalesTheFit(double unit)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, 3]).Build();
        var weights = ObservationWeights.Precision([1d, 3, 0.1, 2]);
        ExtendedGlmFit Fit(double scale) => Glm.Fit(GlmSpec.Create(design,
            Response.Gaussian([scale, 4 * scale, 4 * scale, 8 * scale]), MeanLink.Identity, VarianceLaw.Constant,
            weights: weights)).GetFitOrThrow();
        var (expected, fit) = (Fit(1), Fit(unit));
        for (var j = 0; j < 2; j++)
        {
            Near(expected.Coefficients[j], fit.Coefficients[j] / unit);
            Near(1, fit.Covariance[j, j] / unit / unit / expected.Covariance[j, j]);
        }

        Near(1, fit.Deviance / unit / unit / expected.Deviance);
        Near(expected.LogLikelihood!.Value - 4 * Math.Log(unit), fit.LogLikelihood!.Value);
    }

    [Fact]
    public void ALargeMeanDoesNotHideSmallDifferences()
    {
        // The differences are multiples of 1/1024, so adding 2³⁰ is exact. Subtracting an offset such as 0.0003 is not. A fit
        // that keeps only the rounded difference has errors near 1e-7.
        double[] small = [1 / 1024d, 3 / 1024d, 2 / 1024d, 5 / 1024d, 4 / 1024d];
        var offset = Offset.Fixed([0.0003, 0.0001, 0.0007, 0.0002, 0.0005]);
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, 3, 4]).Build();
        var weights = ObservationWeights.Precision([1d, 3, 0.1, 2, 0.7]);
        ExtendedGlmFit Fit(double mean) => Glm.Fit(GlmSpec.Create(design, Response.Gaussian([.. small.Select(y => mean + y)]),
            MeanLink.Identity, VarianceLaw.Constant, offset, weights)).GetFitOrThrow();
        var (expected, fit) = (Fit(0), Fit(1 << 30));
        Near(1, fit.Coefficients[1] / expected.Coefficients[1]);
        Near(1, fit.Dispersion!.Value / expected.Dispersion!.Value);
        Near(1, fit.Covariance[1, 1] / expected.Covariance[1, 1]);
        for (var i = 0; i < small.Length; i++)
        {
            Near(1, fit.Residuals[i] / expected.Residuals[i]);
        }
    }

    [Fact]
    public void AnImpreciseOutlierLeavesTheOtherRowsAsTheyAre()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, 3, 4]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 3, 1e12, 4]), Link.Identity);
        var fit = Glm.Fit(GlmSpec.From(spec, ObservationWeights.Precision([1, 1, 1, 1e-40, 1]))).GetFitOrThrow();

        // The other four rows have the means 1.75 and 2.5, and the sums of products 8.75 and 6.5.
        Near([1.2, 6.5 / 8.75], fit.Coefficients.AsReadOnlySpan());
        Near(1.2 + 3 * 6.5 / 8.75, fit.FittedValues[3]);
        Near(1e12, fit.Residuals[3]);
        Near(4 - 1.2 - 4 * 6.5 / 8.75, fit.Residuals[4]);
    }

    [Fact]
    public void ACoefficientThatRoundingHidesIsNotReported()
    {
        // The last two rows alone determine the second mean.
        var design = new DesignMatrixBuilder().Continuous("a", [1d, 1, 0, 0]).Continuous("b", [0d, 0, 1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 3, 10, 16]), Link.Identity);
        var fit = Glm.Fit(GlmSpec.From(spec, ObservationWeights.Precision([1, 1, 1e-20, 1e-20]))).GetFitOrThrow();
        Near([2, 13], fit.Coefficients.AsReadOnlySpan());
        Near(1, fit.Dispersion!.Value);
        Near(1, fit.Covariance[1, 1] / 0.5e20);
        var failure = Assert.IsType<ExtendedGlmResult.Failure>(
            Glm.Fit(GlmSpec.From(spec, ObservationWeights.Precision([1, 1, 1e-40, 1e-40]))));
        Assert.Equal((ExtendedGlmError.NotConverged, 1), (failure.Error, failure.Iterations));
    }

    [Fact]
    public void AnOverflowNamesItsRow()
    {
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1, 2, 1e308]), Link.Identity, Offset.Fixed([0, 0, -1e308]));
        var error = Assert.Throws<OverflowException>(
            () => Glm.Fit(GlmSpec.From(spec, ObservationWeights.Frequency([0, 1, 1]))));
        Assert.Contains("row 2", error.Message, StringComparison.Ordinal);
        Assert.IsType<ExtendedGlmResult.Fitted>(Glm.Fit(GlmSpec.From(spec, ObservationWeights.Frequency([1, 1, 0]))));
    }

    [Fact]
    public void ArgumentsAreCheckedBeforeTheFit()
    {
        var gaussian = GlmSpec.From(Example(Family.Gaussian), ObservationWeights.Precision(s_precisions));
        var poisson = GlmSpec.From(Example(Family.Poisson), ObservationWeights.Precision(s_precisions));
        Assert.Throws<ArgumentNullException>("spec", () => Glm.Fit(null!));
        Assert.Throws<ArgumentNullException>("spec", () => Glm.Fit(null!, new(), Token));
        Assert.Throws<ArgumentNullException>("options", () => Glm.Fit(poisson, null!, Token));
        Assert.Throws<ArgumentException>("spec", () => Glm.Fit(gaussian, new(), Token));
        Assert.Throws<ArgumentOutOfRangeException>("MaxIterations", () => Glm.Fit(poisson, new() { MaxIterations = 0 }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("Tolerance", () => Glm.Fit(poisson, new() { Tolerance = 1 }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("RankTolerance", () => Glm.Fit(poisson, new() { RankTolerance = 0 }, Token));
        var schema = Example(Family.Poisson).Design;
        var fit = Glm.Fit(poisson).GetFitOrThrow();
        Assert.Throws<ArgumentException>("rows", () => fit.PredictMean(schema, poisson.Offset));
        Assert.Throws<ArgumentException>("offset", () => fit.PredictMean(poisson.Design));
    }

    [Fact]
    public void ACallerCanCancelAFit()
    {
        var spec = Example(Family.Poisson);
        var weights = ObservationWeights.Precision(s_precisions);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        foreach (var glm in new[] { GlmSpec.From(spec), GlmSpec.From(spec, weights) })
        {
            Assert.Throws<OperationCanceledException>(() => Glm.Fit(glm, new(), canceled.Token));
        }

        foreach (var family in new[] { Family.Gaussian, Family.Poisson })
        {
            // Cancel when the solver tries its first step.
            using var source = new CancellationTokenSource();
            var glm = GlmSpec.From(Example(family), weights);
            var trials = 0;
            Assert.Throws<OperationCanceledException>(() => WeightedGlm.Fit(glm, weights, new(), new(source.Token, _ =>
            {
                trials++;
                source.Cancel();
            })));
            Assert.Equal(1, trials);
        }
    }
}
