// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

/// <summary>Models with another link or variance law than those of <see cref="GeneralizedLinearModel"/>.</summary>
public sealed class ExtendedGlmTests
{
    private static readonly double[] s_x = [-1.5, -1, -0.5, 0, 0.5, 1, 1.5, 2];
    private static readonly double[] s_positive = [0.3, 1.9, 0.8, 1.4, 6.5, 2.75, 1.1, 14];
    private static readonly double[] s_precisions = [1, 0.5, 2, 1, 4, 0.25, 3, 1.5];
    private static readonly int[] s_frequencies = [1, 2, 1, 3, 1, 1, 2, 2];
    private static readonly int[] s_successes = [1, 0, 3, 5, 6, 7, 9, 11];
    private static readonly int[] s_trials = [10, 4, 8, 10, 7, 9, 10, 12];

    // Written as a user would write them, with no attention to rounding.
    private static readonly MeanLink s_identity = MeanLink.Custom("my identity", mean => mean, eta => eta, _ => 1);
    private static readonly MeanLink s_log = MeanLink.Custom("my log", Math.Log, Math.Exp, Math.Exp);
    private static readonly VarianceLaw s_constant = VarianceLaw.Custom("my constant", _ => 1, (y, mean) => (y - mean) * (y - mean));
    private static readonly VarianceLaw s_gamma =
        VarianceLaw.Custom("my gamma", mean => mean * mean, (y, mean) => 2 * (y / mean - 1 - Math.Log(y / mean)), lowestMean: 0);

    private static DesignMatrix Line(params double[] x) => new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();

    private static DesignMatrix Rows(ExtendedGlmFit fit, params double[] x) =>
        fit.Schema.Transform(new DataFrame([Series.Create(x, name: "x")]));

    private static ExtendedGlmFit Fit(GlmSpec spec) => Glm.Fit(spec).GetFitOrThrow();

    private static ExtendedGlmError Fail(GlmSpec spec) => Assert.IsType<ExtendedGlmResult.Failure>(Glm.Fit(spec)).Error;

    private static void SameFit(ExtendedGlmFit expected, ExtendedGlmFit actual)
    {
        Near(expected.Coefficients.AsReadOnlySpan(), actual.Coefficients.AsReadOnlySpan());
        Near(expected.Covariance, actual.Covariance);
        Near(expected.Dispersion!.Value, actual.Dispersion!.Value);
        Assert.Equal(expected.DegreesOfFreedom, actual.DegreesOfFreedom);
        if (expected.Specification.Variance.HasUnitDeviance && actual.Specification.Variance.HasUnitDeviance)
        {
            Near(expected.Deviance, actual.Deviance);
        }

        if (expected.LogLikelihood is { } expectedLikelihood && actual.LogLikelihood is { } actualLikelihood)
        {
            Near(expectedLikelihood, actualLikelihood);
        }
    }

    private static GlmSpec[] Models(DesignMatrix design, Func<double[], double[]> pick, Func<int[], int[]> pickCounts,
        ObservationWeights? weights)
    {
        var positive = Response.Gaussian(pick(s_positive));
        var binomial = Response.Binomial(pickCounts(s_successes), pickCounts(s_trials));
        return
        [
            GlmSpec.Gamma(design, positive, MeanLink.Log, weights: weights),
            GlmSpec.Exponential(design, positive, MeanLink.Log, weights: weights),
            GlmSpec.Create(design, binomial, MeanLink.Probit, VarianceLaw.Binomial, weights: weights),
            GlmSpec.Create(design, binomial, MeanLink.Cloglog, VarianceLaw.Binomial, weights: weights),
            GlmSpec.Quasi(design, positive, MeanLink.Log, VarianceLaw.Poisson, weights: weights),
            GlmSpec.Quasi(design, binomial, MeanLink.Identity, VarianceLaw.Constant, weights: weights),
        ];
    }

    [Fact]
    public void AFrequencyIsTheSameAsRepeatedRows()
    {
        int[] each = [.. Enumerable.Range(0, s_x.Length).SelectMany(i => Enumerable.Repeat(i, s_frequencies[i]))];
        T[] Repeat<T>(T[] values) => [.. each.Select(i => values[i])];
        var weighted = Models(Line(s_x), values => values, values => values,
            ObservationWeights.Combine(ObservationWeights.Frequency(s_frequencies), ObservationWeights.Precision(s_precisions)));
        var repeated = Models(Line(Repeat(s_x)), Repeat, Repeat, ObservationWeights.Precision(Repeat(s_precisions)));
        for (var i = 0; i < weighted.Length; i++)
        {
            SameFit(Fit(repeated[i]), Fit(weighted[i]));
        }
    }

    [Fact]
    public void OnlyAnEstimatedDispersionAbsorbsTheUnitOfThePrecisions()
    {
        const double Unit = 1e40;
        var first = Models(Line(s_x), values => values, values => values, ObservationWeights.Precision(s_precisions));
        var second = Models(Line(s_x), values => values, values => values,
            ObservationWeights.Precision([.. s_precisions.Select(precision => Unit * precision)]));
        for (var i = 0; i < first.Length; i++)
        {
            var (expected, actual) = (Fit(first[i]), Fit(second[i]));
            Near(expected.Coefficients.AsReadOnlySpan(), actual.Coefficients.AsReadOnlySpan());
            var isKnown = expected.Specification.KnownDispersion is not null;
            Near(expected.Dispersion!.Value, actual.Dispersion!.Value / (isKnown ? 1 : Unit));
            Near(expected.Covariance, actual.Covariance, isKnown ? 1 / Unit : 1);
            Near(expected.Deviance, actual.Deviance / Unit);
        }
    }

    [Fact]
    public void AQuasiModelWithOrdinaryPartsHasTheEstimatesOfTheOrdinaryModel()
    {
        var weights = ObservationWeights.Precision(s_precisions);
        var design = Line(s_x);
        var gaussian = Response.Gaussian(s_positive);
        var ordinary = Fit(GlmSpec.Create(design, gaussian, MeanLink.Identity, VarianceLaw.Constant, weights: weights));
        foreach (var link in new[] { MeanLink.Identity, s_identity })
        {
            foreach (var law in new[] { VarianceLaw.Constant, s_constant, VarianceLaw.Custom("no deviance", _ => 1) })
            {
                var quasi = Fit(GlmSpec.Quasi(design, gaussian, link, law, weights: weights));
                SameFit(ordinary, quasi);
                Assert.Null(quasi.LogLikelihood);
            }
        }

        // The dispersion multiplies the covariance and changes nothing else.
        foreach (var (response, link, law) in new[]
        {
            ((Response)Response.Poisson(s_successes), MeanLink.Log, VarianceLaw.Poisson),
            (Response.Binomial(s_successes, s_trials), MeanLink.Logit, VarianceLaw.Binomial),
        })
        {
            var counts = Fit(GlmSpec.Create(design, response, link, law));
            var quasi = Fit(GlmSpec.Quasi(design, response, link, law));
            Near(counts.Coefficients.AsReadOnlySpan(), quasi.Coefficients.AsReadOnlySpan());
            Near(counts.Deviance, quasi.Deviance);
            Near(counts.Covariance, quasi.Covariance, quasi.Dispersion!.Value);
            var pearson = Enumerable.Range(0, s_x.Length).Sum(i => quasi.Residuals[i] * quasi.Residuals[i]
                / law.GetVariance(quasi.FittedValues[i]) * (response is BinomialResponse ? s_trials[i] : 1));
            Near(pearson / 6, quasi.Dispersion.Value);
        }
    }

    [Fact]
    public void CustomFunctionsGiveTheFitOfTheSameBuiltInOnes()
    {
        var response = Response.Gaussian(s_positive);
        var design = Line(s_x);
        var expected = Fit(GlmSpec.Gamma(design, response, MeanLink.Log));
        SameFit(expected, Fit(GlmSpec.Gamma(design, response, s_log)));
        SameFit(expected, Fit(GlmSpec.Quasi(design, response, s_log, s_gamma)));
        SameFit(expected, Fit(GlmSpec.Quasi(design, response, s_log, VarianceLaw.Custom("no deviance", mean => mean * mean, lowestMean: 0))));

        // A decreasing link only changes the signs.
        var reciprocal = MeanLink.Custom("reciprocal", mean => 1 / mean, eta => 1 / eta, eta => -1 / (eta * eta));
        double[] x = [1, 2, 3, 4, 5, 6, 7, 8];
        var falling = Response.Gaussian([9.5, 6, 3.5, 2.75, 2.5, 1.5, 1.75, 1.25]);
        var negative = Fit(GlmSpec.Gamma(Line(x), falling, MeanLink.NegativeReciprocal));
        var positive = Fit(GlmSpec.Gamma(Line(x), falling, reciprocal));
        Near(-negative.Coefficients[0], positive.Coefficients[0]);
        Near(-negative.Coefficients[1], positive.Coefficients[1]);
        Near(negative.Covariance, positive.Covariance);
        Near(negative.FittedValues, positive.FittedValues);
    }

    [Fact]
    public void GroupedAndSeparateTrialsHaveTheSameCoefficients()
    {
        int[] group = [.. Enumerable.Range(0, 8).SelectMany(i => Enumerable.Repeat(i, s_trials[i]))];
        int[] outcome = [.. Enumerable.Range(0, 8).SelectMany(i => Enumerable.Range(0, s_trials[i]).Select(k => k < s_successes[i] ? 1 : 0))];
        foreach (var link in new[] { MeanLink.Probit, MeanLink.Cloglog })
        {
            var grouped = Fit(GlmSpec.Create(Line(s_x), Response.Binomial(s_successes, s_trials), link, VarianceLaw.Binomial));
            var separate = Fit(GlmSpec.Create(Line([.. group.Select(i => s_x[i])]), Response.Bernoulli(outcome), link, VarianceLaw.Binomial));
            Near(grouped.Coefficients.AsReadOnlySpan(), separate.Coefficients.AsReadOnlySpan());
            Near(grouped.Covariance, separate.Covariance);

            // The arrangements of the successes in each group are the only difference between the two likelihoods.
            var arrangements = Enumerable.Range(0, 8).Sum(i => CountRow.LogConstant(grouped.Specification.Response, i));
            Near(arrangements, grouped.LogLikelihood!.Value - separate.LogLikelihood!.Value);
        }
    }

    [Fact]
    public void AnExposureMultipliesTheExpectedNumberOfEvents()
    {
        double[] hours = [1, 2, 1, 1, 1.5, 2, 0.5, 1];
        var response = Response.Binomial(s_successes, s_trials);
        GlmSpec Create(Offset offset) => GlmSpec.Create(Line(s_x), response, MeanLink.Cloglog, VarianceLaw.Binomial, offset);
        var inHours = Fit(Create(Offset.LogExposure(hours)));
        var inMinutes = Fit(Create(Offset.LogExposure([.. hours.Select(hour => 60 * hour)])));
        Near(inHours.Coefficients[0] - Math.Log(60), inMinutes.Coefficients[0]);
        Near(inHours.Coefficients[1], inMinutes.Coefficients[1]);
        Near(inHours.FittedValues, inMinutes.FittedValues);
        SameFit(inHours, Fit(Create(Offset.Fixed([.. hours.Select(hour => Math.Log(hour))]))));

        // Half the events are expected in half the time, so the chance of none is the square root.
        var row = Rows(inHours, 0.25);
        var whole = inHours.PredictMean(row, Offset.LogExposure([1d]))[0];
        var half = inHours.PredictMean(row, Offset.LogExposure([0.5]))[0];
        Near(1 - Math.Sqrt(1 - whole), half);
        Assert.Throws<ArgumentException>("offset", () => inHours.PredictMean(row, Offset.Fixed([0d])));
        Assert.Throws<ArgumentException>("offset", () => inHours.PredictMean(row));
        Assert.Throws<ArgumentException>("offset", () => GlmSpec.Create(Line(s_x), response, MeanLink.Probit, VarianceLaw.Binomial,
            Offset.LogExposure(hours)));
    }

    [Fact]
    public void AModelInOtherUnitsHasTheSameFit()
    {
        double[] x = [1, 2, 3, 4, 5, 6, 7, 8];
        double[] y = [1.5, 1.25, 4.5, 3, 7.5, 4, 9, 8.25];
        foreach (var exponent in new[] { -900, -40, 40, 900 })
        {
            var scaled = Response.Gaussian([.. y.Select(value => Math.ScaleB(value, exponent))]);
            foreach (var (link, sign) in new[] { (MeanLink.Identity, 1), (MeanLink.NegativeReciprocal, -1) })
            {
                var expected = Fit(GlmSpec.Gamma(Line(x), Response.Gaussian(y), link));
                var actual = Fit(GlmSpec.Gamma(Line(x), scaled, link));
                Near(expected.Deviance, actual.Deviance);
                Near(expected.Dispersion!.Value, actual.Dispersion!.Value);
                for (var j = 0; j < 2; j++)
                {
                    Near(expected.Coefficients[j], Math.ScaleB(actual.Coefficients[j], -sign * exponent));
                }
            }
        }
    }

    [Fact]
    public void AStepNeverLeavesThePossibleMeans()
    {
        // The least-squares plane is negative at one corner, although other coefficients give each row a positive mean.
        double[] response = [1, 200, 0.001, 0.5];
        var design = new DesignMatrixBuilder().Continuous("a", [1d, 10, 1, 2]).Continuous("b", [10d, 1, 1, 9]).Build();
        var fit = Fit(GlmSpec.Gamma(design, Response.Gaussian(response), MeanLink.Identity));
        Assert.All(fit.FittedValues.ToArray(), mean => Assert.True(mean > 0));
        for (var j = 0; j < 2; j++)
        {
            Near(0, Enumerable.Range(0, 4).Sum(i => design[i, j] * (response[i] / fit.FittedValues[i] - 1) / fit.FittedValues[i]));
        }

        // No start from the data is possible here, because the known part of the first mean is -100.
        var offset = Offset.Fixed([-100d, 50, 3, 10]);
        var shifted = Fit(GlmSpec.Gamma(Line(1, 2, 3, 4), Response.Gaussian([1d, 2, 3, 5]), MeanLink.Identity, offset));
        Assert.All(shifted.FittedValues.ToArray(), mean => Assert.True(mean > 0));
        double[] y = [1, 2, 3, 5];
        Near(0, y.Select((value, i) => (value / shifted.FittedValues[i] - 1) / shifted.FittedValues[i]).Sum());
    }

    [Fact]
    public void AModelWithoutAPossibleMeanFails()
    {
        // The first and second means have opposite signs.
        var design = new DesignMatrixBuilder().Continuous("x", [-1d, 1, 2]).Build();
        var response = Response.Gaussian([1d, 2, 3]);
        Assert.Equal(ExtendedGlmError.ImpossibleMean, Fail(GlmSpec.Gamma(design, response, MeanLink.Identity)));
        Assert.Equal(ExtendedGlmError.ImpossibleMean, Fail(GlmSpec.Gamma(design, response, MeanLink.NegativeReciprocal)));
        var failure = Assert.IsType<ExtendedGlmResult.Failure>(Glm.Fit(GlmSpec.Gamma(design, response, MeanLink.Identity)));
        Assert.Contains("identity link and the gamma variance law", failure.ToString(), StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => failure.GetFitOrThrow());

        // A log link has a mean for every predictor.
        Assert.NotNull(Fit(GlmSpec.Gamma(design, response, MeanLink.Log)));
    }

    [Fact]
    public void AFitWithoutAMaximumFails()
    {
        var design = Line(0, 1, 2, 3);
        foreach (var link in new[] { MeanLink.Probit, MeanLink.Cloglog })
        {
            Assert.Equal(ExtendedGlmError.Separated,
                Fail(GlmSpec.Create(design, Response.Bernoulli([0, 0, 1, 1]), link, VarianceLaw.Binomial)));
            Assert.Equal(ExtendedGlmError.Separated,
                Fail(GlmSpec.Create(design, Response.Bernoulli([0, 0, 0, 0]), link, VarianceLaw.Binomial)));
            Assert.NotNull(Fit(GlmSpec.Create(design, Response.Bernoulli([0, 1, 0, 1]), link, VarianceLaw.Binomial)));
        }

        var zeros = Response.Poisson([0, 0, 0, 0]);
        Assert.Equal(ExtendedGlmError.Separated, Fail(GlmSpec.Quasi(design, zeros, MeanLink.Log, VarianceLaw.Poisson)));

        // The best mean is zero, which this law does not allow.
        Assert.Equal(ExtendedGlmError.NotConverged, Fail(GlmSpec.Quasi(design, zeros, MeanLink.Identity, VarianceLaw.Poisson)));

        var twice = new DesignMatrixBuilder().Intercept().Continuous("a", [0d, 1, 2, 3]).Continuous("b", [1d, 3, 5, 7]).Build();
        Assert.Equal(ExtendedGlmError.RankDeficient, Fail(GlmSpec.Gamma(twice, Response.Gaussian([1d, 2, 4, 5]), MeanLink.Log)));
        var spec = GlmSpec.Gamma(Line(s_x), Response.Gaussian(s_positive), MeanLink.Log);
        var stopped = Assert.IsType<ExtendedGlmResult.Failure>(Glm.Fit(spec, new CountFitOptions { MaxIterations = 1 }, TestContext.Current.CancellationToken));
        Assert.Equal((ExtendedGlmError.NotConverged, 1), (stopped.Error, stopped.Iterations));
    }

    [Fact]
    public void AnImpossiblePredictionThrows()
    {
        double[] x = [1, 2, 3, 4, 5, 6, 7, 8];
        double[] y = [1.5, 1.25, 4.5, 3, 7.5, 4, 9, 8.25];
        var identity = Fit(GlmSpec.Gamma(Line(x), Response.Gaussian(y), MeanLink.Identity));
        Near(identity.FittedValues, identity.PredictMean(Rows(identity, x)));
        Assert.Equal("rows", Assert.Throws<ArgumentOutOfRangeException>(() => identity.PredictMean(Rows(identity, 1, -1))).ParamName);
        Assert.Throws<ArgumentNullException>("rows", () => identity.PredictMean(null!));
        Assert.True(double.IsNaN(identity.PredictMean(Rows(identity, double.NaN))[0]));

        var log = Fit(GlmSpec.Gamma(Line(x), Response.Gaussian(y), MeanLink.Log));
        Assert.Throws<OverflowException>(() => log.PredictMean(Rows(log, 1e5)));
        Assert.Throws<OverflowException>(() => log.PredictMean(Rows(log, double.MaxValue)));

        var probit = Fit(GlmSpec.Create(Line(s_x), Response.Binomial(s_successes, s_trials), MeanLink.Probit, VarianceLaw.Binomial));
        Assert.Equal([0, 1], probit.PredictMean(Rows(probit, -1e5, 1e5)));

        // A quasi model can put a probability on a line, which then leaves the range from 0 to 1.
        var line = Fit(GlmSpec.Quasi(Line(0, 1, 2, 3), Response.Binomial([1, 3, 5, 9], 10), MeanLink.Identity, VarianceLaw.Binomial));
        Assert.Throws<ArgumentOutOfRangeException>("rows", () => line.PredictMean(Rows(line, 4)));
        Assert.Throws<ArgumentOutOfRangeException>("rows", () => line.PredictMean(Rows(line, -1)));
    }

    [Fact]
    public void ARowWithoutObservationsHasAMeanOnlyIfOneIsPossible()
    {
        double[] x = [1, 2, 3, 4, 5, -9, 6];
        double[] y = [1.5, 1.25, 4.5, 3, 7.5, 100, 4];
        var weights = ObservationWeights.Frequency([1, 1, 1, 1, 1, 0, 0]);
        var fit = Fit(GlmSpec.Gamma(Line(x), Response.Gaussian(y), MeanLink.Identity, weights: weights));
        var alone = Fit(GlmSpec.Gamma(Line(x[..5]), Response.Gaussian(y.AsSpan(0, 5)), MeanLink.Identity));
        SameFit(alone, fit);
        Assert.Equal(5, fit.ObservationCount);
        Assert.True(double.IsNaN(fit.FittedValues[5]) && double.IsNaN(fit.Residuals[5]));
        Near(alone.PredictMean(Rows(alone, 6)), fit.FittedValues[6..]);
        Near(4 - fit.FittedValues[6], fit.Residuals[6]);
    }

    [Fact]
    public void ASpecificationSaysWhatItsModelAssumes()
    {
        var design = Line(0, 1, 2);
        var gaussian = Response.Gaussian([1d, 2, 4]);
        var gamma = GlmSpec.Create(design, gaussian, MeanLink.Log, VarianceLaw.Gamma);
        var exponential = GlmSpec.Exponential(design, gaussian, MeanLink.Log);
        var quasi = GlmSpec.Quasi(design, gaussian, MeanLink.Identity, VarianceLaw.Constant);
        var ordinary = GlmSpec.Create(design, gaussian, MeanLink.Identity, VarianceLaw.Constant);
        var probit = GlmSpec.Create(design, Response.Binomial([1, 2, 3], 4), MeanLink.Probit, VarianceLaw.Binomial);
        Assert.Equal([null, 1, null, null, 1], new[] { gamma, exponential, quasi, ordinary, probit }.Select(spec => spec.KnownDispersion));
        Assert.Equal([false, false, true, false, false], new[] { gamma, exponential, quasi, ordinary, probit }.Select(spec => spec.IsQuasi));
        Assert.Same(VarianceLaw.Gamma, exponential.Variance);
        Assert.Null(Fit(gamma).Ordinary);
        Assert.NotNull(Fit(ordinary).Ordinary);
        Assert.Null(Fit(quasi).Ordinary);
    }

    [Fact]
    public void AGammaModelNeedsPositiveDataAndALinkForMeans()
    {
        var design = Line(0, 1, 2);
        var response = Response.Gaussian([1d, 2, 4]);
        foreach (var bad in new[] { 0, -1 })
        {
            var wrong = Response.Gaussian([1d, bad, 4]);
            Assert.Throws<ArgumentException>("response", () => GlmSpec.Gamma(design, wrong, MeanLink.Log));
            Assert.Throws<ArgumentException>("response", () => GlmSpec.Exponential(design, wrong, MeanLink.Log));
            Assert.Throws<ArgumentException>("response", () => GlmSpec.Quasi(design, wrong, MeanLink.Log, VarianceLaw.Gamma));
        }

        foreach (var link in new[] { MeanLink.Logit, MeanLink.Probit, MeanLink.Cloglog })
        {
            Assert.Throws<ArgumentException>("link", () => GlmSpec.Gamma(design, response, link));
            Assert.Throws<ArgumentException>("link", () => GlmSpec.Exponential(design, response, link));
        }

        Assert.Throws<ArgumentException>("variance",
            () => GlmSpec.Create(design, Response.Poisson([1, 2, 4]), MeanLink.Log, VarianceLaw.Gamma));
        Assert.Throws<ArgumentException>("response", () => GlmSpec.Quasi(design, response, MeanLink.Logit, VarianceLaw.Binomial));
        Assert.Throws<ArgumentException>("offset",
            () => GlmSpec.Gamma(design, response, MeanLink.Identity, Offset.LogExposure([1d, 2, 3])));
        Assert.Throws<ArgumentException>("weights",
            () => GlmSpec.Gamma(design, response, MeanLink.Log, weights: ObservationWeights.Precision([1d, 2])));
        Assert.Throws<ArgumentNullException>("design", () => GlmSpec.Gamma(null!, response, MeanLink.Log));
        Assert.Throws<ArgumentNullException>("response", () => GlmSpec.Exponential(design, null!, MeanLink.Log));
        Assert.Throws<ArgumentNullException>("link", () => GlmSpec.Gamma(design, response, null!));
        Assert.Throws<ArgumentNullException>("variance", () => GlmSpec.Quasi(design, response, MeanLink.Log, null!));

        // A missing value is not a mistake in the data. The fit reports it.
        var missing = GlmSpec.Gamma(design, Response.Gaussian(Series.Create([1, double.NaN, 4], name: "y")), MeanLink.Log);
        Assert.Equal([new MissingObservation("y", 1)], missing.Missing);
        Assert.Equal(ExtendedGlmError.MissingData, Fail(missing));
    }

    [Fact]
    public void CustomFunctionsMustAgreeWithEachOther()
    {
        var design = Line(0, 1, 2);
        var response = Response.Gaussian([1d, 2, 4]);
        GlmSpec Create(MeanLink link, VarianceLaw law) => GlmSpec.Quasi(design, response, link, law);
        Assert.Throws<ArgumentException>("link",
            () => Create(MeanLink.Custom("wrong inverse", Math.Log, eta => Math.Exp(eta) + 0.1, Math.Exp), VarianceLaw.Gamma));
        Assert.Throws<ArgumentException>("link",
            () => Create(MeanLink.Custom("wrong derivative", Math.Log, Math.Exp, eta => 1.01 * Math.Exp(eta)), VarianceLaw.Gamma));
        Assert.Throws<ArgumentException>("link",
            () => GlmSpec.Gamma(design, response, MeanLink.Custom("wrong sign", mean => -mean, eta => -eta, _ => 1)));
        Assert.Throws<ArgumentException>("variance",
            () => Create(MeanLink.Log, VarianceLaw.Custom("half the deviance", mean => mean,
                (y, mean) => y * Math.Log(y / mean) - (y - mean), lowestMean: 0)));
        Assert.Throws<ArgumentException>("variance",
            () => Create(MeanLink.Log, VarianceLaw.Custom("not zero at the mean", _ => 1, (y, mean) => 1 + (y - mean) * (y - mean))));
        Assert.Throws<ArgumentOutOfRangeException>("mean",
            () => Create(MeanLink.Log, VarianceLaw.Custom("negative variance", _ => -1)));
        Assert.Throws<ArgumentException>("response",
            () => Create(MeanLink.Log, VarianceLaw.Custom("too narrow", _ => 1, lowestMean: 0, highestMean: 3)));
    }

    [Fact]
    public void AnExceptionFromACustomFunctionReachesTheCaller()
    {
        var calls = 0;
        var law = VarianceLaw.Custom("fails later", mean => ++calls < 20 ? mean * mean : throw new InvalidTimeZoneException("mine"), lowestMean: 0);
        var spec = GlmSpec.Quasi(Line(s_x), Response.Gaussian(s_positive), MeanLink.Log, law);
        Assert.Equal("mine", Assert.Throws<InvalidTimeZoneException>(() => Glm.Fit(spec)).Message);
    }

    [Fact]
    public void ACallerCanCancelAFit()
    {
        var spec = GlmSpec.Gamma(Line(s_x), Response.Gaussian(s_positive), MeanLink.Log);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => Glm.Fit(spec, new(), canceled.Token));
        using var source = new CancellationTokenSource();
        var trials = 0;
        Assert.Throws<OperationCanceledException>(() => WeightedGlm.Fit(spec, new(), new(source.Token, _ =>
        {
            trials++;
            source.Cancel();
        })));
        Assert.Equal(1, trials);
    }

    [Fact]
    public void AFiniteMeanDoesNotNeedAFiniteDerivative()
    {
        var predictor = -Math.ScaleB(1, -600);
        var link = MeanLink.NegativeReciprocal;
        Assert.Equal(Math.ScaleB(1, 600), link.GetMean(predictor));
        Assert.Throws<ArgumentOutOfRangeException>("predictor", () => link.GetMeanDerivative(predictor));

        var custom = MeanLink.Custom("identity", x => x, x => x, _ => throw new InvalidOperationException());
        Assert.Equal(3, custom.GetMean(3));
        Assert.Throws<InvalidOperationException>(() => custom.GetMeanDerivative(3));
    }

    [Fact]
    public void TheCloglogDerivativeCanOutlastTheComplement()
    {
        // In units of the smallest positive double, 746 exp(1074 log(2) − 746) is about 156.77.
        var predictor = Math.Log(746);
        Assert.Equal(157 * double.Epsilon, MeanLink.Cloglog.GetMeanDerivative(predictor));
        Assert.Equal(0, MeanLink.Cloglog.GetMeanDerivative(1000));
    }

    [Fact]
    public void ALinkRefusesNumbersOutsideItsRange()
    {
        foreach (var link in new[] { MeanLink.Logit, MeanLink.Probit, MeanLink.Cloglog })
        {
            foreach (var mean in new[] { -0.1, 0, 1, 1.1, double.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>("mean", () => link.GetPredictor(mean));
            }

            Assert.Throws<ArgumentOutOfRangeException>("predictor", () => link.GetMean(double.NegativeInfinity));
        }

        foreach (var mean in new[] { 0, -1, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("mean", () => MeanLink.Log.GetPredictor(mean));
            Assert.Throws<ArgumentOutOfRangeException>("mean", () => MeanLink.NegativeReciprocal.GetPredictor(mean));
        }

        Assert.Throws<ArgumentOutOfRangeException>("predictor", () => MeanLink.NegativeReciprocal.GetMean(0));
        Assert.Throws<ArgumentOutOfRangeException>("predictor", () => MeanLink.NegativeReciprocal.GetMean(1));
        Assert.Throws<ArgumentOutOfRangeException>("predictor", () => MeanLink.Log.GetMean(710));
        Assert.Throws<ArgumentOutOfRangeException>("predictor", () => MeanLink.Log.GetMeanDerivative(710));
        foreach (var link in new[] { MeanLink.Identity, MeanLink.Probit, MeanLink.NegativeReciprocal, s_log })
        {
            Assert.True(double.IsNaN(link.GetMean(double.NaN)) && double.IsNaN(link.GetPredictor(double.NaN))
                && double.IsNaN(link.GetMeanDerivative(double.NaN)));
        }

        Assert.True(s_log.IsCustom);
        Assert.False(MeanLink.Log.IsCustom);
        Assert.Equal("my log", s_log.ToString());
        Assert.Throws<ArgumentException>("name", () => MeanLink.Custom(" ", Math.Log, Math.Exp, Math.Exp));
        Assert.Throws<ArgumentNullException>("link", () => MeanLink.Custom("a", null!, Math.Exp, Math.Exp));
        Assert.Throws<ArgumentNullException>("mean", () => MeanLink.Custom("a", Math.Log, null!, Math.Exp));
        Assert.Throws<ArgumentNullException>("derivative", () => MeanLink.Custom("a", Math.Log, Math.Exp, null!));
    }

    [Fact]
    public void AVarianceLawRefusesMeansOutsideItsLimits()
    {
        Assert.Equal([1, 0.1875, 0.25, 0.0625],
            new[] { VarianceLaw.Constant, VarianceLaw.Binomial, VarianceLaw.Poisson, VarianceLaw.Gamma }.Select(law => law.GetVariance(0.25)));
        foreach (var (law, mean) in new[]
        {
            (VarianceLaw.Binomial, 0d), (VarianceLaw.Binomial, 1), (VarianceLaw.Poisson, 0), (VarianceLaw.Gamma, -1),
            (VarianceLaw.Gamma, 1e200), (VarianceLaw.Constant, double.PositiveInfinity),
        })
        {
            Assert.Throws<ArgumentOutOfRangeException>("mean", () => law.GetVariance(mean));
        }

        Assert.True(double.IsNaN(VarianceLaw.Gamma.GetVariance(double.NaN)));
        Assert.Equal((0d, 1d), (VarianceLaw.Binomial.LowestMean, VarianceLaw.Binomial.HighestMean));
        var custom = VarianceLaw.Custom("mine", mean => mean, lowestMean: 0);
        Assert.Equal((true, false, "mine"), (custom.IsCustom, custom.HasUnitDeviance, custom.ToString()));
        Assert.Equal((false, true), (VarianceLaw.Gamma.IsCustom, VarianceLaw.Gamma.HasUnitDeviance));
        Assert.Throws<ArgumentException>("name", () => VarianceLaw.Custom("", mean => mean));
        Assert.Throws<ArgumentNullException>("variance", () => VarianceLaw.Custom("a", null!));
        Assert.Throws<ArgumentOutOfRangeException>("lowestMean", () => VarianceLaw.Custom("a", mean => mean, lowestMean: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("highestMean",
            () => VarianceLaw.Custom("a", mean => mean, lowestMean: 1, highestMean: 1));
    }

    [Fact]
    public void TheScoreIsTheSlopeOfTheDeviance()
    {
        var design = new DesignMatrixBuilder(1).Intercept().Build();
        MeanLink[] links = [MeanLink.Identity, MeanLink.Log, MeanLink.Logit, MeanLink.Probit, MeanLink.Cloglog, MeanLink.NegativeReciprocal, s_log];
        VarianceLaw[] laws = [VarianceLaw.Constant, VarianceLaw.Binomial, VarianceLaw.Poisson, VarianceLaw.Gamma, s_gamma];
        double[] predictors = [-30, -7, -2, -0.4, 0.3, 0.8, 2.5, 6];
        var checkedRows = 0;
        foreach (var law in laws)
        {
            foreach (var response in new Response[] { Response.Gaussian([0.7]), Response.Binomial([3], [8]) })
            {
                foreach (var link in links)
                {
                    var spec = GlmSpec.Quasi(design, response, link, law);
                    var rows = new GlmRows(spec, response);
                    foreach (var predictor in predictors)
                    {
                        var row = rows.Evaluate(0, predictor);
                        if (!double.IsFinite(row.Deviance))
                        {
                            // The variance of the custom law rounds to zero at the smallest means.
                            var impossible = GlmRows.GetMean(spec, predictor);
                            Assert.True(double.IsNaN(impossible) || (law == s_gamma && impossible < 1e-150));
                            continue;
                        }

                        var step = 1e-4 * Math.Min(1, Math.Abs(predictor));
                        var slope = (8 * (Deviance(step / 2) - Deviance(-step / 2)) - (Deviance(step) - Deviance(-step))) / (6 * step);
                        Assert.Equal(-2 * row.Score, slope, 1e-7 * (1 + Math.Abs(row.Score) + row.Deviance));
                        var (mean, derivative) = (link.GetMean(predictor), link.GetMeanDerivative(predictor));
                        // The variance of a mean near one has few digits here, and that of a tiny mean can round to zero.
                        if (mean is < 0 or (> 1e-150 and < 0.999))
                        {
                            var trials = response is BinomialResponse ? 8 : 1;
                            Assert.Equal(1, row.RootWeight / (derivative * Math.Sqrt(trials / law.GetVariance(mean))), 1e-9);
                        }

                        checkedRows++;

                        double Deviance(double change) => rows.Evaluate(0, predictor + change).Deviance;
                    }
                }
            }
        }

        Assert.InRange(checkedRows, 300, 560);
    }
}
