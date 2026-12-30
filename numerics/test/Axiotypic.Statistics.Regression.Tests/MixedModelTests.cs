// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
using static Axiotypic.Statistics.Regression.GeneralizedLinearMixedModel;

namespace Axiotypic.Statistics.Regression;

public sealed partial class MixedModelTests
{
    private static readonly MixedModelFactorization[] s_factorizations =
        [MixedModelFactorization.Dense, MixedModelFactorization.Sparse];

    [Theory]
    [InlineData(MixedModelMethod.Automatic, 19.0 / 3, 5.0 / 3)]
    [InlineData(MixedModelMethod.MaximumLikelihood, 14.0 / 3, 1.25)]
    public void BalancedRandomInterceptMatchesAnalysisOfVariance(MixedModelMethod method, double variance, double uncertainty)
    {
        // Within-group mean square 1, between-group mean square 20. The unused level contributes no information.
        var school = GroupIndex.Create(Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4], name: "school"), [3, 2, 1, 4, 5]);
        var design = new DesignMatrixBuilder(12).Intercept().Build();
        var response = Response.Gaussian([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8]);
        var spec = new RegressionSpec(design, response, Link.Identity).WithVarying(school, design);
        var fit = Fit(spec, method, tolerance: 1e-9).GetFitOrThrow();

        Success(fit);
        Assert.Same(spec, fit.Specification);
        Assert.Same(design.Schema, fit.Coefficients.Schema);
        Assert.Equal(4, fit.Coefficients[0], 9);
        Assert.Equal(1, fit.Dispersion, 8);
        Assert.Equal(uncertainty, fit.Covariance[0, 0], 8);
        // The balanced group mean has G-1 effective df for REML, G for ML.
        var test = fit.GetCoefficientTest(0);
        Assert.Equal(method == MixedModelMethod.Automatic ? 3 : 4, test.DegreesOfFreedom, 6);
        if (method == MixedModelMethod.Automatic)
        {
            var adjusted = fit.KenwardRoger.GetCoefficientTest(0);
            Assert.Equal(3, adjusted.DegreesOfFreedom, 8);
            Assert.Equal(Math.Sqrt(uncertainty), adjusted.StandardError, 8);
        }

        Assert.Equal(Math.Sqrt(uncertainty), test.StandardError, 8);
        var block = Assert.Single(fit.Varying);
        Assert.Equal(variance, block.Covariance[0, 0], 7);
        var shrinkage = variance / (variance + 1.0 / 3);
        Assert.Equal(-3 * shrinkage, block.Modes[2, 0], 8);
        Assert.Equal(0, block.Modes[4, 0]);

        // A school's mean has the variance 1/3 around its level. Nothing is known about the unused one.
        var known = block.Covariance[0, 0] * (fit.Dispersion / 3) / (block.Covariance[0, 0] + fit.Dispersion / 3);
        Assert.Equal(1, block.ModeErrors[2, 0] / Math.Sqrt(known), 1e-10);
        Assert.Equal(Math.Sqrt(variance / 3 / (variance + 1.0 / 3)), block.ModeErrors[2, 0], 1e-8);
        Assert.Equal(Math.Sqrt(block.Covariance[0, 0]), block.ModeErrors[4, 0]);
        Assert.Equal(-fit.FittedValues[0], fit.Residuals[0]);
        var rows = spec.SelectRows([9, 1, 0]).Design;
        var local = block.ForRows(rows, school.Map([4, 1, 5]));
        Assert.Equal<double>([4, 4, 4], fit.PredictPopulationMean(rows).Select(x => Math.Round(x, 10)));
        var prediction = fit.PredictMean(rows, [local]);
        Assert.Equal(4 + 3 * shrinkage, prediction[0], 8);
        Assert.Equal(fit.FittedValues[1], prediction[1]);
        Assert.Equal(4, prediction[2], 8);
        Assert.Throws<ArgumentException>(() => fit.PredictMean(rows, []));
        Assert.Throws<ArgumentException>(() => block.ForRows(rows, school));
        Assert.Throws<ArgumentException>(() => block.ForRows(rows, Groups([4, 1, 5])));
        Assert.Throws<ArgumentException>(() => fit.PredictMean(design, [local]));
    }

    // ReferenceValues/mixed_models.R supplies independent lmer and glmer solutions.
    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, Covariance.Unstructured, "correlatedReml")]
    [InlineData(MixedModelMethod.MaximumLikelihood, Covariance.Diagonal, "uncorrelatedMl")]
    public void GaussianSlopesMatchLmer(MixedModelMethod method, Covariance structure, string name)
    {
        var reference = ModelReference.Mixed(name);
        var spec = Schools(Family.Gaussian, structure);
        foreach (var factorization in s_factorizations)
        {
            var fit = Fit(spec, method, factorization: factorization).GetFitOrThrow();
            Success(fit);
            Assert.False(fit.IsSingular);
            reference.Check("logLikelihood", fit.LogLikelihood, 5e-9);
            reference.Check("dispersion", fit.Dispersion, 5e-7);
            reference.CheckVector("coefficients", fit.Coefficients.AsReadOnlySpan(), 5e-9);
            reference.CheckMatrix("covariance", fit.Covariance, 5e-7);
            var effects = fit.Varying[0];
            reference.CheckMatrix("groupCovariance", effects.Covariance, 5e-7);
            reference.CheckVector("firstGroupEffects", [effects.Modes[0, 0], effects.Modes[0, 1]], 5e-7);
            reference.CheckVector("firstGroupErrors", [effects.ModeErrors[0, 0], effects.ModeErrors[0, 1]], 5e-7);
            reference.Check("firstFittedValue", fit.FittedValues[0], 5e-7);
            Assert.Throws<ArgumentException>(() => fit.PredictPopulationMean(spec.Design));
            var other = spec.SelectRows([1, 0]);
            var local = effects.ForRows(other.Varying[0].Design, other.Varying[0].Groups);
            var predictions = fit.PredictMean(other.Design, [local], other.Offset);
            Assert.Equal(fit.FittedValues[0], predictions[1]);
            var swapped = spec.SelectRows([0, 1]);
            Assert.Throws<ArgumentException>(() => fit.PredictMean(swapped.Design, [local], swapped.Offset));
        }
    }

    [Theory]
    [InlineData(1e-5)]
    [InlineData(1e-9)]
    [InlineData(1e5)]
    public void SmallAndLargeSlopeUnitsRecoverTheCorrelatedMlFit(double scale)
    {
        // ReferenceValues/mixed_models.R fits the same model in the original units.
        var reference = ModelReference.Mixed("correlatedMl");
        double[] units = [1, scale];
        var spec = Schools(Family.Gaussian, predictorScale: scale);
        var fit = Fit(spec, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
        Success(fit);
        reference.Check("logLikelihood", fit.LogLikelihood, 5e-9);
        Assert.False(fit.IsSingular);
        reference.Check("dispersion", fit.Dispersion, 5e-8);
        reference.CheckVector("coefficients", [fit.Coefficients[0], fit.Coefficients[1] * scale], 5e-9);
        reference.CheckMatrix("covariance", fit.Covariance, 5e-8, units);
        var effects = fit.Varying[0];
        reference.CheckMatrix("groupCovariance", effects.Covariance, 5e-7, units);
        reference.CheckVector("firstGroupEffects", [effects.Modes[0, 0], effects.Modes[0, 1] * scale], 5e-7);
        reference.CheckVector("firstGroupErrors", [effects.ModeErrors[0, 0], effects.ModeErrors[0, 1] * scale], 5e-7);
        reference.Check("firstFittedValue", fit.FittedValues[0], 5e-7);
        // Every school has the same design, so the slope is the mean of 16 independent school slopes. That gives
        // exactly 16 degrees of freedom for maximum likelihood.
        Assert.Equal(16, fit.GetCoefficientTest(1).DegreesOfFreedom, 4);
    }

    [Theory]
    [InlineData(Family.Gaussian, true)]
    [InlineData(Family.Binomial, true)]
    [InlineData(Family.Poisson, true)]
    [InlineData(Family.Binomial, false)]
    [InlineData(Family.Poisson, false)]
    public void PredictorUnitsPreserveMixedFits(Family family, bool varyingSlope)
    {
        const double scale = 1e-9;
        var original = Fit(Schools(family, varyingSlope: varyingSlope)).GetFitOrThrow();
        var scaled = Fit(Schools(family, predictorScale: scale, varyingSlope: varyingSlope)).GetFitOrThrow();
        Success(original);
        Success(scaled);
        // REML includes the log determinant of the population design factor.
        var adjustment = family == Family.Gaussian ? Math.Log(scale) : 0;
        Assert.InRange(Math.Abs(original.LogLikelihood - (scaled.LogLikelihood + adjustment)), 0, 1e-8);
        Assert.InRange(Math.Abs(original.Coefficients[1] - scaled.Coefficients[1] * scale), 0, 1e-6);
        Assert.Equal(original.IsSingular, scaled.IsSingular);
        for (var i = 0; i < original.ObservationCount; i++)
        {
            Assert.InRange(Math.Abs(original.FittedValues[i] - scaled.FittedValues[i]), 0, 1e-6);
        }

        if (varyingSlope)
        {
            var a = original.Varying[0].Covariance;
            var b = scaled.Varying[0].Covariance;
            Assert.InRange(Math.Abs(a[1, 1] - b[1, 1] * scale * scale), 0, 1e-6);
            Assert.InRange(Math.Abs(a[1, 0] - b[1, 0] * scale), 0, 1e-6);
        }
    }

    [Theory]
    [InlineData(Family.Binomial, "binomial")]
    [InlineData(Family.Poisson, "poisson")]
    public void LaplaceSlopesMatchGlmer(Family family, string name)
    {
        // glmer uses a separate derivative-free search and inner convergence test.
        const double Tolerance = 2e-5;
        var reference = ModelReference.Mixed(name);
        var spec = Schools(family);
        foreach (var factorization in s_factorizations)
        {
            var fit = Fit(spec, factorization: factorization).GetFitOrThrow();
            Success(fit);
            Assert.Equal(MixedModelMethod.Laplace, fit.Method);
            Assert.Equal(1, fit.Dispersion);
            reference.Check("dispersion", fit.Dispersion, Tolerance);
            reference.Check("logLikelihood", fit.LogLikelihood, 5e-7);
            reference.CheckVector("coefficients", fit.Coefficients.AsReadOnlySpan(), Tolerance);
            MixedCovarianceTests.CheckBothFormulas(reference, fit, Tolerance);
            var effects = fit.Varying[0];
            reference.CheckMatrix("groupCovariance", effects.Covariance, Tolerance);
            reference.CheckVector("firstGroupEffects", [effects.Modes[0, 0], effects.Modes[0, 1]], Tolerance);
            reference.CheckVector("firstGroupErrors", [effects.ModeErrors[0, 0], effects.ModeErrors[0, 1]], Tolerance);
            reference.Check("firstFittedValue", fit.FittedValues[0], Tolerance);
            var observed = spec.Response is BinomialResponse counts
                ? counts.Successes[0] / 20.0 : ((PoissonResponse)spec.Response).Counts[0];
            Assert.Equal(observed - fit.FittedValues[0], fit.Residuals[0]);
        }

        Assert.Throws<ArgumentException>(() => Fit(spec, MixedModelMethod.MaximumLikelihood).GetFitOrThrow());
    }

    [Fact]
    public void ZeroVarianceBoundaryIsAUsableSingularFit()
    {
        var design = new DesignMatrixBuilder(9).Intercept().Build();
        var groups = Groups([1, 1, 1, 2, 2, 2, 3, 3, 3]);
        var y = Response.Gaussian([1d, 2, 3, 2, 3, 1, 3, 2, 1]);
        var fit = Fit(new RegressionSpec(design, y, Link.Identity).WithVarying(groups, design)).GetFitOrThrow();
        Success(fit);
        Assert.Equal(MixedModelMethod.RestrictedMaximumLikelihood, fit.Method);
        Assert.True(fit.IsSingular);
        Assert.Throws<InvalidOperationException>(() => fit.GetCoefficientTest(0));
        // The mean of three equal groups has two degrees of freedom, whatever the variances are. A t distribution with two has
        // the two-sided probability 1 - t / sqrt(2 + t²).
        var test = fit.KenwardRoger.GetCoefficientTest(0);
        Assert.True(test.IsFitSingular);
        Assert.Equal(2, test.DegreesOfFreedom, 10);
        Assert.Equal(Math.Sqrt(0.75 / 9), test.StandardError, 10);
        Assert.Equal(1 - Math.Sqrt(48.0 / 50), test.PValue, 10);
        Assert.Equal(0, fit.Varying[0].Covariance[0, 0], 10);
        Assert.Equal(0.75, fit.Dispersion, 10);
        Assert.Equal(2, fit.FittedValues[0], 10);
    }

    [Fact]
    public void CrossedInterceptsMatchBalancedTwoWayMeanSquares()
    {
        // Four schools crossed with three readers and two residuals (+/-1) in every cell.
        // Residual SS = 24 on 18 df, school MS = 40, reader MS = 32.
        var rows = Enumerable.Range(0, 24).ToArray();
        var school = Groups(rows.Select(i => i / 6).ToArray());
        var reader = GroupIndex.Create(Series.Create(rows.Select(i => i / 2 % 3).ToArray(), name: "reader"), [0, 1, 2]);
        var y = rows.Select(i => 10.0 + (2 * (i / 6) - 3) + (2 * (i / 2 % 3) - 2) + (2 * (i % 2) - 1)).ToArray();
        var design = new DesignMatrixBuilder(24).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(school, design).WithVarying(reader, design);
        var fit = Fit(spec, tolerance: 1e-8).GetFitOrThrow();
        Success(fit);
        Assert.Equal(10, fit.Coefficients[0], 8);
        Assert.Equal(4.0 / 3, fit.Dispersion, 7);
        Assert.Equal((40 - 4.0 / 3) / 6, fit.Varying[0].Covariance[0, 0], 6);
        Assert.Equal((32 - 4.0 / 3) / 8, fit.Varying[1].Covariance[0, 0], 6);
        // The variance of the mean is (40 + 32 - 4/3) / 24. Match its moments from the three mean squares.
        var spread = 40 + 32 - 4.0 / 3;
        var degrees = spread * spread / (40 * 40 / 3.0 + 32 * 32 / 2.0 + 16 / 9.0 / 18);
        Assert.Equal(degrees, fit.GetCoefficientTest(0).DegreesOfFreedom, 6);
        var first = fit.Varying[0].ForRows(design, school);
        var second = fit.Varying[1].ForRows(design, reader);
        Assert.Equal(fit.FittedValues.ToArray(), fit.PredictMean(design, [first, second]));
        Assert.Throws<ArgumentException>(() => fit.PredictMean(design, [second, first]));
    }

    [Fact]
    public void SeparatedMissingAndRankDeficientInputsGiveTheReason()
    {
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var groups = Groups([1, 1, 2, 2]);
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 5, 7]), Link.Identity);
        var missing = new DesignMatrixBuilder().Continuous<double>("x", [1, double.NaN, 2, 3]).Build();
        var deficient = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [1, 1, 1, 1]).Build();
        Assert.IsType<MissingData>(Fit(spec.WithVarying(groups, missing)).Value);
        Assert.IsType<RankDeficient>(Fit(spec.WithVarying(groups, deficient)).Value);
        var aliased = new RegressionSpec(deficient, spec.Response, Link.Identity).WithVarying(groups, design);
        Assert.IsType<RankDeficient>(Fit(aliased).Value);

        var separated = new RegressionSpec(design, Response.Bernoulli([1, 1, 1, 1]), Link.Logit);
        Assert.IsType<Separated>(Fit(separated.WithVarying(groups, design)).Value);
        var limited = Assert.IsType<NotConverged>(Fit(Schools(Family.Poisson), maxIterations: 1).Value);
        Assert.Equal(1, limited.Iterations);
        Assert.True(limited.ProjectedGradientNorm > 0);
    }

    [Fact]
    public void RejectsInvalidMethodsSettingsAndUninformativeGroups()
    {
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 3, 4]), Link.Identity);
        Assert.Throws<ArgumentException>(() => Fit(spec).GetFitOrThrow());
        Assert.Throws<ArgumentException>(() => Fit(spec.WithVarying(Groups([1, 1, 1, 1]), design)).GetFitOrThrow());
        Assert.Throws<ArgumentException>(() => Fit(spec.WithVarying(Groups([1, 2, 3, 4]), design)).GetFitOrThrow());
        var mixed = spec.WithVarying(Groups([1, 1, 2, 2]), design);
        Assert.Throws<ArgumentException>(() => Fit(mixed, MixedModelMethod.Laplace).GetFitOrThrow());
        Assert.Throws<ArgumentException>(() => Fit(mixed, (MixedModelMethod)100).GetFitOrThrow());
        Assert.Throws<ArgumentOutOfRangeException>(() => Fit(mixed, maxIterations: 0).GetFitOrThrow());
        Assert.Throws<ArgumentOutOfRangeException>(() => Fit(mixed, tolerance: double.NaN).GetFitOrThrow());
    }

    [Fact]
    public void FormulaOmitsUnusedLevelsFromSolveAndRestoresDeclaredOrder()
    {
        var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
        var keys = new CategorySet<int>(Enumerable.Range(1, 50000).ToArray());
        var school = Series.Create([4, 4, 4, 100, 100, 100, 3, 3, 3, 50000, 50000, 50000], name: "school", categories: keys);
        var spec = Gaussian(score).On(Intercept + Varying(Intercept, school));
        var fit = Fit(spec, tolerance: 1e-9).GetFitOrThrow();
        Success(fit);
        var effects = fit.Varying[0];
        Assert.Equal(50000, effects.Block.Groups.Count);
        Assert.Equal(0, effects.Modes[0, 0]);
        Assert.Equal(-2.85, effects.Modes[3, 0], 8);
        Assert.Equal(2.85, effects.Modes[49999, 0], 8);
        Assert.Equal(1.15, fit.FittedValues[0], 8);
    }

    [Fact]
    public void BernoulliAndGroupedBinomialHaveTheSameModeAndDifferentMassConstants()
    {
        int[] successes = [1, 2, 3, 7, 8, 9];
        var grouped = new DesignMatrixBuilder(6).Intercept().Build();
        var groupSpec = new RegressionSpec(grouped, Response.Binomial(successes, 10), Link.Logit)
            .WithVarying(Groups([1, 2, 3, 4, 5, 6]), grouped);
        var individual = new DesignMatrixBuilder(60).Intercept().Build();
        var rows = Enumerable.Range(0, 60).ToArray();
        var outcomes = rows.Select(i => i % 10 < successes[i / 10] ? 1 : 0).ToArray();
        var binarySpec = new RegressionSpec(individual, Response.Bernoulli(outcomes), Link.Logit)
            .WithVarying(Groups(rows.Select(i => i / 10 + 1).ToArray()), individual);
        var a = Fit(groupSpec).GetFitOrThrow();
        var b = Fit(binarySpec).GetFitOrThrow();
        Success(a);
        Success(b);
        Assert.False(a.IsSingular);
        Assert.Equal(2 * Math.Log(10 * 45 * 120), a.LogLikelihood - b.LogLikelihood, 9);
        Assert.Equal(a.Varying[0].Covariance[0, 0], b.Varying[0].Covariance[0, 0], 8);
        for (var i = 0; i < rows.Length; i++)
        {
            Assert.Equal(a.FittedValues[i / 10], b.FittedValues[i], 9);
        }
    }

    // The maximum of the Laplace likelihood, from mpmath with 40 significant digits. Copies of every group do not
    // move it.
    [Theory]
    [InlineData(Family.Binomial, 1000, 1, new[] { 500, 724, 202, 674, 567, 237, 783, 385, 370, 788 },
        0.10136568761689276, 0.85136379558175544)]
    [InlineData(Family.Poisson, 1000, 1, new[] { 500, 724, 202, 674, 567, 237, 783, 385, 370, 788 },
        -0.74348794897572067, 0.21249715266779853)]
    [InlineData(Family.Poisson, 5, 100, new[] { 0, 0, 1, 1, 2, 3, 5, 5, 5, 5 },
        -0.74403270186714052, 0.26552654989207197)]
    public void RoundingOverManyRowsDoesNotPreventACountFit(Family family, int rows, int copies, int[] events,
        double intercept, double variance)
    {
        ArgumentNullException.ThrowIfNull(events);
        var n = events.Length * copies * rows;
        var groups = Enumerable.Range(0, n).Select(i => i / rows).ToArray();
        var outcomes = groups.Select((g, i) => i % rows < events[g % events.Length] ? 1 : 0).ToArray();
        var design = new DesignMatrixBuilder(n).Intercept().Build();
        var spec = (family == Family.Binomial
            ? new RegressionSpec(design, Response.Bernoulli(outcomes), Link.Logit)
            : new RegressionSpec(design, Response.Poisson(outcomes), Link.Log)).WithVarying(Groups(groups), design);
        var fit = Fit(spec).GetFitOrThrow();

        Success(fit);
        Assert.Equal(intercept, fit.Coefficients[0], 1e-6);
        Assert.Equal(variance, fit.Varying[0].Covariance[0, 0], 1e-6);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void RoundingOverManyGroupsDoesNotLengthenTheSearch()
    {
        const int n = 50_000;
        int[] events = [0, 0, 1, 1, 2, 3, 5, 5, 5, 5];
        var groups = Enumerable.Range(0, n).ToArray();
        var design = new DesignMatrixBuilder(n).Intercept().Build();
        var response = Response.Binomial(groups.Select(g => events[g % events.Length]).ToArray(), 5);
        var spec = new RegressionSpec(design, response, Link.Logit).WithVarying(Groups(groups), design);
        // The same fit with 1,000 groups needs 85 trials. Stop a search that loses its way, because it can take
        // minutes.
        var trials = 0;
        var solver = new MixedModelSolver(spec, MixedModelMethod.Laplace, 1, MixedModelFactorization.Automatic,
            new FitCancellation(default, trial =>
            {
                trials += trial == FitTrial.Mode ? 1 : 0;
                Assert.InRange(trials, 0, 300);
            }));
        // Start from the log odds of the mean, as the public method does.
        var fit = solver.Fit(design.Schema.BindCoefficients([Math.Log(27.0 / 23)]), 300, 1e-6).GetFitOrThrow();

        Success(fit);
        // The maximum of the Laplace likelihood, from mpmath with 40 significant digits.
        Assert.Equal(0.66592176885812344, fit.Coefficients[0], 1e-6);
        Assert.Equal(11.225380702868904, fit.Varying[0].Covariance[0, 0], 1e-6);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(100.0)]
    [InlineData(10000.0)]
    [InlineData(1e-8)]
    public void LocalUnitsDoNotHideAnInteriorVarianceMaximum(double scale)
    {
        // Within-group MS 1 and between-group MS 1.3 give a REML group variance of 0.1.
        var rows = Enumerable.Range(0, 12).ToArray();
        var groups = Groups(rows.Select(i => i / 3).ToArray());
        var y = rows.Select(i => (2 * (i / 3) - 3) * Math.Sqrt(1.3 / 20) + (i % 3 - 1)).ToArray();
        var population = new DesignMatrixBuilder(12).Intercept().Build();
        var local = new DesignMatrixBuilder().Continuous("x", Enumerable.Repeat(scale, 12).ToArray()).Build();
        var spec = new RegressionSpec(population, Response.Gaussian(y), Link.Identity).WithVarying(groups, local);
        var fit = Fit(spec).GetFitOrThrow();

        Success(fit);
        Assert.False(fit.IsSingular);
        Assert.Equal(1, fit.Dispersion, 6);
        Assert.Equal(0.1, fit.Varying[0].Covariance[0, 0] * scale * scale, 6);
        // The variance of the population mean is the between-group MS divided by n.
        var test = fit.GetCoefficientTest(0);
        Assert.Equal(Math.Sqrt(1.3 / 12), test.StandardError, 6);
        Assert.Equal(3, test.DegreesOfFreedom, 5);
    }

    [Fact]
    public void GroupVarianceMustBeRepresentableAfterApplyingTheResidualScale()
    {
        // Both relative factors overflow if squared directly. With the smaller
        // response units the actual group variance still fits in a double.
        const double x = 1e-160;
        var groups = Groups([1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4]);
        var population = new DesignMatrixBuilder(12).Intercept().Build();
        var local = new DesignMatrixBuilder().Continuous("x", Enumerable.Repeat(x, 12).ToArray()).Build();
        double[] scores = [0, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8];
        var spec = new RegressionSpec(population, Response.Gaussian(scores), Link.Identity).WithVarying(groups, local);
        Assert.IsType<NotConverged>(Fit(spec).Value);

        const double scale = 1e-10;
        var fit = Fit(spec.WithResponse(Response.Gaussian(scores.Select(y => y * scale).ToArray()))).GetFitOrThrow();
        Success(fit);
        var variance = fit.Varying[0].Covariance[0, 0];
        Assert.Equal(19.0 / 3, variance * (x / scale) * (x / scale), 6);
    }

    [Fact]
    public void LargePoissonCountsConvergeAtThePrecisionOfThePredictor()
    {
        int[] counts = [500_000_000, 1_000_000_000, 1_500_000_000, 2_000_000_000];
        var rows = Enumerable.Range(0, 12).ToArray();
        var groups = Groups(rows.Select(i => i / 3).ToArray());
        var design = new DesignMatrixBuilder(12).Intercept().Build();
        var y = Response.Poisson(rows.Select(i => counts[i / 3]).ToArray());
        var spec = new RegressionSpec(design, y, Link.Log).WithVarying(groups, design);
        var fit = Fit(spec).GetFitOrThrow();

        Success(fit);
        // With this much information in each group the marginal estimates approach
        // the population mean and variance of the four observed log rates.
        var logs = counts.Select(x => Math.Log(x)).ToArray();
        var mean = logs.Average();
        var variance = logs.Average(x => (x - mean) * (x - mean));
        Assert.InRange(fit.Coefficients[0], mean - 1e-6, mean + 1e-6);
        Assert.InRange(fit.Varying[0].Covariance[0, 0], variance - 1e-6, variance + 1e-6);
        Assert.True(double.IsFinite(fit.LogLikelihood));
        foreach (var i in rows)
        {
            Assert.InRange(fit.FittedValues[i] / counts[i / 3], 1 - 1e-8, 1 + 1e-8);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpposingOverflowingSlopesAreDistinctFromMissingPredictionInputs(bool varyingSlopes)
    {
        var rows = Enumerable.Range(0, 16).ToArray();
        var groups = Groups(rows.Select(i => i / 4).ToArray());
        var x = rows.Select(i => i % 4 < 2 ? 1.0 : -1.0).ToArray();
        var z = rows.Select(i => i % 2 == 0 ? 1.0 : -1.0).ToArray();
        double[] effects = [3, -3, 4, -4];
        var y = rows.Select(i =>
        {
            var group = effects[i / 4];
            var mean = varyingSlopes ? group * (x[i] - z[i]) : group + 3 * (x[i] - z[i]);
            return mean + 0.5 * x[i] * z[i];
        }).ToArray();
        var slopes = new DesignMatrixBuilder().Continuous("x", x).Continuous("z", z).Build();
        var intercept = new DesignMatrixBuilder(16).Intercept().Build();
        var local = varyingSlopes ? slopes : intercept;
        var design = varyingSlopes ? intercept : slopes;
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity, Offset.Fixed(new double[16]))
            .WithVarying(groups, local, Covariance.Diagonal);
        var fit = Fit(spec).GetFitOrThrow();
        Success(fit);
        var block = fit.Varying[0];
        var a = varyingSlopes ? block.Modes[0, 0] : fit.Coefficients[0];
        var b = varyingSlopes ? block.Modes[0, 1] : fit.Coefficients[1];
        Assert.True(a > 1 && b < -1);

        double Predict(double first, double second, double shift)
        {
            ReadOnlyDataFrame frame = [ReadOnlySeries.Create([first], name: "x"), ReadOnlySeries.Create([second], name: "z")];
            var predictors = slopes.Schema.Transform(frame);
            var offset = Offset.Fixed([shift]);
            if (!varyingSlopes)
            {
                return fit.PredictPopulationMean(predictors, offset)[0];
            }

            var mapped = block.ForRows(predictors, groups.Map([0]));
            return fit.PredictMean(design.Schema.Transform(1), [mapped], offset)[0];
        }

        Assert.True(double.IsNaN(Predict(double.NaN, 1, 0)));
        Assert.True(double.IsNaN(Predict(1, 1, double.NaN)));
        Assert.Throws<OverflowException>(() => Predict(double.MaxValue, double.MaxValue, 0));
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, Covariance.Unstructured, "satterthwaiteCorrelatedReml")]
    [InlineData(MixedModelMethod.MaximumLikelihood, Covariance.Diagonal, "satterthwaiteUncorrelatedMl")]
    public void UnbalancedSlopesMatchLmerTest(MixedModelMethod method, Covariance structure, string name)
    {
        // ReferenceValues/mixed_models.R uses an independent numerical Hessian in unprofiled coordinates.
        const double Tolerance = 2e-6;
        const double DegreesTolerance = 0.0002;
        var reference = ModelReference.Mixed(name);
        var fit = Fit(UnbalancedSchools(structure), method).GetFitOrThrow();
        Success(fit);
        var atAge = Contrast.Linear(fit.Schema, [1, 0.7]);
        var hypothesis = atAge.EqualTo([3]);
        var test = fit.TTest(hypothesis);
        reference.Check("single.estimate", test.Estimate, Tolerance);
        reference.Check("single.standardError", test.StandardError, Tolerance);
        reference.Check("single.degreesOfFreedom", test.DegreesOfFreedom, DegreesTolerance);
        reference.Check("single.statistic", test.Statistic, Tolerance);
        reference.Check("single.pValue", test.PValue, Tolerance);
        var interval = test.GetConfidenceInterval();
        reference.Check("single.lower", interval.Lower, Tolerance);
        reference.Check("single.upper", interval.Upper, Tolerance);
        var single = fit.WaldTest(hypothesis);
        Assert.Equal(test.Statistic * test.Statistic, single.Statistic);
        Assert.Equal(test.PValue, single.PValue);
        var both = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[0]), Contrast.ForColumn(fit.Schema.Columns[1]));
        var joint = fit.WaldTest(both.EqualTo([3, 0.3]));
        Assert.Equal(2, joint.NumeratorDegreesOfFreedom);
        reference.Check("joint.degreesOfFreedom", joint.DenominatorDegreesOfFreedom, DegreesTolerance);
        reference.Check("joint.statistic", joint.Statistic, Tolerance);
        reference.Check("joint.pValue", joint.PValue, Tolerance);
        foreach (var scale in new[] { 1e-9, -1e9, 0.1, 10.0 })
        {
            var rescaled = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[0]), Contrast.Linear(fit.Schema, [0, scale]));
            var same = fit.WaldTest(rescaled.EqualTo([3, 0.3 * scale]));
            Assert.Equal(joint.Statistic, same.Statistic, 10);
            Assert.Equal(joint.DenominatorDegreesOfFreedom, same.DenominatorDegreesOfFreedom, 10);
            Assert.Equal(joint.PValue, same.PValue, 10);
        }
        var marginal = fit.Estimate(both);
        Assert.Equal(fit.GetCoefficientTest(1), marginal[1]);
        Assert.Equal(fit.Covariance[0, 1], marginal.Covariance[0, 1], 13);
        reference.Check("slopeDegreesOfFreedom", marginal[1].DegreesOfFreedom, DegreesTolerance);
    }

    [Theory]
    [InlineData(MixedModelMethod.MaximumLikelihood)]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood)]
    public void SmallSampleInferenceRejectsAFlatVarianceProfile(MixedModelMethod method)
    {
        // One signed unit slope per group gives Z Zᵀ = I. Only the sum of variances is estimable.
        var rows = new DesignMatrixBuilder(6).Intercept().Build();
        var local = new DesignMatrixBuilder().Continuous<double>("sign", [-1, 1, -1, 1, -1, 1]).Build();
        var spec = new RegressionSpec(rows, Response.Gaussian([1d, 2, 3, 4, 5, 6]), Link.Identity)
            .WithVarying(Groups([1, 2, 3, 4, 5, 6]), local);
        var fit = Fit(spec, method).GetFitOrThrow();
        Success(fit);
        Assert.False(fit.IsSingular);
        Assert.Throws<InvalidOperationException>(() => fit.GetCoefficientTest(0));
        Assert.Throws<InvalidOperationException>(() => fit.KenwardRoger);
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 0.5)]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 1e-3)]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 1e-5)]
    [InlineData(MixedModelMethod.MaximumLikelihood, 0.5)]
    [InlineData(MixedModelMethod.MaximumLikelihood, 1e-3)]
    [InlineData(MixedModelMethod.MaximumLikelihood, 1e-5)]
    public void DominantGroupVarianceKeepsTheExactDegreesOfFreedom(MixedModelMethod method, double noise)
    {
        // Every group has the same centered design. The population intercept and slope are the means of
        // eight group values, with exactly seven degrees of freedom for REML and eight for ML.
        const int groups = 8;
        var keys = Enumerable.Range(0, 6 * groups).Select(i => i / 6).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("time", keys.Select((_, i) => i % 6 - 2.5).ToArray()).Build();
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var random = new Philox(seed);
            var intercepts = Enumerable.Range(0, groups).Select(_ => 4 * random.NextDouble()).ToArray();
            var slopes = Enumerable.Range(0, groups).Select(_ => 2 * random.NextDouble()).ToArray();
            var y = keys.Select((g, i) => intercepts[g] + slopes[g] * design[i, 1] + noise * (random.NextDouble() - 0.5)).ToArray();
            var fit = Fit(new RegressionSpec(design, Response.Gaussian(y), Link.Identity).WithVarying(Groups(keys), design), method).GetFitOrThrow();
            Success(fit);
            var expected = method == MixedModelMethod.MaximumLikelihood ? groups : groups - 1;
            Assert.Equal(expected, fit.GetCoefficientTest(0).DegreesOfFreedom, 1e-4);
            Assert.Equal(expected, fit.GetCoefficientTest(1).DegreesOfFreedom, 1e-4);
        }
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood)]
    [InlineData(MixedModelMethod.MaximumLikelihood)]
    public void SmallSampleInferenceRejectsMoreParametersThanMoments(MixedModelMethod method)
    {
        // Two rows per group have two variances and a covariance. An unstructured intercept and
        // slope with a residual variance have four parameters, so no response can identify them. With less noise, equal
        // maxima reach from the interior to the boundary, and the search ends at the boundary.
        var keys = Enumerable.Range(0, 24).Select(i => i / 2).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", keys.Select((_, i) => i % 2.0).ToArray()).Build();
        RejectsEveryResponse(method, seed => ResponseByGroup(keys, seed, 8, design), y =>
            new RegressionSpec(design, y, Link.Identity).WithVarying(Groups(keys), design));
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 0.5)]
    [InlineData(MixedModelMethod.MaximumLikelihood, 0.5)]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 1e-4)]
    [InlineData(MixedModelMethod.MaximumLikelihood, 1e-4)]
    public void SmallSampleInferenceRejectsRepeatedGroups(MixedModelMethod method, double noise)
    {
        // The data determine only the sum of the two group variances. With a small residual variance
        // the group system is nearly singular, so rounding alone can look like curvature.
        var keys = Enumerable.Range(0, 40).Select(i => i / 5).ToArray();
        var design = new DesignMatrixBuilder(keys.Length).Intercept().Build();
        var again = GroupIndex.Create(Series.Create(keys, name: "again"), keys.Distinct().ToArray());
        RejectsEveryResponse(method, seed => ResponseByGroup(keys, seed, noise, design), y =>
            new RegressionSpec(design, y, Link.Identity).WithVarying(Groups(keys), design).WithVarying(again, design));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(1e-5)]
    public void SmallSampleInferenceRejectsAGroupVarianceThatThePopulationDesignRemoves(double noise)
    {
        // REML does not depend on the variance of a group with its own population indicators,
        // but the variance of the population intercept does. The optimizer can leave the first variance
        // near zero, where rounding could look like information about it.
        var keys = Enumerable.Range(0, 60).Select(i => i / 5).ToArray();
        var arms = keys.Select((_, i) => i % 3).ToArray();
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("second", arms.Select(a => a == 1 ? 1.0 : 0).ToArray())
            .Continuous("third", arms.Select(a => a == 2 ? 1.0 : 0).ToArray()).Build();
        var local = new DesignMatrixBuilder(keys.Length).Intercept().Build();
        var arm = GroupIndex.Create(Series.Create(arms, name: "arm"), [0, 1, 2]);
        RejectsEveryResponse(MixedModelMethod.RestrictedMaximumLikelihood, seed => ResponseByGroup(keys, seed, noise, local), y =>
            new RegressionSpec(design, y, Link.Identity).WithVarying(arm, local).WithVarying(Groups(keys), local));
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood)]
    [InlineData(MixedModelMethod.MaximumLikelihood)]
    public void LooseFitKeepsTheExactDegreesOfFreedom(MixedModelMethod method)
    {
        // These fits stop so early that the first Newton step would take the residual variance below zero.
        var keys = Enumerable.Range(0, 40).Select(i => i / 5).ToArray();
        var design = new DesignMatrixBuilder(keys.Length).Intercept().Build();
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var spec = new RegressionSpec(design, ResponseByGroup(keys, seed, 0.01, design), Link.Identity).WithVarying(Groups(keys), design);
            var fit = Fit(spec, method, tolerance: 0.1).GetFitOrThrow();
            Assert.Equal(method == MixedModelMethod.MaximumLikelihood ? 8 : 7, fit.GetCoefficientTest(0).DegreesOfFreedom, 1e-4);
        }
    }

    [Fact]
    public void FitTooFarFromTheMaximumAsksForASmallerTolerance()
    {
        // The information is indefinite at the loose fit, although the model is identified.
        var spec = NestedParts(408, 1e-4);
        var error = Assert.Throws<InvalidOperationException>(() => Fit(spec, tolerance: 0.1).GetFitOrThrow().GetCoefficientTest(0));
        Assert.Contains("smaller tolerance", error.Message, StringComparison.Ordinal);
        Assert.Equal(7, Fit(spec).GetFitOrThrow().GetCoefficientTest(0).DegreesOfFreedom, 1e-4);
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 1e-6, new[] { 16, 30, 31, 54, 71, 85 })]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 1e-2, new[] { 16, 30, 31, 54, 71, 85 })]
    [InlineData(MixedModelMethod.MaximumLikelihood, 1e-6, new[] { 7, 16, 24, 30, 85, 88 })]
    [InlineData(MixedModelMethod.MaximumLikelihood, 1e-2, new[] { 7, 16, 24, 30, 85, 88 })]
    public void DegreesOfFreedomComeFromTheMaximumWhenTheFitLeavesAVarianceNearZero(MixedModelMethod method, double tolerance, int[] seeds)
    {
        ArgumentNullException.ThrowIfNull(seeds);
        // Every group has the same nested layout, so the intercept is the mean of eight independent values.
        // The likelihood is flat near a zero group variance, and the loose fits stop well below its maximum.
        foreach (var seed in seeds)
        {
            var fit = Fit(NestedParts((ulong)seed, 0.01), method, tolerance: tolerance).GetFitOrThrow();
            Assert.Equal(method == MixedModelMethod.MaximumLikelihood ? 8 : 7, fit.GetCoefficientTest(0).DegreesOfFreedom, 1e-3);
        }
    }

    [Theory]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 0.5, 1e-2, new[] { 9, 14, 21, 23, 25, 32 })]
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, 0.01, 1e-6, new[] { 45, 46, 62, 84, 122 })]
    [InlineData(MixedModelMethod.MaximumLikelihood, 0.5, 1e-2, new[] { 5, 9, 14, 21, 31, 32 })]
    [InlineData(MixedModelMethod.MaximumLikelihood, 0.01, 1e-6, new[] { 36, 52, 62, 76, 86, 120 })]
    public void SmallSampleInferenceRejectsAVarianceThatFallsToZero(MixedModelMethod method, double noise, double tolerance, int[] seeds)
    {
        ArgumentNullException.ThrowIfNull(seeds);
        // The maximum has no variance between groups. The fit can stop before it reaches zero and is then not singular.
        foreach (var seed in seeds)
        {
            var fit = Fit(NestedParts((ulong)seed, noise), method, tolerance: tolerance).GetFitOrThrow();
            Assert.Throws<InvalidOperationException>(() => fit.GetCoefficientTest(0));
        }
    }

    // Eight groups of five rows with parts of two, two and one. Only the parts differ in their mean.
    private static RegressionSpec NestedParts(ulong seed, double noise)
    {
        var keys = Enumerable.Range(0, 40).Select(i => i / 5).ToArray();
        var parts = keys.Select((g, i) => 3 * g + i % 5 / 2).ToArray();
        var design = new DesignMatrixBuilder(keys.Length).Intercept().Build();
        var part = GroupIndex.Create(Series.Create(parts, name: "part"), parts.Distinct().ToArray());
        return new RegressionSpec(design, ResponseByGroup(parts, seed, noise, design), Link.Identity)
            .WithVarying(Groups(keys), design).WithVarying(part, design);
    }

    private static GaussianResponse ResponseByGroup(int[] keys, ulong seed, double noise, DesignMatrix local)
    {
        var random = new Philox(seed);
        var effects = Enumerable.Range(0, local.ColumnCount * (keys.Max() + 1)).Select(_ => 4 * (random.NextDouble() - 0.5)).ToArray();
        return Response.Gaussian(keys.Select((g, i) => noise * (random.NextDouble() - 0.5)
            + Enumerable.Range(0, local.ColumnCount).Sum(j => local[i, j] * effects[g * local.ColumnCount + j])).ToArray());
    }

    private static void RejectsEveryResponse(MixedModelMethod method, Func<ulong, GaussianResponse> response,
        Func<GaussianResponse, RegressionSpec> specification)
    {
        var interior = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var fit = Fit(specification(response(seed)), method).GetFitOrThrow();
            Success(fit);
            if (fit.IsSingular && method == MixedModelMethod.RestrictedMaximumLikelihood)
            {
                Assert.Throws<InvalidOperationException>(() => fit.KenwardRoger);
            }

            if (!fit.IsSingular)
            {
                interior++;
                Assert.Throws<InvalidOperationException>(() => fit.GetCoefficientTest(0));
            }
        }

        // Rounding decides which fits are singular when a variance has no information, so leave room.
        Assert.InRange(interior, 20, 40);
    }

    [Theory]
    [InlineData(Covariance.Unstructured, 1.0)]
    [InlineData(Covariance.Diagonal, 1.0)]
    [InlineData(Covariance.Unstructured, 1e-8)]
    [InlineData(Covariance.Diagonal, 1e8)]
    public void KenwardRogerMatchesUnbalancedSlopesInR(Covariance structure, double scale)
    {
        // ReferenceValues/mixed_models.R uses pbkrtest::vcovAdj and KRmodcomp, and lmerTest::contest1D.
        const double Tolerance = 2e-6;
        var reference = ModelReference.Mixed(
            structure == Covariance.Unstructured ? "kenwardRogerCorrelated" : "kenwardRogerUncorrelated");
        double[] units = [1, scale];
        var spec = UnbalancedSchools(structure, scale);
        foreach (var factorization in s_factorizations)
        {
            var fit = Fit(spec, factorization: factorization).GetFitOrThrow();
            Success(fit);
            var original = fit.Covariance[0, 0];
            var kr = fit.KenwardRoger;
            Assert.Same(kr, fit.KenwardRoger);
            Assert.Equal(original, fit.Covariance[0, 0]);
            Assert.True(kr.Covariance[0, 0] > original);
            reference.CheckMatrix("covariance", kr.Covariance, 2e-8, units);
            Assert.Equal(kr.Covariance[1, 0], kr.Covariance[0, 1]);

            var single = Contrast.Linear(fit.Schema, [1, 0.7 * scale]).EqualTo([3]);
            var test = kr.TTest(single);
            reference.Check("single.estimate", test.Estimate, Tolerance);
            reference.Check("single.standardError", test.StandardError, Tolerance);
            reference.Check("single.degreesOfFreedom", test.DegreesOfFreedom, Tolerance);
            reference.Check("single.statistic", test.Statistic, Tolerance);
            reference.Check("single.pValue", test.PValue, Tolerance);
            var interval = test.GetConfidenceInterval();
            reference.Check("single.lower", interval.Lower, Tolerance);
            reference.Check("single.upper", interval.Upper, Tolerance);
            var squared = kr.WaldTest(single);
            Assert.Equal(test.Statistic * test.Statistic, squared.Statistic);
            Assert.Equal(1, squared.Scaling);
            Assert.Equal(test.PValue, squared.PValue);

            var both = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[0]), Contrast.ForColumn(fit.Schema.Columns[1]));
            var joint = kr.WaldTest(both.EqualTo([3, 0.3 / scale]));
            Assert.Equal(2, joint.NumeratorDegreesOfFreedom);
            reference.Check("joint.degreesOfFreedom", joint.DenominatorDegreesOfFreedom, Tolerance);
            reference.Check("joint.scaling", joint.Scaling, Tolerance);
            reference.Check("joint.statistic", joint.Statistic, Tolerance);
            reference.Check("joint.pValue", joint.PValue, Tolerance);

            // The same null in a different basis with radically different restriction units.
            var rotated = Contrast.Stack(Contrast.Linear(fit.Schema, [1e-100, scale * 1e-100]),
                Contrast.Linear(fit.Schema, [1e100, -scale * 1e100]));
            var equivalent = kr.WaldTest(rotated.EqualTo([3.3e-100, 2.7e100]));
            Assert.Equal(joint.DenominatorDegreesOfFreedom, equivalent.DenominatorDegreesOfFreedom, 10);
            Assert.Equal(joint.Statistic, equivalent.Statistic, 10);
        }
    }

    [Fact]
    public void KenwardRogerMatchesCrossedPartialAndFullTestsInR()
    {
        var spec = CrossedReaders();
        var fit = Fit(spec).GetFitOrThrow();
        Success(fit);
        var kr = fit.KenwardRoger;
        var reference = ModelReference.Mixed("kenwardRogerCrossed");
        reference.CheckVector("firstGroupErrors",
            [fit.Varying[0].ModeErrors[0, 0], fit.Varying[0].ModeErrors[0, 1], fit.Varying[1].ModeErrors[0, 0]], 5e-7);
        reference.CheckMatrix("covariance", kr.Covariance, 5e-7);
        reference.Check("covariance.1.2", kr.Covariance[1, 2], 5e-9);
        reference.Check("covariance.2.2", kr.Covariance[2, 2], 5e-9);

        var pair = Contrast.Stack(Contrast.Linear(fit.Schema, [1, 0.5, 0]), Contrast.Linear(fit.Schema, [0, -1, 1]));
        var partial = kr.WaldTest(pair.EqualTo([3.15, 0.3]));
        reference.Check("partial.degreesOfFreedom", partial.DenominatorDegreesOfFreedom, 5e-6);
        reference.Check("partial.statistic", partial.Statistic, 5e-6);
        reference.Check("partial.scaling", partial.Scaling, 5e-7);
        reference.Check("partial.pValue", partial.PValue, 5e-7);

        var all = Contrast.Stack(fit.Schema.Columns.Select(Contrast.ForColumn).ToArray());
        var full = kr.WaldTest(all.EqualTo([3, 0.3, 0.6]));
        Assert.Equal(3, full.NumeratorDegreesOfFreedom);
        reference.Check("full.degreesOfFreedom", full.DenominatorDegreesOfFreedom, 5e-6);
        reference.Check("full.statistic", full.Statistic, 5e-6);
        reference.Check("full.scaling", full.Scaling, 5e-7);
        reference.Check("full.pValue", full.PValue, 5e-7);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(8)]
    public void KenwardRogerRecoversExactTwoDegreeJointTest(int repeats)
    {
        // Three arms with 2, 2 and 1 groups. ANOVA on the five group means has
        // between-arm SS 1120 and residual SS 4, each with two degrees of freedom.
        double[] means = [-1, 1, 19, 21, 40];
        var rows = Enumerable.Range(0, repeats * means.Length).ToArray();
        var groups = rows.Select(i => i / repeats).ToArray();
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("second", groups.Select(g => g is 2 or 3 ? 1.0 : 0.0).ToArray())
            .Continuous("third", groups.Select(g => g == 4 ? 1.0 : 0.0).ToArray()).Build();
        var y = rows.Select(i => means[groups[i]] + (i % 2 == 0 ? -0.5 : 0.5)).ToArray();
        var local = new DesignMatrixBuilder(rows.Length).Intercept().Build();
        var fit = Fit(new RegressionSpec(design, Response.Gaussian(y), Link.Identity).WithVarying(Groups(groups), local)).GetFitOrThrow();
        Success(fit);
        var arms = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[1]), Contrast.ForColumn(fit.Schema.Columns[2]));
        var test = fit.KenwardRoger.WaldTest(arms.EqualTo());
        Assert.Equal(2, test.NumeratorDegreesOfFreedom);
        Assert.Equal(2, test.DenominatorDegreesOfFreedom, 9);
        Assert.Equal(1, test.Scaling);
        Assert.Equal(280, test.Statistic, 3);
        Assert.Equal(1.0 / 281, test.PValue, 8);
    }

    [Theory]
    [InlineData("harvest", 1, 15.211, 0.0005, 2, 0.0599, 0.00005)]
    [InlineData("sow", 4, 101, 0.5, 20, 5.741e-13, 0.0005e-13)]
    public void SugarBeetExampleAgreesWithThePublishedSmallSampleTests(string term, int rows, double statistic, double rounding,
        double degrees, double pValue, double pValueRounding)
    {
        // Section 6.1 of Halekoh and Højsgaard (2014) prints these Kenward-Roger tests with a scaling of one. They equal the
        // exact F tests of section 3.3, and so do the Satterthwaite tests. The limits are half a unit in the last printed digit.
        var fit = Fit(SugarBeetExample.Create()).GetFitOrThrow();
        Success(fit);
        var columns = fit.Schema.Columns.Where(column => column.TermId == fit.Schema.Term(term).Id).Select(Contrast.ForColumn).ToArray();
        Assert.Equal(rows, columns.Length);
        var hypothesis = Contrast.Stack(columns).EqualTo();

        var adjusted = fit.KenwardRoger.WaldTest(hypothesis);
        Assert.Equal(1, adjusted.Scaling);
        Check(adjusted.Statistic, adjusted.NumeratorDegreesOfFreedom, adjusted.DenominatorDegreesOfFreedom, adjusted.PValue);
        var test = fit.WaldTest(hypothesis);
        Check(test.Statistic, test.NumeratorDegreesOfFreedom, test.DenominatorDegreesOfFreedom, test.PValue);

        void Check(double f, int numerator, double denominator, double p)
        {
            Assert.Equal(statistic, f, rounding);
            Assert.Equal(rows, numerator);
            Assert.Equal(degrees, denominator, 1e-6);
            Assert.Equal(pValue, p, pValueRounding);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(200)]
    [InlineData(500)]
    public void KenwardRogerSlopeInformationIsIndependentOfThePredictorOrigin(double origin)
    {
        // Each group has the same design. The population slope is the mean of
        // 20 group slopes, so its exact reference has 19 degrees of freedom.
        var rows = Enumerable.Range(0, 120).ToArray();
        var groups = rows.Select(i => i / 6).ToArray();
        var centered = rows.Select(i => i % 6 - 2.5).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("time", centered).Build();
        var local = new DesignMatrixBuilder().Intercept().Continuous("year", centered.Select(x => x + origin).ToArray()).Build();
        // Orthogonal group intercepts and slopes with residuals orthogonal to both columns.
        double[] residual = [-0.25, 0, 0.25, 0.25, 0, -0.25];
        var y = rows.Select(i => 3 + (groups[i] % 2 == 0 ? 1 : -1)
            + (i % 6 - 2.5) * (0.4 + (groups[i] % 4 < 2 ? 0.5 : -0.5)) + residual[i % 6]).ToArray();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity)
            .WithVarying(Groups(groups), local, Covariance.Unstructured);
        var fit = Fit(spec).GetFitOrThrow();
        Success(fit);
        Assert.False(fit.IsSingular);
        var test = fit.KenwardRoger.GetCoefficientTest(1);
        Assert.Equal(19, test.DegreesOfFreedom, 6);
    }

    [Theory]
    [InlineData(new[] { 0, 0, 0, 1, 1, 1, 2, 2, 2 }, new[] { -1, -3, 1 }, false)]
    [InlineData(new[] { 0, 0, 0, 0, 1, 1, 1, 2, 2, 2 }, new[] { -3, 3, 0 }, true)]
    public void PopulationColumnsThatFitEveryGroupMeanLeaveNoSmallSampleInference(int[] keys, int[] groupValues, bool covariate)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(groupValues);
        // The intercept, x and arm fit the means of the three groups exactly, so the likelihood is the same for every group
        // variance. Rounding leaves about 1e-33 of its information. In the first design the adjusted covariance is then not
        // positive definite. In the second it can be, with a variance of about 1e16 in place of 1.
        double[] scores = [2, 2, 9, 7, 4, 7, 8, 12, 11, 5];
        var columns = new DesignMatrixBuilder().Intercept()
            .Continuous("x", keys.Select(g => (double)groupValues[g]).ToArray())
            .Continuous("arm", keys.Select(g => g == 1 ? 1.0 : 0.0).ToArray());
        var design = (covariate ? columns.Continuous("within", keys.Select((_, i) => i % 3.0).ToArray()) : columns).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(scores.AsSpan()[..keys.Length]), Link.Identity)
            .WithVarying(Groups(keys), new DesignMatrixBuilder(keys.Length).Intercept().Build());
        foreach (var factorization in s_factorizations)
        {
            var fit = Fit(spec, factorization: factorization).GetFitOrThrow();
            Success(fit);
            Assert.False(fit.IsSingular);
            var last = fit.Schema.Columns.Count - 1;
            Assert.Throws<InvalidOperationException>(() => fit.GetCoefficientTest(last));
            var error = Assert.Throws<InvalidOperationException>(() => fit.KenwardRoger.GetCoefficientTest(last));
            Assert.Equal("The REML variance components are not identifiable.", error.Message);

            // A file can hold the fit. A loaded copy gives the same reason.
            using var stream = new MemoryStream();
            fit.Save(stream, includeKenwardRoger: true);
            stream.Position = 0;
            var loaded = Load(stream);
            Assert.Equal(error.Message, Assert.Throws<InvalidOperationException>(() => loaded.KenwardRoger).Message);
        }
    }

    [Theory]
    [InlineData(new[] { 5, 7, 9, 6, 10, 8, -3, -4, -6, -3, -6, -6, 0, 2, 4, 5, 4, 7, 9, 8, 5, 4, 3, 2 })]
    [InlineData(new[] { 7, 5, 8, 8, 9, 11, -4, -4, -6, -6, -6, -3, 0, 0, 3, 3, 5, 9, 10, 8, 4, 7, 5, 0 })]
    [InlineData(new[] { 7, 8, 7, 7, 8, 10, -5, -6, -6, -4, -4, -3, -1, 1, 3, 3, 7, 9, 10, 8, 4, 6, 5, 0 })]
    public void PopulationColumnsThatFitAnInterceptOrSlopeInEveryGroupLeaveNoSmallSampleInference(int[] scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        // The population columns fit the slope in each of the first two groups and the intercept in each of the last two. The first
        // two groups then give information about the variance of the intercepts, and the last two about that of the slopes. No
        // group gives any about the covariance. Only rounding is left of its information, about 1e-16. Without a check for that,
        // some adjusted variances for these scores are more than 1e15 times the usual ones.
        var keys = Enumerable.Range(0, 24).Select(i => i / 6).ToArray();
        double[] pattern = [-2, -1, 0, 0, 1, 2];
        double[] times = [.. keys.Select((_, i) => pattern[i % 6])];
        double[] Intercept(params int[] groups) => [.. keys.Select(g => groups.Contains(g) ? 1.0 : 0.0)];
        double[] Slope(params int[] groups) => [.. keys.Select((g, i) => groups.Contains(g) ? times[i] : 0.0)];
        var design = new DesignMatrixBuilder()
            .Continuous("intercept01", Intercept(0, 1)).Continuous("intercept2", Intercept(2)).Continuous("intercept3", Intercept(3))
            .Continuous("slope0", Slope(0)).Continuous("slope1", Slope(1)).Continuous("slope23", Slope(2, 3)).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(scores.Select(y => (double)y).ToArray()), Link.Identity)
            .WithVarying(Groups(keys), new DesignMatrixBuilder().Intercept().Continuous("time", times).Build(), Covariance.Unstructured);
        foreach (var factorization in s_factorizations)
        {
            var fit = Fit(spec, factorization: factorization).GetFitOrThrow();
            Success(fit);
            Assert.False(fit.IsSingular);
            Assert.Throws<InvalidOperationException>(() => fit.GetCoefficientTest(0));
            var error = Assert.Throws<InvalidOperationException>(() => fit.KenwardRoger);
            Assert.Equal("The REML variance components are not identifiable.", error.Message);
        }
    }

    [Theory]
    [InlineData(0.03, true)]
    [InlineData(0.001, false)]
    public void AnAdjustmentThatRoundingCanChangeIsRefused(double slope, bool accurate)
    {
        // The population columns almost fit the slope in each of the first two groups and the intercept in each of the last two, so
        // the data say little about the covariance. In the factor below, the slopes are almost a multiple of the intercepts, so the
        // data also say little about their own part. More than rounding is left of each, but both magnify the rounding error. For
        // the largest ratio of an adjusted variance to the usual one, the error was 3% with 0.001 and is 0.003% with 0.03 (mpmath,
        // 50 digits, from the whole covariance matrix of the scores). The likelihood hardly depends on the last entry of the
        // factor, so rounding could decide where a fit stops. Set the factor instead.
        double[] scores = [9, 11, 12, 12, 14, 13, -7, -5, -9, -7, -7, -7, 0, 3, 5, 4, 9, 10, 13, 9, 7, 6, 6, 2];
        double[] pattern = [-2, -1, 0, 0, 1, 2];
        var keys = Enumerable.Range(0, scores.Length).Select(i => i / 6).ToArray();
        double[] times = [.. keys.Select((_, i) => pattern[i % 6])];
        int[][] fitted = [[0, 1], [2], [3], [0], [1], [2, 3]];
        var columns = new DesignMatrixBuilder();
        for (var j = 0; j < fitted.Length; j++)
        {
            var column = keys.Select((g, i) => (fitted[j].Contains(g) ? j < 3 ? 1 : times[i] : 0)
                + 1e-5 * ((i * (j + 2) * 5 + 3 * j + i * i) % 7 - 3));
            columns = columns.Continuous($"x{j}", column.ToArray());
        }

        var spec = new RegressionSpec(columns.Build(), Response.Gaussian(scores), Link.Identity)
            .WithVarying(Groups(keys), new DesignMatrixBuilder().Intercept().Continuous("time", times).Build(), Covariance.Unstructured);
        foreach (var factorization in s_factorizations)
        {
            var fit = Fit(spec, factorization: factorization).GetFitOrThrow();
            Assert.False(fit.IsSingular);
            var covariance = new double[fitted.Length * fitted.Length];
            fit.Covariance.FlattenTo(covariance);
            var estimates = new MixedEstimates(fit.Coefficients, covariance, fit.CovarianceFactor, fit.Dispersion,
                fit.LogLikelihood, fit.Varying, fit.Factorization, fit.CovarianceMethod);
            var atFactor = new MixedModelFit(fit.Specification, fit.Method, fit.QuadratureOrder, 1, 0, estimates, [2.5, 2.1, slope]);
            if (accurate)
            {
                Assert.True(double.IsFinite(atFactor.KenwardRoger.Covariance[0, 0]));
            }
            else
            {
                var error = Assert.Throws<InvalidOperationException>(() => atFactor.KenwardRoger);
                Assert.Equal("The REML variance components are not identifiable.", error.Message);
            }
        }
    }

    [Fact]
    public void AContrastWithAlmostNoDegreesOfFreedomHasNoSmallSampleTest()
    {
        // Within the groups x varies little, so the population design takes up nearly all differences between them. The definitions
        // of both methods give 0.00694, 0.00837 and 0.00716 degrees of freedom for the coefficients, and Kenward and Roger's
        // gives 0.00418 for x and arm together (mpmath, 50 digits, from the whole covariance matrix of the scores). The t and F
        // distributions start at 0.01.
        int[] keys = [0, 0, 0, 1, 1, 1, 2, 2, 2];
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [2.0, 3, 2, 1, 2, 3, -3, -3, -3])
            .Continuous("arm", keys.Select(g => g == 1 ? 1.0 : 0.0).ToArray()).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([6d, 6, 0, 13, 11, 12, 12, 17, 10]), Link.Identity)
            .WithVarying(Groups(keys), new DesignMatrixBuilder(keys.Length).Intercept().Build());
        foreach (var factorization in s_factorizations)
        {
            var fit = Fit(spec, factorization: factorization).GetFitOrThrow();
            Success(fit);
            Assert.False(fit.IsSingular);
            var both = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[1]), Contrast.ForColumn(fit.Schema.Columns[2])).EqualTo();
            Refused(() => fit.KenwardRoger.WaldTest(both));
            for (var i = 0; i < 3; i++)
            {
                var single = Contrast.ForColumn(fit.Schema.Columns[i]);
                Refused(() => fit.KenwardRoger.TTest(single.EqualTo()));
                Refused(() => fit.KenwardRoger.WaldTest(single.EqualTo()));
                Refused(() => fit.TTest(single.EqualTo()));
                Refused(() => fit.WaldTest(single.EqualTo()));
                Refused(() => fit.Estimate(single)[0]);
            }
        }

        static void Refused(Func<object> test) => Assert.Contains("degrees of freedom",
            Assert.Throws<InvalidOperationException>(test).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void KenwardRogerRejectsInvalidHypothesesAndOtherMethods()
    {
        var spec = Schools(Family.Gaussian);
        var kr = Fit(spec).GetFitOrThrow().KenwardRoger;
        var column = Contrast.ForColumn(spec.Design.Schema.Columns[0]);
        var repeated = Contrast.Stack(column, column).EqualTo();
        Assert.Throws<ArgumentException>(() => kr.TTest(repeated));
        Assert.Throws<ArgumentException>(() => kr.WaldTest(repeated));
        Assert.Throws<ArgumentException>(() => kr.TTest(Contrast.Linear(Schools(Family.Gaussian).Design.Schema, [1, 0]).EqualTo()));
        Assert.Throws<ArgumentOutOfRangeException>(() => kr.GetCoefficientTest(0).GetConfidenceInterval(1));
        Assert.Throws<InvalidOperationException>(() => Fit(spec, MixedModelMethod.MaximumLikelihood).GetFitOrThrow().KenwardRoger);
        Assert.Throws<InvalidOperationException>(() => Fit(Schools(Family.Binomial)).GetFitOrThrow().KenwardRoger);
    }

    [Fact]
    public void SmallSampleInferenceRejectsInvalidHypothesesAndOtherMethods()
    {
        var spec = Schools(Family.Gaussian);
        var fit = Fit(spec).GetFitOrThrow();
        var column = Contrast.ForColumn(fit.Schema.Columns[0]);
        var repeated = Contrast.Stack(column, column).EqualTo();
        Assert.Throws<ArgumentException>(() => fit.TTest(repeated));
        Assert.Throws<ArgumentException>(() => fit.WaldTest(repeated));
        Assert.Throws<ArgumentException>(() => fit.Estimate(Contrast.Linear(Schools(Family.Gaussian).Design.Schema, [1, 0])));
        Assert.Throws<ArgumentOutOfRangeException>(() => fit.GetCoefficientTest(0).GetConfidenceInterval(double.NaN));
        Assert.Throws<InvalidOperationException>(() => Fit(Schools(Family.Binomial)).GetFitOrThrow().GetCoefficientTest(0));
    }

    [Theory]
    [InlineData(Family.Gaussian)]
    [InlineData(Family.Binomial)]
    [InlineData(Family.Poisson)]
    public void BootstrapResamplesGroupsAndRefitsBothModelsInStreamOrder(Family family)
    {
        var spec = Schools(family, Covariance.Diagonal);
        var reduced = spec.Without(spec.Design.Schema.Term("x"));
        var method = family == Family.Gaussian ? MixedModelMethod.MaximumLikelihood : MixedModelMethod.Laplace;
        var small = Fit(reduced, method).GetFitOrThrow();
        var large = Fit(spec, method).GetFitOrThrow();
        Success(small);
        Success(large);
        var token = TestContext.Current.CancellationToken;
        var serial = ParametricBootstrapTest.Compare(small, large, 8, 321, 1, token);
        var parallel = ParametricBootstrapTest.Compare(small, large, 8, 321, 2, token);
        Assert.Equal(2 * (large.LogLikelihood - small.LogLikelihood), serial.Statistic);
        Assert.Equal<ParametricBootstrapReplicate>(serial.Replicates, parallel.Replicates);
        Assert.Contains(serial.Replicates, x => x.Succeeded);
        Assert.Equal((1 + serial.Extreme) / 9.0, serial.LowerBound);
        Assert.Equal((1 + serial.Extreme + serial.Failed) / 9.0, serial.UpperBound);
        Assert.Equal(serial.Failed > 0, double.IsNaN(serial.PValue));
        Assert.Throws<ArgumentException>(() => ParametricBootstrapTest.Compare(large, small, 1, 123, cancellationToken: token));
        if (family == Family.Gaussian)
        {
            Assert.Throws<ArgumentException>(() => ParametricBootstrapTest.Compare(Fit(reduced).GetFitOrThrow(), Fit(spec).GetFitOrThrow(), 1, 321,
                cancellationToken: token));
        }
    }

    [Fact]
    public void TwoGroupsWithIndependentInterceptsAndSlopesHaveOneCommonDegreeOfFreedom()
    {
        // The balanced, centered local design gives two independent between-group mean squares.
        var x = Enumerable.Range(0, 16).Select(i => i % 4 - 1.5).ToArray();
        var groups = Groups(Enumerable.Range(0, 16).Select(i => i / 8).ToArray());
        var rows = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();
        var y = Response.Gaussian([6.8, 9.3, 12.6, 15.1, 6.4, 9.85, 12.2, 15.75,
            5.85, 8.85, 11.7, 13.6, 6.3, 8.35, 11.35, 14]);
        var fit = Fit(new RegressionSpec(rows, y, Link.Identity).WithVarying(groups, rows, Covariance.Diagonal)).GetFitOrThrow();
        Success(fit);
        var both = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[0]), Contrast.ForColumn(fit.Schema.Columns[1]));
        var test = fit.WaldTest(both.EqualTo([8, 2]));
        Assert.Equal(1, test.DenominatorDegreesOfFreedom, 5);
        Assert.Equal(0.143, test.PValue, 3);
    }

    [Fact]
    public void NearlyEqualNestedBernoulliLikelihoodsGiveZeroImprovement()
    {
        var x = Enumerable.Range(0, 36).Select(i => i % 2 == 0 ? -1.0 : 1).ToArray();
        var groups = Groups(Enumerable.Range(0, 36).Select(i => i / 6).ToArray());
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();
        var y = Response.Bernoulli([1, 1, 1, 0, 1, 1, 1, 1, 1, 1, 0, 1, 1, 1, 0, 0, 1, 0,
            1, 1, 0, 1, 1, 0, 1, 1, 1, 1, 0, 1, 0, 0, 1, 1, 0, 0]);
        var spec = new RegressionSpec(design, y, Link.Logit).WithVarying(groups, new DesignMatrixBuilder(36).Intercept().Build());
        var small = Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
        var large = Fit(spec).GetFitOrThrow();
        Success(small);
        Success(large);
        var test = ParametricBootstrapTest.Compare(small, large, 8, 123, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, test.Statistic);
        Assert.Equal(1, test.PValue);
    }

    // A search over seeds found these. If the Laplace objective adds its row losses without
    // compensation, a replicate of the Poisson fits can no longer finish on the likelihood alone. The
    // solver then follows the gradient, so they fail only without both. Check new seeds on Linux
    // without SIMD too, because results round differently there. Seed 1428 once failed there.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(Family.Poisson, 709)]
    [InlineData(Family.Poisson, 1428)]
    [InlineData(Family.Binomial, 162)]
    public void CountBootstrapCompletesNearStationaryRefits(Family family, ulong seed)
    {
        var spec = Schools(family);
        foreach (var factorization in s_factorizations)
        {
            var small = Fit(spec.Without(spec.Design.Schema.Term("x")), factorization: factorization).GetFitOrThrow();
            var large = Fit(spec, factorization: factorization).GetFitOrThrow();
            var test = ParametricBootstrapTest.Compare(small, large, 2, seed,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(0, test.Failed);
            Assert.True(double.IsFinite(test.PValue));
        }
    }

    // At the maximum the predicted decrease falls below the rounding error of the likelihood. These seeds
    // failed when the line search allowed for only four ulps, as about one fit in 50 did. The solver can now
    // also finish from the gradient.
    [Theory]
    [InlineData(54, MixedModelMethod.MaximumLikelihood)]
    [InlineData(124, MixedModelMethod.MaximumLikelihood)]
    [InlineData(73, MixedModelMethod.RestrictedMaximumLikelihood)]
    [InlineData(137, MixedModelMethod.RestrictedMaximumLikelihood)]
    public void OrdinaryGaussianModelsConvergeAtTheDefaultTolerance(ulong seed, MixedModelMethod method)
    {
        const int groups = 60;
        const int rows = 16;
        var random = new Pcg64Dxsm(seed);
        var keys = new int[groups * rows];
        var x = new double[keys.Length];
        var y = new double[keys.Length];
        for (var g = 0; g < groups; g++)
        {
            var intercept = random.NextDouble() - 0.5;
            var slope = 0.5 * (random.NextDouble() - 0.5);
            for (var i = g * rows; i < (g + 1) * rows; i++)
            {
                keys[i] = g;
                x[i] = 2 * random.NextDouble() - 1;
                y[i] = 0.3 + intercept + (0.5 + slope) * x[i] + 0.8 * (random.NextDouble() - 0.5);
            }
        }

        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity).WithVarying(Groups(keys), design);
        Success(Fit(spec, method).GetFitOrThrow());
    }

    // A search stops at any gradient once a factor is within the tolerance of its zero bound. The solver then
    // repeated the same search forever. Above a tolerance of 0.22 it did so for most models, and below that for
    // some with a small group variance.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(Family.Gaussian, MixedModelMethod.MaximumLikelihood, 8, 5, 8)]
    [InlineData(Family.Gaussian, MixedModelMethod.MaximumLikelihood, 10, 50, 0.2)]
    [InlineData(Family.Gaussian, MixedModelMethod.RestrictedMaximumLikelihood, 8, 5, 8)]
    [InlineData(Family.Gaussian, MixedModelMethod.RestrictedMaximumLikelihood, 10, 50, 0.2)]
    [InlineData(Family.Poisson, MixedModelMethod.Laplace, 8, 6, 0.5)]
    [InlineData(Family.Poisson, MixedModelMethod.Laplace, 8, 6, 0.035)]
    public async Task LooseTolerancesStayWithinTheIterationLimit(Family family, MixedModelMethod method, int groups, int rows,
        double deviation)
    {
        var token = TestContext.Current.CancellationToken;
        for (var seed = 1UL; seed <= 5; seed++)
        {
            var random = new Philox(seed);
            var keys = Enumerable.Range(0, groups * rows).Select(i => i / rows).ToArray();
            var effects = Enumerable.Range(0, groups).Select(_ => deviation * NormalDistribution.Standard.Sample(random)).ToArray();
            var design = new DesignMatrixBuilder(keys.Length).Intercept().Build();
            var spec = (family == Family.Gaussian
                ? new RegressionSpec(design, Response.Gaussian(
                    keys.Select(g => effects[g] + NormalDistribution.Standard.Sample(random)).ToArray()), Link.Identity)
                : new RegressionSpec(design, Response.Poisson(
                    keys.Select(g => random.NextPoisson(300 * Math.Exp(effects[g]))).ToArray()), Link.Log))
                .WithVarying(Groups(keys), design);
            var expected = Fit(spec, method).GetFitOrThrow();
            Success(expected);
            foreach (var tolerance in new[] { 0.05, 0.1, 0.2, 0.22, 0.23, 0.3, 0.5, 1, 10, double.MaxValue })
            {
                foreach (var limit in new[] { 1, 50 })
                {
                    // Nothing can cancel a fit that never returns. Leave it on a background thread, so that the
                    // test fails and the run can end.
                    var result = await Task.Factory.StartNew(() => Fit(spec, method, limit, tolerance), token,
                        TaskCreationOptions.LongRunning, TaskScheduler.Default).WaitAsync(TimeSpan.FromSeconds(10), token);
                    if (limit == 1 && result.Value is NotConverged stopped)
                    {
                        Assert.InRange(stopped.Iterations, 0, limit);
                        continue;
                    }

                    var fit = result.GetFitOrThrow();
                    Assert.InRange(fit.Iterations, 0, limit);
                    if (limit > 1)
                    {
                        Assert.Equal(1, Math.Sqrt(fit.Covariance[0, 0] / expected.Covariance[0, 0]), 0.05);
                    }
                }
            }
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(Family.Poisson, MixedModelMethod.Laplace)]
    [InlineData(Family.Binomial, MixedModelMethod.Laplace)]
    [InlineData(Family.Gaussian, MixedModelMethod.MaximumLikelihood)]
    [InlineData(Family.Gaussian, MixedModelMethod.RestrictedMaximumLikelihood)]
    public void NearlyCollinearPredictorsNeverGiveWrongEstimates(Family family, MixedModelMethod method)
    {
        // The third column is the second plus a small multiple of an independent one. Fit that one directly for reference.
        // Rounding in the predictors limits the accuracy of the estimates. Near 2^-45 the rank check of the solver starts to
        // refuse. A Gaussian model refuses from about 2^-42, where the difference is 1e-13 of the two sizes together.
        const int rows = 48;
        var last = family == Family.Gaussian ? 40 : 44;
        for (var bits = 4; bits <= 52; bits += 4)
        {
            var precision = 1e-6 + Math.ScaleB(1, bits - 47);
            for (var seed = 1UL; seed <= 20; seed++)
            {
                var random = new Pcg64Dxsm(seed);
                var x = new double[rows];
                var near = new double[rows];
                var difference = new double[rows];
                var counts = new int[rows];
                var values = new double[rows];
                for (var i = 0; i < rows; i++)
                {
                    x[i] = 2 * random.NextDouble() - 1;
                    near[i] = x[i] + Math.ScaleB(2 * random.NextDouble() - 1, -bits);
                    difference[i] = Math.ScaleB(near[i] - x[i], bits);
                    var eta = 0.5 + 0.3 * x[i] + 0.4 * difference[i] + 0.5 * Math.Sin(i / 6);
                    values[i] = eta + random.NextDouble() - 0.5;
                    counts[i] = family == Family.Poisson
                        ? random.NextPoisson(Math.Exp(eta)) : random.NextBinomial(8, 1 / (1 + Math.Exp(-eta)));
                }

                var expected = Model(difference).GetFitOrThrow();
                var close = Model(near);
                Success(expected);
                if (bits > last)
                {
                    Assert.IsNotType<MixedModelFit>(close.Value);
                    continue;
                }

                var actual = close.GetFitOrThrow();
                Success(actual);
                var error = Math.Sqrt(expected.Covariance[2, 2]);
                Assert.Equal(1, Math.ScaleB(Math.Sqrt(actual.Covariance[2, 2]), -bits) / error, precision);
                Assert.Equal(expected.Coefficients[2] / error, Math.ScaleB(actual.Coefficients[2], -bits) / error, precision);

                FitResult<MixedModelFit> Model(double[] third)
                {
                    var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Continuous<double>("copy", third).Build();
                    var spec = family switch
                    {
                        Family.Gaussian => new RegressionSpec(design, Response.Gaussian(values), Link.Identity),
                        Family.Binomial => new RegressionSpec(design, Response.Binomial(counts, 8), Link.Logit),
                        _ => new RegressionSpec(design, Response.Poisson(counts), Link.Log),
                    };
                    return Fit(spec.WithVarying(Groups(Enumerable.Range(0, rows).Select(i => i / 6).ToArray()),
                        new DesignMatrixBuilder(rows).Intercept().Build()), method);
                }
            }
        }
    }

    [Fact]
    public void GaussianBootstrapReplaysWithRescaledVaryingSlopes()
    {
        var token = TestContext.Current.CancellationToken;
        var original = Compare(1);
        var scaled = Compare(1e-7);
        Assert.Equal(0, original.Failed);
        Assert.Equal(0, scaled.Failed);
        Assert.Equal(original.Statistic, scaled.Statistic, 7);
        for (var i = 0; i < original.Replicates.Count; i++)
        {
            Assert.InRange(Math.Abs(original.Replicates[i].Statistic - scaled.Replicates[i].Statistic), 0, 1e-6);
        }

        ParametricBootstrapTest Compare(double scale)
        {
            var spec = Schools(Family.Gaussian, predictorScale: scale);
            var small = Fit(spec.Without(spec.Design.Schema.Term("x")), MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
            var large = Fit(spec, MixedModelMethod.MaximumLikelihood).GetFitOrThrow();
            return ParametricBootstrapTest.Compare(small, large, 8, 123, cancellationToken: token);
        }
    }

    [Theory]
    [InlineData(MixedModelFactorization.Automatic, MixedModelFactorization.Automatic)]
    [InlineData(MixedModelFactorization.Dense, MixedModelFactorization.Dense)]
    [InlineData(MixedModelFactorization.Sparse, MixedModelFactorization.Sparse)]
    [InlineData(MixedModelFactorization.Sparse, MixedModelFactorization.Dense)]
    [InlineData(MixedModelFactorization.Dense, MixedModelFactorization.Sparse)]
    public void GaussianBootstrapDrawsOneFreshInterceptPerGroupBeforeObservationNoise(
        MixedModelFactorization reducedStrategy, MixedModelFactorization fullStrategy)
    {
        var token = TestContext.Current.CancellationToken;
        var school = Groups([0, 0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3]);
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous<double>("x", [-1, 0, 1, -1, 0, 1, -1, 0, 1, -1, 0, 1]).Build();
        var y = Response.Gaussian([0d, 1, 2, 2, 4, 3, 4, 5, 6, 7, 6, 8]);
        var local = new DesignMatrixBuilder(12).Intercept().Build();
        var full = new RegressionSpec(design, y, Link.Identity).WithVarying(school, local);
        var small = full.Without(design.Schema.Term("x"));
        const MixedModelMethod method = MixedModelMethod.MaximumLikelihood;
        var reduced = Fit(small, method, factorization: reducedStrategy).GetFitOrThrow();
        var large = Fit(full, method, factorization: fullStrategy).GetFitOrThrow();
        var test = ParametricBootstrapTest.Compare(reduced, large, 1, 132, cancellationToken: token);
        var captured = ParametricBootstrapTest.CompareMixedRecorded(reduced, large, 1, 132,
            RefitPolicy.LibraryDefaults, cancellationToken: token);
        Assert.Equal(RandomStreamOperation.RegressionMixedBootstrap, captured.Streams.Operation);
        Assert.Equal(test.Replicates[0], captured.Replicates[0]);
        Assert.Equal(reduced.Factorization, captured.ReducedRefits!.Replicates[0]!.Factorization);
        Assert.Equal(large.Factorization, captured.FullRefits!.Replicates[0]!.Factorization);

        var rng = new Philox(((UInt128)0x4D495842 << 96) | 132, 0);
        var intercepts = new double[4];
        for (var i = 0; i < intercepts.Length; i++)
        {
            intercepts[i] = Math.Sqrt(reduced.Varying[0].Covariance[0, 0]) * NormalDistribution.Standard.Sample(rng);
        }

        var values = new double[12];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = reduced.Coefficients[0] + intercepts[i / 3]
                + Math.Sqrt(reduced.Dispersion) * NormalDistribution.Standard.Sample(rng);
        }

        var simulated = Response.Gaussian(values);
        var a = Fit(small.WithResponse(simulated), method, factorization: reducedStrategy).GetFitOrThrow();
        var b = Fit(full.WithResponse(simulated), method, factorization: fullStrategy).GetFitOrThrow();
        Assert.Equal(reduced.Factorization, a.Factorization);
        Assert.Equal(large.Factorization, b.Factorization);
        Assert.Equal(2 * (b.LogLikelihood - a.LogLikelihood), test.Replicates[0].Statistic, 9);
        Assert.Equal(0, test.Failed);
        Assert.Throws<OperationCanceledException>(() => ParametricBootstrapTest.Compare(reduced, large, 1, 132,
            cancellationToken: new CancellationToken(true)));
        var other = new RegressionSpec(design, y, Link.Identity).WithVarying(Groups(school.Codes.ToArray()), local);
        Assert.Throws<ArgumentException>(() => ParametricBootstrapTest.Compare(reduced, Fit(other, method).GetFitOrThrow(), 1, 132,
            cancellationToken: token));
    }

    private static void Success(MixedModelFit fit)
    {
        Assert.InRange(fit.ProjectedGradientNorm, 0, 1e-6);
    }

    private static GroupIndex<int> Groups(int[] keys) =>
        GroupIndex.Create(Series.Create(keys, name: "school"), keys.Distinct().ToArray());

    /// <summary>Drops rows so that the schools differ in size and in their predictor values.</summary>
    internal static RegressionSpec UnbalancedSchools(Covariance covariance, double predictorScale = 1)
    {
        var spec = Schools(Family.Gaussian, covariance, predictorScale);
        var keep = Enumerable.Range(0, 96)
            .Where(i => (i + 1) % 7 != 0 && (spec.Design[i, 1] != 2 * predictorScale || (i / 6 + 1) % 3 != 0)).ToArray();
        return spec.SelectRows(keep);
    }

    /// <summary>Adds a second predictor, and a reader who scores rows from many schools.</summary>
    internal static RegressionSpec CrossedReaders()
    {
        var school = Schools(Family.Gaussian);
        var indices = Enumerable.Range(1, 96).ToArray();
        var reader = indices.Select(i => (3 * ((i - 1) / 6 + 1) + i + i / 4) % 5).ToArray();
        var groups = GroupIndex.Create(Series.Create(reader, name: "reader"), [0, 1, 2, 3, 4]);
        double[] shifts = [-1, 0.5, -0.2, 1.3, -0.6];
        var z = indices.Select(i => Math.Sin(i * 0.83)).ToArray();
        var x = indices.Select(i => school.Design[i - 1, 1]).ToArray();
        var score = ((GaussianResponse)school.Response).Values.ToArray();
        for (var i = 0; i < score.Length; i++)
        {
            score[i] += 0.6 * z[i] + shifts[reader[i]];
        }

        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous("z", z).Build();
        return new RegressionSpec(design, Response.Gaussian(score), Link.Identity, school.Offset)
            .WithVarying(school.Varying[0].Groups, school.Design, Covariance.Unstructured)
            .WithVarying(groups, new DesignMatrixBuilder(96).Intercept().Build());
    }

    private static RegressionSpec Schools(Family family, Covariance covariance = Covariance.Unstructured,
        double predictorScale = 1, bool varyingSlope = true)
    {
        double[] pattern = [-2, -1, 0, 0, 1, 2];
        var x = new double[96];
        var eta = new double[96];
        var shift = new double[96];
        var keys = new int[96];
        for (var row = 0; row < x.Length; row++)
        {
            var i = row + 1;
            var g = row / 6 + 1;
            keys[row] = g;
            x[row] = pattern[row % 6];
            shift[row] = 0.15 * Math.Cos(i * 1.1);
            var effect = 0.9 * Math.Sin(g * 1.7) + x[row] * (0.2 * Math.Sin(g * 1.7) + 0.35 * Math.Cos(g * 0.9));
            var noise = 0.4 * Math.Sin(i * 2.3) + 0.2 * Math.Cos(i * 0.7);
            eta[row] = 0.4 * x[row] + effect + noise + shift[row];
        }

        // Change the units of the design only. Keep the response, offsets and group keys fixed.
        for (var i = 0; i < x.Length; i++)
        {
            x[i] *= predictorScale;
        }

        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();
        var offset = Offset.Fixed(shift);
        var spec = family switch
        {
            Family.Gaussian => new RegressionSpec(design, Response.Gaussian(eta.Select(v => 3 + v).ToArray()), Link.Identity, offset),
            Family.Binomial => new RegressionSpec(design,
                Response.Binomial(eta.Select(v => (int)Math.Round(20 / (1 + Math.Exp(0.3 - v)))).ToArray(), 20), Link.Logit, offset),
            _ => new RegressionSpec(design,
                Response.Poisson(eta.Select(v => (int)Math.Round(Math.Exp(v + 1.2))).ToArray()), Link.Log, offset),
        };
        var local = varyingSlope ? design : new DesignMatrixBuilder(keys.Length).Intercept().Build();
        return spec.WithVarying(Groups(keys), local, covariance);
    }
}
