// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

/// <summary>The checks in docs/categorical-models-checks.md that need a frequency or a precision.</summary>
/// <remarks>ReferenceValues/README.md gives the source of each expected value and the comparisons that are still open.</remarks>
public sealed class GlmWorkedCheckTests
{
    private static ExtendedGlmFit Fit(DesignMatrix design, Response response, ObservationWeights? weights = null) =>
        Glm.Fit(GlmSpec.From(new RegressionSpec(design, response, response.Family switch
        {
            Family.Gaussian => Link.Identity,
            Family.Binomial => Link.Logit,
            _ => Link.Log,
        }), weights)).GetFitOrThrow();

    [Fact]
    public void C04TrialsAndFrequenciesGiveOneOddsRatioFromDifferentObservations()
    {
        // Two groups with 309 successes in 500 trials and 319 in 600.
        var groups = new DesignMatrixBuilder().Intercept().Continuous("first", [1d, 0]).Build();
        var grouped = Fit(groups, Response.Binomial([309, 319], [500, 600]));

        // The same people, with one row for each group and outcome.
        var cells = new DesignMatrixBuilder().Intercept().Continuous("first", [1d, 1, 0, 0]).Build();
        var outcomes = Response.Bernoulli([1, 0, 1, 0]);
        var people = ObservationWeights.Frequency([309, 191, 319, 281]);
        var individual = Fit(cells, outcomes, people);
        foreach (var fit in new[] { grouped, individual })
        {
            Near(1.425084934924256, Math.Exp(fit.Coefficients[1]));
            Near(Math.Sqrt(1d / 309 + 1d / 191 + 1d / 319 + 1d / 281), Math.Sqrt(fit.Covariance[1, 1]));
        }

        // Two groups are two observations, but 1,100 people are 1,100. So only the second fit has degrees of freedom.
        Assert.Equal((2, 0), (grouped.ObservationCount, grouped.DegreesOfFreedom));
        Assert.Equal((1100, 1098), (individual.ObservationCount, individual.DegreesOfFreedom));
        Near(0, grouped.Deviance);

        // The likelihood ratio statistic against one common probability is the same.
        const double Expected = 8.3223195507;
        var none = new DesignMatrixBuilder(2).Intercept().Build();
        Assert.Equal(Expected, Fit(none, Response.Binomial([309, 319], [500, 600])).Deviance - grouped.Deviance, 5e-10);
        var common = Fit(new DesignMatrixBuilder(4).Intercept().Build(), outcomes, people);
        Assert.Equal(Expected, common.Deviance - individual.Deviance, 5e-10);
        Assert.Equal(Expected, 2 * (individual.LogLikelihood!.Value - common.LogLikelihood!.Value), 5e-10);
    }

    [Fact]
    public void C07ASlopeHasTheErrorFromItsCenteredInformation()
    {
        // Invented readings, not those of the published example. One row stands for each reading and outcome.
        double[] reading = [48, 55, 55, 60, 60, 62, 65, 65, 70, 70, 74, 74, 80];
        int[] failed = [1, 1, 0, 1, 0, 1, 1, 0, 1, 0, 1, 0, 0];
        int[] count = [1, 2, 1, 1, 2, 1, 1, 4, 1, 5, 1, 3, 4];
        var design = new DesignMatrixBuilder().Intercept().Continuous("reading", reading).Build();
        var fit = Fit(design, Response.Bernoulli(failed), ObservationWeights.Frequency(count));
        int[] each = [.. Enumerable.Range(0, count.Length).SelectMany(i => Enumerable.Repeat(i, count[i]))];
        var individual = GeneralizedLinearModel.FitBinomial(
            new RegressionSpec(design, Response.Bernoulli(failed), Link.Logit).SelectRows(each)).GetFitOrThrow();
        NearSummary(individual, fit);

        // Taking out the intercept leaves the weighted sum of squares around the weighted mean reading.
        double[] information = [.. count.Select((n, i) => n * fit.FittedValues[i] * (1 - fit.FittedValues[i]))];
        var mean = information.Zip(reading, (w, x) => w * x).Sum() / information.Sum();
        var centered = information.Zip(reading, (w, x) => w * (x - mean) * (x - mean)).Sum();
        Near(1 / Math.Sqrt(centered), Math.Sqrt(fit.Covariance[1, 1]));

        // The rows of a fitted model with an intercept have residuals that cancel, and so do their products with a reading.
        Near(0, count.Select((n, i) => n * fit.Residuals[i]).Sum());
        Near(0, count.Select((n, i) => n * reading[i] * fit.Residuals[i]).Sum());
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
    public void C14EachLogitModelHasOneFitFromTrialsOrFrequencies(string model, int df, double deviance)
    {
        // The synthetic table and its deviances are those of TableFitReferenceTests, from a calculation on its margins.
        ArgumentNullException.ThrowIfNull(model);
        int[] totals = [34, 26, 39, 41, 32, 37, 29, 38];
        int[] high = [6, 10, 18, 11, 19, 21, 14, 28];
        var grouped = Fit(Design(8), Response.Binomial(high, totals));
        Assert.Equal((8, df), (grouped.ObservationCount, grouped.DegreesOfFreedom));
        Near(deviance, grouped.Deviance);

        // Rows 0 to 7 are the high counts and rows 8 to 15 the low ones.
        int[] cells = [.. high, .. totals.Zip(high, (n, y) => n - y)];
        var outcomes = Response.Bernoulli([.. Enumerable.Range(0, 16).Select(i => i < 8 ? 1 : 0)]);
        var individual = Fit(Design(16), outcomes, ObservationWeights.Frequency(cells));
        Near(grouped.Coefficients.AsReadOnlySpan(), individual.Coefficients.AsReadOnlySpan());
        Near(grouped.Covariance, individual.Covariance);
        Near(grouped.FittedValues, individual.FittedValues[..8]);
        Near(grouped.FittedValues, individual.FittedValues[8..]);
        Assert.Equal(totals.Sum(), individual.ObservationCount);

        // A separate probability for each profile has this deviance from the individual outcomes.
        var profiles = cells.Select((n, i) => -2 * n * Math.Log((double)n / totals[i % 8])).Sum();
        Near(deviance, individual.Deviance - profiles);

        DesignMatrix Design(int rows)
        {
            var builder = new DesignMatrixBuilder(rows).Intercept();
            for (var axis = 0; axis < 3; axis++)
            {
                var name = "WMD".Substring(axis, 1);
                if (model.Contains(name, StringComparison.Ordinal))
                {
                    builder = builder.Continuous<int>(name, [.. Enumerable.Range(0, rows).Select(i => (i >> (2 - axis)) & 1)]);
                }
            }

            foreach (var term in model.Split(' ').Where(term => term.Length == 2))
            {
                builder = builder.Interaction(term[..1], term[1..]);
            }

            return builder.Build();
        }
    }

    [Theory]
    [InlineData(1, 1, 1, 1)]
    [InlineData(0.5, 2, 0.25, 3)]
    [InlineData(1e-6, 1, 1e6, 10)]
    public void C33ACommonMeanIsTheWeightedMean(double a, double b, double c, double d)
    {
        double[] precisions = [a, b, c, d];
        double[] y = [1, 2, 4, 5];
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var weights = ObservationWeights.Precision(precisions);
        var gaussian = Fit(design, Response.Gaussian(y), weights);
        var poisson = Fit(design, Response.Poisson([1, 2, 4, 5]), weights);
        var binomial = Fit(design, Response.Binomial([1, 2, 4, 5], 8), weights);

        // The score is a weighted sum of residuals in all three models. It is zero at the weighted mean.
        var total = precisions.Sum();
        var mean = precisions.Zip(y, (w, value) => w * value).Sum() / total;
        Near(mean, gaussian.Coefficients[0]);
        Near(Math.Log(mean), poisson.Coefficients[0]);
        Near(Math.Log(mean / (8 - mean)), binomial.Coefficients[0]);
        foreach (var fit in new[] { gaussian, poisson, binomial })
        {
            Near(0, precisions.Select((w, i) => w * fit.Residuals[i]).Sum() / total);
        }

        // The variance is the inverse of the curvature: the total precision times the variance law at the mean.
        var squares = precisions.Zip(y, (w, value) => w * (value - mean) * (value - mean)).Sum();
        Near(squares / 3, gaussian.Dispersion!.Value);
        Near(squares / 3 / total, gaussian.Covariance[0, 0]);
        Near(1 / (total * mean), poisson.Covariance[0, 0]);
        Near(1 / (total * mean * (1 - mean / 8)), binomial.Covariance[0, 0]);

        // Counts with a precision have no likelihood, even if each precision is one.
        Assert.NotNull(gaussian.LogLikelihood);
        Assert.Null(poisson.LogLikelihood);
        Assert.Null(binomial.LogLikelihood);
    }

    [Theory]
    [InlineData(1, 1, 1, 1)]
    [InlineData(0.5, 2, 0.25, 3)]
    [InlineData(1e-6, 1, 1e6, 10)]
    public void C33AGammaMeanIsTheWeightedMeanWithEachLink(double a, double b, double c, double d)
    {
        double[] precisions = [a, b, c, d];
        double[] y = [1, 2, 4, 5];
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var total = precisions.Sum();
        var mean = precisions.Zip(y, (w, value) => w * value).Sum() / total;
        var pearson = precisions.Zip(y, (w, value) => w * (value / mean - 1) * (value / mean - 1)).Sum();
        var deviance = precisions.Zip(y, (w, value) => 2 * w * (value / mean - 1 - Math.Log(value / mean))).Sum();
        foreach (var (link, predictor, derivative) in new[]
        {
            (MeanLink.Identity, mean, 1), (MeanLink.Log, Math.Log(mean), mean), (MeanLink.NegativeReciprocal, -1 / mean, mean * mean),
        })
        {
            var weights = ObservationWeights.Precision(precisions);
            var gamma = Glm.Fit(GlmSpec.Gamma(design, Response.Gaussian(y), link, weights: weights)).GetFitOrThrow();
            var exponential = Glm.Fit(GlmSpec.Exponential(design, Response.Gaussian(y), link, weights: weights)).GetFitOrThrow();

            // The curvature is the total precision times the squared derivative over the squared mean.
            var unit = mean * mean / (total * derivative * derivative);
            foreach (var fit in new[] { gamma, exponential })
            {
                Near(predictor, fit.Coefficients[0]);
                Near(mean, fit.FittedValues[0]);
                Near(deviance, fit.Deviance);
                Near(0, precisions.Select((w, i) => w * fit.Residuals[i]).Sum() / total);
            }

            Near(pearson / 3, gamma.Dispersion!.Value);
            Near(pearson / 3 * unit, gamma.Covariance[0, 0]);
            Assert.Equal(1, exponential.Dispersion);
            Near(unit, exponential.Covariance[0, 0]);
        }
    }

    [Fact]
    public void C33TheLikelihoodOfAnExponentialModelIsThatOfItsRate()
    {
        // With a mean of 3, each waiting time y has the log density -log 3 - y / 3.
        double[] y = [1, 2, 4, 5];
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var exponential = Glm.Fit(GlmSpec.Exponential(design, Response.Gaussian(y), MeanLink.Identity)).GetFitOrThrow();
        Near(3, exponential.Coefficients[0]);
        Near(-4 * Math.Log(3) - 4, exponential.LogLikelihood!.Value);

        // A shape of k gives k log(k / 3) - log Γ(k) + (k - 1) log y - k y / 3. No shape can do better than the fitted one.
        var gamma = Glm.Fit(GlmSpec.Gamma(design, Response.Gaussian(y), MeanLink.Identity)).GetFitOrThrow();
        double At(int k) => y.Sum(value => k * Math.Log(k / 3d) - Math.Log(Enumerable.Range(1, k - 1).Aggregate(1d, (f, i) => f * i))
            + (k - 1) * Math.Log(value) - k * value / 3);
        Near(exponential.LogLikelihood.Value, At(1));
        var best = gamma.LogLikelihood!.Value;
        Assert.All(Enumerable.Range(1, 12), k => Assert.True(At(k) <= best + 1e-12));
        Assert.True(best - Math.Max(At(3), At(4)) < 0.05);
    }

    [Fact]
    public void C03AMixtureOfRatesHasADispersionAboveOne()
    {
        // Half of the counts have a rate of 2 and half a rate of 6. The mean rate is 4 and the variance of the rates is 4, so
        // the variance of a count is 4 + 4, twice its mean. The frequencies are the exact probabilities, times a large number.
        const double Rows = 1e9;
        const int Counts = 45;
        double[] rates = [2, 6];
        var frequencies = new int[Counts];
        for (var y = 0; y < Counts; y++)
        {
            var factorial = Enumerable.Range(1, y).Aggregate(1.0, (product, k) => product * k);
            frequencies[y] = (int)Math.Round(Rows * rates.Average(rate => Math.Exp(-rate) * Math.Pow(rate, y) / factorial));
        }

        var design = new DesignMatrixBuilder(Counts).Intercept().Build();
        var spec = GlmSpec.Create(design, Response.Poisson([.. Enumerable.Range(0, Counts)]), MeanLink.Log, VarianceLaw.Poisson,
            weights: ObservationWeights.Frequency(frequencies));
        var fit = Glm.Fit(spec).GetFitOrThrow();
        Assert.Equal(4, fit.FittedValues[0], 1e-6);

        // Rounding each frequency to a whole number changes the sum of squares by at most one part in 10⁵.
        Assert.Equal(2, fit.WithDispersion(Dispersion.Pearson).Dispersion, 2e-5);
    }

    [Fact]
    public void C34ExtraVariationMultipliesTheVarianceOfPoissonCounts()
    {
        int[] counts = [1, 3, 6, 2, 9];
        double[] group = [0, 0, 0, 1, 1];
        var response = Response.Poisson(counts);
        var design = new DesignMatrixBuilder().Intercept().Continuous("group", group).Build();
        var full = GlmSpec.Create(design, response, MeanLink.Log, VarianceLaw.Poisson);
        var reduced = Glm.Fit(full.Without(design.Schema.Term("group"))).GetFitOrThrow();

        // The mean is 21/5. The squared residuals divided by it add up to 2.547619048 for each degree of freedom.
        var pearson = reduced.WithDispersion(Dispersion.Pearson);
        Assert.Equal(2.547619048, pearson.Dispersion, 5e-10);
        Near(counts.Sum(y => (y - 4.2) * (y - 4.2)) / 4.2 / 4, pearson.Dispersion);
        Near(1d / 21, pearson.UnitCovariance[0, 0]);
        Near(pearson.Dispersion / 21, pearson.Covariance[0, 0]);

        // The deviance of a model with one mean for each group is 2 Σ y log(y / mean).
        var single = counts.Sum(y => 2 * y * Math.Log(y / 4.2));
        var separate = counts.Select((y, i) => 2 * y * Math.Log(y / (group[i] == 0 ? 10d / 3 : 5.5))).Sum();
        var deviance = reduced.WithDispersion(Dispersion.Deviance);
        Near(single / 4, deviance.Dispersion);
        Near(4, deviance.ScaledDeviance);
        Near(single / pearson.Dispersion, pearson.ScaledDeviance);
        Assert.Equal((4, 4), (pearson.DegreesOfFreedom, deviance.DegreesOfFreedom));

        // The dispersion of the larger model is in the F statistic. That of the smaller one would give another value.
        var scaled = Glm.Fit(full).GetFitOrThrow().WithDispersion(Dispersion.Pearson);
        var scale = counts.Select((y, i) => group[i] == 0 ? (y - 10d / 3) * (y - 10d / 3) / (10d / 3) : (y - 5.5) * (y - 5.5) / 5.5).Sum() / 3;
        Near(scale, scaled.Dispersion);
        var test = scaled.Compare(reduced);
        Near((single - separate) / scale, test.Statistic);
        Assert.Equal((1, 3), (test.NumeratorDegreesOfFreedom, test.DenominatorDegreesOfFreedom));
        Assert.True(Math.Abs(test.Statistic - (single - separate) / pearson.Dispersion) > 0.01);

        // With a known dispersion of one, the same difference is the likelihood ratio statistic.
        var known = Glm.Fit(full).GetFitOrThrow().WithDispersion(Dispersion.Fixed(1)).Compare(reduced);
        Near(single - separate, known.Statistic);
        Assert.Null(known.DenominatorDegreesOfFreedom);
    }

    [Fact]
    public void C34GroupedTrialsCanShowExtraVariation()
    {
        int[] successes = [2, 15, 7, 18];
        const int Trials = 20;
        const double P = 42d / 80;
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var fit = Fit(design, Response.Binomial(successes, Trials));
        var scaled = fit.WithDispersion(Dispersion.Pearson);
        Near(successes.Sum(y => (y - Trials * P) * (y - Trials * P)) / (Trials * P * (1 - P)) / 3, scaled.Dispersion);
        Near(1 / (80 * P * (1 - P)), scaled.UnitCovariance[0, 0]);
        Assert.Equal(DispersionWarnings.None, scaled.Warnings);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(17)]
    public void C34SingleTrialsSayNothingAboutTheDispersion(int successes)
    {
        // With one trial in each row, the squared residuals divided by p (1 - p) add up to the number of rows, whatever p is.
        const int Rows = 20;
        var response = Response.Bernoulli([.. Enumerable.Range(0, Rows).Select(i => i < successes ? 1 : 0)]);
        var fit = Fit(new DesignMatrixBuilder(Rows).Intercept().Build(), response);
        var pearson = fit.WithDispersion(Dispersion.Pearson);
        Near((double)Rows / (Rows - 1), pearson.Dispersion);

        // The deviance depends only on p, so it cannot measure how well the model fits either.
        var p = (double)successes / Rows;
        var deviance = fit.WithDispersion(Dispersion.Deviance);
        Near(-2 * Rows * (p * Math.Log(p) + (1 - p) * Math.Log(1 - p)) / (Rows - 1), deviance.Dispersion);
        Assert.True(pearson.Warnings.HasFlag(DispersionWarnings.SingleTrials));
        Assert.True(deviance.Warnings.HasFlag(DispersionWarnings.SingleTrials));
    }

    [Fact]
    public void C19AnIntervalForTheMedianDoseDependsOnItsConstruction()
    {
        // The published estimates and their covariance are enough. The doses themselves are not in this repository.
        const double Critical = 2.5758;
        var line = new LinearEstimatePair(3.8746668850, 2.7122145620, 1.1761475037, 0.6901304249, 0.4215124956);
        var target = MeanLink.Logit.GetPredictor(0.5);
        var estimate = InverseResponse.Estimate(line, target, DoseTransform.Log);
        Assert.Equal(-1.4285989536, estimate.TransformedDose, 1e-9);
        Assert.Equal(0.09369033994, estimate.TransformedStandardError, 1e-9);
        Assert.Equal(0.2396444401, estimate.Dose, 1e-9);
        Assert.Equal(0.02245236906, estimate.StandardError, 1e-9);

        // Each construction has its own limits, so none can stand in for another.
        var original = InverseResponse.Delta(line, target, Critical, DoseTransform.Log, DoseScale.Original).Ranges.Single();
        Assert.Equal(0.181811628, original.Lower, 1e-8);
        Assert.Equal(0.297477252, original.Upper, 1e-8);
        var transformed = InverseResponse.Delta(line, target, Critical, DoseTransform.Log, DoseScale.Transformed).Ranges.Single();
        Assert.Equal(0.188260896, transformed.Lower, 1e-8);
        Assert.Equal(0.305052503, transformed.Upper, 1e-8);
        var fieller = InverseResponse.Fieller(line, target, Critical, DoseTransform.Log);
        Assert.Equal(ConfidenceSetKind.Interval, fieller.Kind);
        Assert.Equal(0.195384596, fieller.Ranges.Single().Lower, 1e-8);
        Assert.Equal(0.379679689, fieller.Ranges.Single().Upper, 1e-8);
    }
}
