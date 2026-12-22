// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modelling;
using static Axiotypic.Modelling.Formulas.SeriesFormula;
using static Axiotypic.Numerics.Regression.GeneralizedLinearMixedModel;

namespace Axiotypic.Numerics.Regression;

public sealed class MixedModelTests
{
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
        var fit = Fit(spec, method, tolerance: 1e-9);

        Success(fit);
        Assert.Same(spec, fit.Specification);
        Assert.Same(design.Schema, fit.Coefficients.Schema);
        Assert.Equal(4, fit.Coefficients[0], 9);
        Assert.Equal(1, fit.Dispersion, 8);
        Assert.Equal(uncertainty, fit.Covariance[0, 0], 8);
        var block = Assert.Single(fit.Varying);
        Assert.Equal(variance, block.Covariance[0, 0], 7);
        var shrinkage = variance / (variance + 1.0 / 3);
        Assert.Equal(-3 * shrinkage, block.Modes[2, 0], 8);
        Assert.Equal(0, block.Modes[4, 0]);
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
    [InlineData(MixedModelMethod.RestrictedMaximumLikelihood, -75.537437516514, 0.439792818, 0.088932087,
        0.097358790, 0.784780231, 0.320608356, 2.434753317, 0.028708258)]
    [InlineData(MixedModelMethod.MaximumLikelihood, -74.753831922841, 0.411084490, 0.082641101,
        0, 0.773454595, 0.303157836, 2.458328720, 0.026913988)]
    public void GaussianSlopesMatchLmer(MixedModelMethod method, double likelihood, double v0, double v1,
        double covariance, double a, double b, double fitted, double uncertainty)
    {
        var spec = Schools(Family.Gaussian, covariance == 0 ? Covariance.Diagonal : Covariance.Unstructured);
        var fit = Fit(spec, method);
        Success(fit);
        Assert.False(fit.IsSingular);
        Assert.Equal(likelihood, fit.LogLikelihood, 8);
        Assert.Equal(0.117235875, fit.Dispersion, 6);
        Assert.Equal(3.059087163, fit.Coefficients[0], 8);
        Assert.Equal(0.417968392, fit.Coefficients[1], 8);
        Assert.Equal(uncertainty, fit.Covariance[0, 0], 6);
        var effects = fit.Varying[0];
        Assert.Equal(v0, effects.Covariance[0, 0], 6);
        Assert.Equal(v1, effects.Covariance[1, 1], 6);
        Assert.Equal(covariance, effects.Covariance[1, 0], 6);
        Assert.Equal(a, effects.Modes[0, 0], 6);
        Assert.Equal(b, effects.Modes[0, 1], 6);
        Assert.Equal(fitted, fit.FittedValues[0], 6);
        Assert.Throws<ArgumentException>(() => fit.PredictPopulationMean(spec.Design));
        var other = spec.SelectRows([1, 0]);
        var local = effects.ForRows(other.Varying[0].Design, other.Varying[0].Groups);
        var predictions = fit.PredictMean(other.Design, [local], other.Offset);
        Assert.Equal(fit.FittedValues[0], predictions[1]);
        var swapped = spec.SelectRows([0, 1]);
        Assert.Throws<ArgumentException>(() => fit.PredictMean(swapped.Design, [local], swapped.Offset));
    }

    [Theory]
    [InlineData(Family.Binomial, -215.189571178, -0.221657998, 0.393364520, 0.379346335, 0.073866974,
        0.096505616, 0.702094250, 0.285145687, 0.308200688, 0.026184797)]
    [InlineData(Family.Poisson, -214.694913196, 1.338879540, 0.425418974, 0.330436078, 0.062038338,
        0.105597299, 0.762755984, 0.444288307, 1.537657848, 0.023881898)]
    public void LaplaceSlopesMatchGlmer(Family family, double likelihood, double intercept, double slope,
        double v0, double v1, double covariance, double a, double b, double fitted, double uncertainty)
    {
        var spec = Schools(family);
        var fit = Fit(spec);
        Success(fit);
        Assert.Equal(MixedModelMethod.Laplace, fit.Method);
        Assert.Equal(1, fit.Dispersion);
        Assert.Equal(likelihood, fit.LogLikelihood, 6);
        // glmer uses a separate derivative-free search and inner convergence test.
        Close(intercept, fit.Coefficients[0]);
        Close(slope, fit.Coefficients[1]);
        Close(uncertainty, fit.Covariance[0, 0]);
        var effects = fit.Varying[0];
        Close(v0, effects.Covariance[0, 0]);
        Close(v1, effects.Covariance[1, 1]);
        Close(covariance, effects.Covariance[1, 0]);
        Close(a, effects.Modes[0, 0]);
        Close(b, effects.Modes[0, 1]);
        Close(fitted, fit.FittedValues[0]);
        var observed = spec.Response is BinomialResponse counts
            ? counts.Successes[0] / 20.0 : ((PoissonResponse)spec.Response).Counts[0];
        Assert.Equal(observed - fit.FittedValues[0], fit.Residuals[0]);
        Assert.Throws<ArgumentException>(() => Fit(spec, MixedModelMethod.MaximumLikelihood));

        static void Close(double expected, double actual) => Assert.InRange(actual, expected - 2e-5, expected + 2e-5);
    }

    [Fact]
    public void ZeroVarianceBoundaryIsAUsableSingularFit()
    {
        var design = new DesignMatrixBuilder(9).Intercept().Build();
        var groups = Groups([1, 1, 1, 2, 2, 2, 3, 3, 3]);
        var y = Response.Gaussian([1d, 2, 3, 2, 3, 1, 3, 2, 1]);
        var fit = Fit(new RegressionSpec(design, y, Link.Identity).WithVarying(groups, design));
        Success(fit);
        Assert.Equal(MixedModelMethod.RestrictedMaximumLikelihood, fit.Method);
        Assert.True(fit.IsSingular);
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
        var fit = Fit(spec, tolerance: 1e-8);
        Success(fit);
        Assert.Equal(10, fit.Coefficients[0], 8);
        Assert.Equal(4.0 / 3, fit.Dispersion, 7);
        Assert.Equal((40 - 4.0 / 3) / 6, fit.Varying[0].Covariance[0, 0], 6);
        Assert.Equal((32 - 4.0 / 3) / 8, fit.Varying[1].Covariance[0, 0], 6);
        var first = fit.Varying[0].ForRows(design, school);
        var second = fit.Varying[1].ForRows(design, reader);
        Assert.Equal(fit.FittedValues.ToArray(), fit.PredictMean(design, [first, second]));
        Assert.Throws<ArgumentException>(() => fit.PredictMean(design, [second, first]));
    }

    [Fact]
    public void SeparatedMissingAndRankDeficientInputsWithholdEstimates()
    {
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var groups = Groups([1, 1, 2, 2]);
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 5, 7]), Link.Identity);
        var missing = new DesignMatrixBuilder().Continuous<double>("x", [1, double.NaN, 2, 3]).Build();
        var deficient = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [1, 1, 1, 1]).Build();
        Assert.Equal(FitStatus.MissingData, Fit(spec.WithVarying(groups, missing)).Status);
        Assert.Equal(FitStatus.RankDeficient, Fit(spec.WithVarying(groups, deficient)).Status);
        var aliased = new RegressionSpec(deficient, spec.Response, Link.Identity).WithVarying(groups, design);
        Assert.Equal(FitStatus.RankDeficient, Fit(aliased).Status);

        var separated = new RegressionSpec(design, Response.Bernoulli([1, 1, 1, 1]), Link.Logit);
        Assert.Equal(FitStatus.Separated, Fit(separated.WithVarying(groups, design)).Status);
        var limited = Fit(Schools(Family.Poisson), maxIterations: 1);
        Assert.Equal(FitStatus.NotConverged, limited.Status);
        Assert.Equal(1, limited.Iterations);
        Assert.Throws<InvalidOperationException>(() => limited.Coefficients);
        Assert.Throws<InvalidOperationException>(() => limited.Varying);
        Assert.Throws<InvalidOperationException>(() => limited.LogLikelihood);
    }

    [Fact]
    public void RejectsInvalidMethodsSettingsAndUninformativeGroups()
    {
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 3, 4]), Link.Identity);
        Assert.Throws<ArgumentException>(() => Fit(spec));
        Assert.Throws<ArgumentException>(() => Fit(spec.WithVarying(Groups([1, 1, 1, 1]), design)));
        Assert.Throws<ArgumentException>(() => Fit(spec.WithVarying(Groups([1, 2, 3, 4]), design)));
        var mixed = spec.WithVarying(Groups([1, 1, 2, 2]), design);
        Assert.Throws<ArgumentException>(() => Fit(mixed, MixedModelMethod.Laplace));
        Assert.Throws<ArgumentException>(() => Fit(mixed, (MixedModelMethod)100));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fit(mixed, maxIterations: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Fit(mixed, tolerance: double.NaN));
    }

    [Fact]
    public void FormulaOmitsUnusedLevelsFromSolveAndRestoresDeclaredOrder()
    {
        var score = Series.Create([0d, 1, 2, 2, 3, 4, 4, 5, 6, 6, 7, 8], name: "score");
        var keys = new CategorySet<int>(Enumerable.Range(1, 50000).ToArray());
        var school = Series.Create([4, 4, 4, 100, 100, 100, 3, 3, 3, 50000, 50000, 50000], name: "school", categories: keys);
        var spec = Gaussian(score).On(Intercept + Varying(Intercept, school));
        var fit = Fit(spec, tolerance: 1e-9);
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
        var a = Fit(groupSpec);
        var b = Fit(binarySpec);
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

    [Theory]
    [InlineData(1.0)]
    [InlineData(100.0)]
    public void LocalUnitsDoNotHideAnInteriorVarianceMaximum(double scale)
    {
        // Within-group MS 1 and between-group MS 1.3 give a REML group variance of 0.1.
        var rows = Enumerable.Range(0, 12).ToArray();
        var groups = Groups(rows.Select(i => i / 3).ToArray());
        var y = rows.Select(i => (2 * (i / 3) - 3) * Math.Sqrt(1.3 / 20) + (i % 3 - 1)).ToArray();
        var population = new DesignMatrixBuilder(12).Intercept().Build();
        var local = new DesignMatrixBuilder().Continuous("x", Enumerable.Repeat(scale, 12).ToArray()).Build();
        var spec = new RegressionSpec(population, Response.Gaussian(y), Link.Identity).WithVarying(groups, local);
        var fit = Fit(spec);

        Success(fit);
        Assert.False(fit.IsSingular);
        Assert.Equal(1, fit.Dispersion, 6);
        Assert.Equal(0.1, fit.Varying[0].Covariance[0, 0] * scale * scale, 6);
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
        var fit = Fit(spec);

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
        var fit = Fit(spec);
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

    private static void Success(MixedModelFit fit)
    {
        Assert.True(fit.Status == FitStatus.Success,
            $"{fit.Status} after {fit.Iterations} iterations, projected gradient {fit.ProjectedGradientNorm}");
        Assert.InRange(fit.ProjectedGradientNorm, 0, 1e-6);
    }

    private static GroupIndex<int> Groups(int[] keys) =>
        GroupIndex.Create(Series.Create(keys, name: "school"), keys.Distinct().ToArray());

    private static RegressionSpec Schools(Family family, Covariance covariance = Covariance.Unstructured)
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
        return spec.WithVarying(Groups(keys), design, covariance);
    }
}
