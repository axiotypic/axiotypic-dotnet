// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

public sealed class ScaledInferenceTests
{
    private static readonly double[] s_x = [-1.5, -1, -0.5, 0, 0.5, 1, 1.5, 2];
    private static readonly double[] s_group = [0, 1, 1, 0, 0, 1, 1, 0];
    private static readonly double[] s_y = [0.3, 1.9, 0.8, 1.4, 6.5, 2.75, 1.1, 14];
    private static readonly int[] s_counts = [9, 12, 7, 15, 31, 18, 40, 52];

    private static DesignMatrix Design() =>
        new DesignMatrixBuilder().Intercept().Continuous("x", s_x).Continuous("group", s_group).Build();

    private static DesignMatrix Mean(int rows) => new DesignMatrixBuilder(rows).Intercept().Build();

    private static ExtendedGlmFit Fit(GlmSpec spec) => Glm.Fit(spec).GetFitOrThrow();

    private static GlmSpec Gaussian(DesignMatrix design, ObservationWeights? weights = null) =>
        GlmSpec.Create(design, Response.Gaussian(s_y), MeanLink.Identity, VarianceLaw.Constant, weights: weights);

    private static GlmSpec Poisson(DesignMatrix design, params int[] counts) =>
        GlmSpec.Create(design, Response.Poisson(counts), MeanLink.Log, VarianceLaw.Poisson);

    private static void Same(MarginalEstimate expected, MarginalEstimate actual)
    {
        Near([expected.Estimate, expected.StandardError, expected.Statistic, expected.PValue],
            [actual.Estimate, actual.StandardError, actual.Statistic, actual.PValue]);
        Assert.Equal(expected.DegreesOfFreedom, actual.DegreesOfFreedom);
    }

    private static void Same(FittedInterval[] expected, FittedInterval[] actual)
    {
        Near(Array.ConvertAll(expected, e => e.Mean), Array.ConvertAll(actual, a => a.Mean));
        Near(Array.ConvertAll(expected, e => e.Lower), Array.ConvertAll(actual, a => a.Lower));
        Near(Array.ConvertAll(expected, e => e.Upper), Array.ConvertAll(actual, a => a.Upper));
    }

    [Fact]
    public void AGaussianModelHasItsOrdinaryTests()
    {
        var spec = Gaussian(Design());
        var ordinary = (GaussianFit)Fit(spec).Ordinary!;
        var small = spec.Without(spec.Design.Schema.Term("group"));
        var contrast = Contrast.Difference(ordinary.Schema.Transform(new DataFrame([Series.Create([0d, 1], name: "x"),
            Series.Create([1d, 0], name: "group")])), 1, 0);
        var both = Contrast.Stack(Contrast.ForColumn(ordinary.Schema.Columns[1]), Contrast.ForColumn(ordinary.Schema.Columns[2]));

        // Precisions of one describe the same model, but another solver fits it.
        var ones = ObservationWeights.Precision([1d, 1, 1, 1, 1, 1, 1, 1]);
        foreach (var weights in new[] { null, ones })
        {
            var full = GlmSpec.From(spec.Regression, weights);
            var reduced = Fit(full.Without(full.Design.Schema.Term("group")));
            foreach (var method in new[] { Dispersion.Pearson, Dispersion.Deviance })
            {
                var scaled = Fit(full).WithDispersion(method);
                Near(ordinary.ResidualVariance, scaled.Dispersion);
                Near(ordinary.Covariance, scaled.Covariance);
                Near(5, scaled.ScaledPearson);
                Near(5, scaled.ScaledDeviance);
                Same(ordinary.Estimate(contrast)[0], scaled.Estimate(contrast)[0]);
                Same(ordinary.Estimate(Contrast.ForColumn(ordinary.Schema.Columns[2]))[0], scaled.GetCoefficientTest(2));
                Same(ordinary.GetConfidenceIntervals(spec.Design, level: 0.9), scaled.GetConfidenceIntervals(spec.Design, level: 0.9));
                Same(ordinary.GetPredictionIntervals(spec.Design, level: 0.9), scaled.GetPredictionIntervals(spec.Design, level: 0.9));
                var (wald, expectedWald) = (scaled.WaldTest(both.EqualTo([1, 2])), ordinary.WaldTest(both.EqualTo([1, 2])));
                Near([expectedWald.Statistic, expectedWald.PValue], [wald.Statistic, wald.PValue]);
                Assert.Equal(expectedWald.DenominatorDegreesOfFreedom, wald.DenominatorDegreesOfFreedom);
                var (test, expected) = (scaled.Compare(reduced), ordinary.CompareNested((GaussianFit)Fit(small).Ordinary!));
                Near([expected.Statistic, expected.PValue], [test.Statistic, test.PValue]);
                Near(reduced.Deviance - ordinary.Deviance, test.DevianceDifference);
                Assert.Equal(DispersionWarnings.None, scaled.Warnings);
            }
        }
    }

    [Fact]
    public void ADispersionOfOneGivesTheOrdinaryTestsOfCounts()
    {
        var spec = Poisson(Design(), s_counts);
        var fit = Fit(spec);
        var ordinary = (PoissonFit)fit.Ordinary!;
        var reduced = Fit(spec.Without(spec.Design.Schema.Term("group")));
        var scaled = fit.WithDispersion(Dispersion.Fixed(1));
        Near(ordinary.Covariance, scaled.Covariance);
        Near(ordinary.Covariance, scaled.UnitCovariance);
        Same(ordinary.GetCoefficientTest(1), scaled.GetCoefficientTest(1));
        var expected = LikelihoodRatioTest.Compare(reduced.Ordinary!, ordinary);
        var test = scaled.Compare(reduced);
        Near([expected.Statistic, expected.Statistic, expected.PValue], [test.DevianceDifference, test.Statistic, test.PValue]);
        Assert.Equal((1, null), (test.NumeratorDegreesOfFreedom, test.DenominatorDegreesOfFreedom));
        var hypothesis = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[1]), Contrast.ForColumn(fit.Schema.Columns[2])).EqualTo();
        Near(ordinary.WaldTest(hypothesis).Statistic, scaled.WaldTest(hypothesis).Statistic);
        Near(ordinary.WaldTest(hypothesis).PValue, scaled.WaldTest(hypothesis).PValue);

        // One restriction on several coefficients is the square of its own statistic.
        var single = Contrast.Linear(fit.Schema, [1, -2, 0.5]);
        Near(ordinary.WaldTest(single.EqualTo([2])).Statistic, scaled.WaldTest(single.EqualTo([2])).Statistic);
        var estimate = scaled.Estimate(single)[0];
        Near(Math.Pow((estimate.Estimate - 2) / estimate.StandardError, 2), scaled.WaldTest(single.EqualTo([2])).Statistic);
        Near(estimate.PValue, scaled.WaldTest(single.EqualTo()).PValue);

        // Every standard error of another choice has the same ratio.
        var pearson = fit.WithDispersion(Dispersion.Pearson);
        Near(pearson.Dispersion, Math.Pow(pearson.GetCoefficientTest(2).StandardError / scaled.GetCoefficientTest(2).StandardError, 2));
        Near(pearson.Dispersion * 5, fit.PearsonStatistic);
        Assert.Same(fit, pearson.Fit);
        Assert.Same(Dispersion.Pearson, pearson.Method);
        Near(1, fit.Dispersion!.Value);
    }

    [Fact]
    public void AnEstimateNeedsResidualsThatAreNotRounding()
    {
        // One coefficient for each row leaves no degrees of freedom.
        var line = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1]).Build();
        ExtendedGlmFit[] saturated =
        [
            Fit(Poisson(line, 3, 8)),
            Fit(GlmSpec.Create(line, Response.Gaussian([3d, 8]), MeanLink.Identity, VarianceLaw.Constant)),
            Fit(GlmSpec.Gamma(line, Response.Gaussian([3d, 8]), MeanLink.Log)),
        ];

        // Here there are some, but the means equal the observations.
        ExtendedGlmFit[] exact =
        [
            Fit(Poisson(Mean(3), 4, 4, 4)),
            Fit(GlmSpec.Create(Mean(3), Response.Binomial([3, 3, 3], 7), MeanLink.Probit, VarianceLaw.Binomial)),
            Fit(GlmSpec.Gamma(Mean(3), Response.Gaussian([0.7, 0.7, 0.7]), MeanLink.Log)),
            Fit(GlmSpec.Create(Mean(3), Response.Gaussian([4d, 4, 4]), MeanLink.Identity, VarianceLaw.Constant)),
            Fit(GlmSpec.Create(new DesignMatrixBuilder().Intercept().Continuous("x", [0.1, 0.2, 0.4]).Build(),
                Response.Gaussian([0.3, 0.6, 1.2]), MeanLink.Identity, VarianceLaw.Constant,
                weights: ObservationWeights.Precision([1d, 2, 3]))),
        ];
        foreach (var fit in saturated.Concat(exact))
        {
            Assert.Throws<InvalidOperationException>(() => fit.WithDispersion(Dispersion.Pearson));
            Assert.Throws<InvalidOperationException>(() => fit.WithDispersion(Dispersion.Deviance));

            // A known dispersion needs no residuals.
            var known = fit.WithDispersion(Dispersion.Fixed(0.25));
            Near(known.UnitCovariance, known.Covariance, 0.25);
            Assert.True(known.GetCoefficientTest(0).StandardError > 0);
        }

        Near(0.25, saturated[1].WithDispersion(Dispersion.Fixed(0.25)).Covariance[0, 0]);
        Near(0.5, saturated[1].WithDispersion(Dispersion.Fixed(0.25)).Covariance[1, 1]);
    }

    [Fact]
    public void ADispersionMustBePositive()
    {
        foreach (var value in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("value", () => Dispersion.Fixed(value));
        }

        Assert.Equal(["Pearson", "deviance", "fixed at 2.5"],
            new[] { Dispersion.Pearson, Dispersion.Deviance, Dispersion.Fixed(2.5) }.Select(method => method.ToString()));
        Assert.Equal((null, 2.5), (Dispersion.Pearson.FixedValue, Dispersion.Fixed(2.5).FixedValue));
        var fit = Fit(Poisson(Mean(5), 1, 3, 6, 2, 9));
        Assert.Throws<ArgumentNullException>("dispersion", () => fit.WithDispersion(null!));
        Assert.Equal("Dispersion 2.54762 (Pearson, 4 degrees of freedom)", fit.WithDispersion(Dispersion.Pearson).ToString());
        Assert.Equal("Dispersion 2.5 (fixed)", fit.WithDispersion(Dispersion.Fixed(2.5)).ToString());
    }

    [Fact]
    public void AComparisonNeedsNestedModelsThatAgreeInEveryOtherPart()
    {
        var spec = Poisson(Design(), s_counts);
        var term = spec.Design.Schema.Term("group");
        var full = Fit(spec).WithDispersion(Dispersion.Pearson);
        var reduced = Fit(spec.Without(term));

        // The other parts of the model stay the same objects.
        Assert.Same(spec.Response, spec.Without(term).Response);
        Assert.Equal(["Intercept", "x"], spec.Without(term).Design.Schema.Columns.Select(column => column.DisplayName));
        Assert.Throws<ArgumentNullException>("reduced", () => full.Compare(null!));
        ExtendedGlmFit[] wrong =
        [
            full.Fit,
            Fit(Poisson(spec.Without(term).Design, s_counts)),
            Fit(GlmSpec.Quasi(spec.Without(term).Design, spec.Response, MeanLink.Log, VarianceLaw.Poisson)),
            Fit(GlmSpec.From(spec.Without(term).Regression, ObservationWeights.Precision(s_y))),
            Fit(GlmSpec.Create(spec.Without(term).Design, spec.Response, MeanLink.Log, VarianceLaw.Poisson, Offset.Fixed(s_x))),
            Fit(Gaussian(spec.Without(term).Design)),
            Fit(GlmSpec.Create(new DesignMatrixBuilder().Continuous("group", s_group).Build(), spec.Response, MeanLink.Log,
                VarianceLaw.Poisson)),
        ];
        Assert.All(wrong, fit => Assert.Throws<ArgumentException>("reduced", () => full.Compare(fit)));
        Assert.Throws<ArgumentException>("reduced", () => reduced.WithDispersion(Dispersion.Pearson).Compare(full.Fit));

        // Two designs can also be made one after the other, if the extra columns are last.
        var exposure = Offset.LogExposure([1d, 2, 1, 1, 3, 1, 2, 1]);
        GlmSpec Quasi(DesignMatrix design) => GlmSpec.Quasi(design, spec.Response, MeanLink.Log, VarianceLaw.Poisson, exposure);
        var first = Fit(Quasi(new DesignMatrixBuilder().Intercept().Continuous("x", s_x).Build()));
        var second = Fit(Quasi(Design())).WithDispersion(Dispersion.Pearson);
        var smaller = second.Fit.Specification.Without(second.Fit.Schema.Term("group"));
        Near(second.Compare(first).PValue, second.Compare(Fit(smaller)).PValue);
        Assert.Same(exposure, smaller.Offset);
    }

    [Fact]
    public void ALawWithoutADevianceHasOnlyAWaldTest()
    {
        var law = VarianceLaw.Custom("no deviance", mean => mean, lowestMean: 0);
        var spec = GlmSpec.Quasi(Design(), Response.Gaussian(s_y), MeanLink.Log, law);
        var fit = Fit(spec);
        Assert.Throws<InvalidOperationException>(() => fit.WithDispersion(Dispersion.Deviance));
        var scaled = fit.WithDispersion(Dispersion.Pearson);
        Assert.True(double.IsNaN(scaled.ScaledDeviance));
        var reduced = Fit(spec.Without(spec.Design.Schema.Term("group")));
        Assert.Throws<InvalidOperationException>(() => scaled.Compare(reduced));

        // The same law with its deviance has the same estimates and Wald test.
        var poisson = Fit(GlmSpec.Quasi(Design(), Response.Gaussian(s_y), MeanLink.Log, VarianceLaw.Poisson))
            .WithDispersion(Dispersion.Pearson);
        var hypothesis = Contrast.ForColumn(fit.Schema.Columns[2]).EqualTo();
        var expected = poisson.WaldTest(Contrast.ForColumn(poisson.Fit.Schema.Columns[2]).EqualTo());
        Near([expected.Statistic, expected.PValue], [scaled.WaldTest(hypothesis).Statistic, scaled.WaldTest(hypothesis).PValue]);
        Same(poisson.GetCoefficientTest(2), scaled.GetCoefficientTest(2));
        Near(scaled.WaldTest(hypothesis).PValue, scaled.GetCoefficientTest(2).PValue);
    }

    [Fact]
    public void AWarningNamesDataThatCannotShowTheDispersion()
    {
        DispersionWarnings Warn(GlmSpec spec, Dispersion? method = null) => Fit(spec).WithDispersion(method ?? Dispersion.Pearson).Warnings;
        GlmSpec Binomial(int trials, params int[] successes) =>
            GlmSpec.Create(Mean(successes.Length), Response.Binomial(successes, trials), MeanLink.Logit, VarianceLaw.Binomial);
        const DispersionWarnings Both = DispersionWarnings.SingleTrials | DispersionWarnings.SmallExpectedCounts;
        Assert.Equal(DispersionWarnings.None, Warn(Poisson(Mean(4), 5, 9, 8, 6)));
        Assert.Equal(DispersionWarnings.SmallExpectedCounts, Warn(Poisson(Mean(4), 5, 5, 4, 5)));
        Assert.Equal(DispersionWarnings.None, Warn(Binomial(20, 5, 9, 8, 14)));
        Assert.Equal(DispersionWarnings.SmallExpectedCounts, Warn(Binomial(20, 1, 3, 2, 4)));

        // Failures count as much as successes.
        Assert.Equal(DispersionWarnings.SmallExpectedCounts, Warn(Binomial(20, 19, 17, 18, 16)));
        Assert.Equal(Both, Warn(Binomial(1, 0, 1, 1, 0)));
        Assert.Equal(DispersionWarnings.None, Warn(Binomial(1, 0, 1, 1, 0), Dispersion.Fixed(1)));

        // One row in five can have a small count without a warning, but not two.
        var x = new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 0, 0, 0, 0]).Build();
        Assert.Equal(DispersionWarnings.None, Warn(Poisson(x, 2, 30, 38, 33, 41)));
        x = new DesignMatrixBuilder().Intercept().Continuous("x", [1d, 1, 0, 0, 0]).Build();
        Assert.Equal(DispersionWarnings.SmallExpectedCounts, Warn(Poisson(x, 2, 3, 38, 33, 41)));

        // A row without observations does not matter, and continuous data are not counts.
        var weights = ObservationWeights.Frequency([1, 1, 1, 0]);
        Assert.Equal(DispersionWarnings.SingleTrials | DispersionWarnings.SmallExpectedCounts,
            Warn(GlmSpec.Create(Mean(4), Response.Binomial([0, 1, 1, 10], [1, 1, 1, 30]), MeanLink.Logit, VarianceLaw.Binomial, weights: weights)));
        Assert.Equal(DispersionWarnings.None, Warn(GlmSpec.Gamma(Mean(4), Response.Gaussian([0.1, 0.2, 0.3, 0.4]), MeanLink.Log)));
    }

    [Fact]
    public void AnIntervalOfMeansFollowsTheLink()
    {
        double[] x = [1, 2, 3, 4, 5, 6, 7, 8];
        double[] y = [9.5, 4, 3.5, 2.75, 2.5, 1.5, 1.75, 1.25];
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var reciprocal = MeanLink.Custom("reciprocal", mean => 1 / mean, eta => eta > 0 ? 1 / eta : double.NaN, eta => -1 / (eta * eta));

        // The custom link falls where the other one rises, so the ends change places.
        var rising = Fit(GlmSpec.Gamma(design, Response.Gaussian(y), MeanLink.NegativeReciprocal));
        var falling = Fit(GlmSpec.Gamma(design, Response.Gaussian(y), reciprocal));
        foreach (var method in new[] { Dispersion.Pearson, Dispersion.Fixed(0.001) })
        {
            Same(rising.WithDispersion(method).GetConfidenceIntervals(design), falling.WithDispersion(method).GetConfidenceIntervals(design));
        }

        // A predictor of zero has an infinite mean. Beyond it the interval has no upper end.
        foreach (var fit in new[] { rising, falling })
        {
            var wide = fit.WithDispersion(Dispersion.Fixed(100)).GetConfidenceIntervals(design)[^1];
            Assert.Equal(double.PositiveInfinity, wide.Upper);
            Assert.InRange(wide.Lower, 0, wide.Mean);
        }

        var identity = Fit(GlmSpec.Gamma(design, Response.Gaussian(y), MeanLink.Log)).WithDispersion(Dispersion.Pearson);
        var rows = design.Schema.Transform(new DataFrame([Series.Create([2, double.NaN], name: "x")]));
        var intervals = identity.GetConfidenceIntervals(rows);
        Assert.True(intervals[0].Lower < intervals[0].Mean && intervals[0].Mean < intervals[0].Upper);
        Assert.True(double.IsNaN(intervals[1].Mean) && double.IsNaN(intervals[1].Lower) && double.IsNaN(intervals[1].Upper));

        // The level is that of the interval of the predictor.
        var estimate = identity.Estimate(Contrast.Linear(identity.Fit.Schema, [1, 2]))[0];
        var (low, high) = estimate.GetConfidenceInterval(0.8);
        var narrow = identity.GetConfidenceIntervals(rows, level: 0.8)[0];
        Near([Math.Exp(low), Math.Exp(high)], [narrow.Lower, narrow.Upper]);
        Assert.Throws<ArgumentOutOfRangeException>("level", () => identity.GetConfidenceIntervals(rows, level: 1));
        Assert.Throws<ArgumentNullException>("rows", () => identity.GetConfidenceIntervals(null!));
        Assert.Throws<ArgumentException>("rows", () => identity.GetConfidenceIntervals(Design()));
    }

    [Fact]
    public void OnlyAGaussianModelPredictsNewObservations()
    {
        var weights = ObservationWeights.Precision([1, 0.5, 2, 1, 4, 0.25, 3, 1.5]);
        var spec = Gaussian(Design(), weights);
        var scaled = Fit(spec).WithDispersion(Dispersion.Pearson);
        var means = scaled.GetConfidenceIntervals(spec.Design);
        foreach (var precision in new[] { 1, 4, 1e12 })
        {
            var single = scaled.GetPredictionIntervals(spec.Design, precision: precision);
            var critical = new Distributions.StudentTDistribution(5).UpperQuantile(0.025);
            for (var i = 0; i < single.Length; i++)
            {
                // The two variances add up.
                var error = (means[i].Upper - means[i].Mean) / critical;
                var total = Math.Sqrt(error * error + scaled.Dispersion / precision);
                Near(means[i].Mean + critical * total, single[i].Upper);
                Near(means[i].Mean - critical * total, single[i].Lower);
            }
        }

        Assert.Throws<ArgumentOutOfRangeException>("precision", () => scaled.GetPredictionIntervals(spec.Design, precision: 0));
        Assert.Throws<ArgumentOutOfRangeException>("precision", () => scaled.GetPredictionIntervals(spec.Design, precision: double.NaN));
        foreach (var other in new[]
        {
            Poisson(Design(), s_counts),
            GlmSpec.Gamma(Design(), Response.Gaussian(s_y), MeanLink.Log),
            GlmSpec.Quasi(Design(), Response.Gaussian(s_y), MeanLink.Identity, VarianceLaw.Constant),
        })
        {
            var inference = Fit(other).WithDispersion(Dispersion.Pearson);
            Assert.Throws<InvalidOperationException>(() => inference.GetPredictionIntervals(other.Design));
        }
    }

    [Fact]
    public void MistakesInAHypothesisThrow()
    {
        var spec = Poisson(Design(), s_counts);
        foreach (var scaled in new[]
        {
            Fit(spec).WithDispersion(Dispersion.Pearson),
            Fit(Gaussian(spec.Design)).WithDispersion(Dispersion.Pearson),
            Fit(Gaussian(spec.Design)).WithDispersion(Dispersion.Fixed(2)),
        })
        {
            var column = Contrast.ForColumn(scaled.Fit.Schema.Columns[1]);
            var foreign = Contrast.ForColumn(Mean(3).Schema.Columns[0]);
            Assert.Throws<ArgumentNullException>("contrast", () => scaled.Estimate(null!));
            Assert.Throws<ArgumentNullException>("hypothesis", () => scaled.WaldTest(null!));
            Assert.Throws<ArgumentException>("contrast", () => scaled.Estimate(foreign));
            Assert.Throws<ArgumentException>("hypothesis", () => scaled.WaldTest(foreign.EqualTo()));
            Assert.Throws<ArgumentException>("hypothesis", () => scaled.WaldTest(Contrast.Stack(column, column).EqualTo()));
            Assert.Throws<ArgumentException>("hypothesis", () => scaled.WaldTest(Contrast.Stack(column, column, column, column).EqualTo()));
            Assert.Throws<ArgumentOutOfRangeException>("index", () => scaled.GetCoefficientTest(3));
            Assert.Throws<ArgumentOutOfRangeException>("index", () => scaled.GetCoefficientTest(-1));
        }
    }

    [Fact]
    public void AFrequencyIsTheSameAsRepeatedRows()
    {
        int[] frequencies = [1, 2, 0, 3, 1, 1, 2, 2];
        int[] each = [.. Enumerable.Range(0, 8).SelectMany(i => Enumerable.Repeat(i, frequencies[i]))];
        var weighted = GlmSpec.Create(Design(), Response.Poisson(s_counts), MeanLink.Log, VarianceLaw.Poisson,
            weights: ObservationWeights.Frequency(frequencies));
        var repeated = GlmSpec.From(new RegressionSpec(Design(), Response.Poisson(s_counts), Link.Log).SelectRows(each));
        foreach (var method in new[] { Dispersion.Pearson, Dispersion.Deviance, Dispersion.Fixed(3) })
        {
            var (first, second) = (Fit(weighted).WithDispersion(method), Fit(repeated).WithDispersion(method));
            Near(second.Dispersion, first.Dispersion);
            Near(second.Covariance, first.Covariance);
            Near(second.ScaledPearson, first.ScaledPearson);
            Same(second.GetCoefficientTest(2), first.GetCoefficientTest(2));
            var expected = second.Compare(Fit(repeated.Without(repeated.Design.Schema.Term("x"))));
            var actual = first.Compare(Fit(weighted.Without(weighted.Design.Schema.Term("x"))));
            Near([expected.Statistic, expected.PValue], [actual.Statistic, actual.PValue]);
        }
    }

    [Fact]
    public void MoreDegreesOfFreedomThanAnIntegerHoldsGiveANormalReference()
    {
        var weights = ObservationWeights.Frequency([1_500_000_000, 2_000_000_000]);
        var spec = GlmSpec.Create(Mean(2), Response.Gaussian([1d, 2]), MeanLink.Identity, VarianceLaw.Constant, weights: weights);
        var scaled = Fit(spec).WithDispersion(Dispersion.Pearson);
        Assert.Equal(3_499_999_999, scaled.Fit.DegreesOfFreedom);
        Assert.Null(scaled.DegreesOfFreedom);
        Assert.Null(scaled.GetCoefficientTest(0).DegreesOfFreedom);

        // The variance of a mixture of 1 and 2 is the product of the two parts, 3/7 and 4/7.
        Near(12d / 49, scaled.Dispersion);
        Near(Math.Sqrt(12d / 49 / 3.5e9), scaled.GetCoefficientTest(0).StandardError);
    }
}
