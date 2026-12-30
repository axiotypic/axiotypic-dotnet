// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.GaussianProcesses;
using static Axiotypic.MachineLearning.GaussianProcesses.DenseSystem;

namespace Axiotypic.MachineLearning.GaussianProcesses;

public sealed class EstimatedLengthScaleTests
{
    // Ten sites in the plane. The responses vary smoothly over a distance of one or two.
    private static readonly double[] s_x =
        [0, 0.2, 0.7, 1.9, 1.1, 0.4, 1.8, 2.6, 2.3, 1.2, 2.9, 0.1, 3.4, 2.2, 0.3, 3.1, 1.5, 3.3, 3.8, 0.9];
    private static readonly double[] s_y = [0.4, 1.3, 1.1, 0.6, 0.2, 0.5, -0.9, -0.3, 1, -1.2];
    private static readonly double[] s_queries = [0, 0.2, 1.4, 1.4, 6, -2];
    private static readonly double[] s_grid = [0, 1, 2, 3, 4, 5, 6, 7];
    private const double Noise = 0.05;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Both kernels have the covariance ½ between the two rows, so A = [1.5, 0.5; 0.5, 1.5]. Its inverse has −¼ off the
    // diagonal, and α = A⁻¹y = [1, −1]. The derivative (α₀α₁ + ¼) D is −¾ D. Here D = (d/ℓ)² ½ = ln 2 for the squared
    // exponential kernel, and D = (d/ℓ) ½ = ½ ln 2 for the exponential one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SlopeAtTwoPointsMatchesTheExactValue(bool squared)
    {
        var start = squared ? 1 / Math.Sqrt(2 * Math.Log(2)) : 1 / Math.Log(2);
        var estimate = Slope(Create(squared, 1, start), 0.5, null, Rows(1, 0, 1), [1, -1]);
        Assert.Equal(0.75 * Math.Log(2) * (squared ? 1 : 0.5), estimate, 1e-14);
    }

    // The slope of the log marginal likelihood in log(ℓ), against a central difference of two fixed fits with a step of
    // 1e-4 and no jitter. The error of the difference is about the third derivative times 2e-9, and rounding adds about
    // 1e-10. The tolerance allows a third derivative of several hundred. Every slope is more than 10,000 times larger.
    [Theory]
    [InlineData(true, 1, false)]
    [InlineData(true, 2, false)]
    [InlineData(true, 2, true)]
    [InlineData(false, 1, false)]
    [InlineData(false, 2, false)]
    [InlineData(false, 2, true)]
    public void SlopeMatchesCentralDifferencesOfFixedFits(bool squared, int columns, bool withTrend)
    {
        const double step = 1e-4;
        const double tolerance = 1e-6;
        var x = columns == 1 ? Rows(1, [.. s_x.Where((_, i) => i % 2 == 0)]) : Rows(2, s_x);
        var trend = withTrend ? LinearTrend.Independent([0.5, 0, -0.3], [2, 0.4, 0]) : null;
        foreach (var length in new[] { 0.5, 3 })
        {
            var actual = Slope(Create(squared, 1.4, length), Noise, trend, x, s_y);
            var expected = (Fixed(step) - Fixed(-step)) / (2 * step);
            Assert.True(Math.Abs(expected) > 0.01, $"The slope {expected} at {length} is too small to test.");
            Assert.Equal(Math.Abs(expected), actual, tolerance);

            double Fixed(double offset) =>
                Exact(Create(squared, 1.4, length * Math.Exp(offset)), Noise, trend).Fit(x, s_y, cancellationToken: Token)
                    .LogMarginalLikelihood;
        }
    }

    // The reference builds the covariance and its determinant with no code from the library, then narrows an interval
    // around the highest of 200 points by golden section. The curve is flat at its peak, so rounding in the likelihood,
    // about 1e-14, limits the reference to about 1e-7 in log(ℓ). The slope tolerance of 1e-6 moves our peak by less.
    // From a start of 6, the second trial is at 0.005, where rows are independent and the slope is exactly zero.
    [Theory]
    [InlineData(true, 0.4)]
    [InlineData(true, 1)]
    [InlineData(true, 6)]
    [InlineData(false, 0.4)]
    [InlineData(false, 1)]
    [InlineData(false, 20)]
    public void SearchReachesTheMaximumOfADirectSearch(bool squared, double start)
    {
        var low = Math.Log(0.1);
        var step = Math.Log(1000) / 199;
        var best = Enumerable.Range(0, 200).MaxBy(i => Likelihood(low + i * step));
        Assert.InRange(best, 1, 198);
        var (left, right) = (low + (best - 1) * step, low + (best + 1) * step);
        var ratio = (Math.Sqrt(5) - 1) / 2;
        while (right - left > 1e-9)
        {
            var (a, b) = (right - ratio * (right - left), left + ratio * (right - left));
            (left, right) = Likelihood(a) > Likelihood(b) ? (left, b) : (a, right);
        }

        var peak = 0.5 * (left + right);
        var estimate = Estimate(Create(squared, 1.4, start)).Fit(Rows(2, s_x), s_y, cancellationToken: Token)
            .LengthScaleEstimate!;
        Assert.True(estimate.Converged);
        Assert.Equal(SolverStatus.Converged, estimate.Status);
        Assert.Equal(start, estimate.InitialLengthScale);
        Assert.Equal(Likelihood(Math.Log(start)), estimate.InitialLogMarginalLikelihood, 1e-10);
        Assert.Equal(Likelihood(peak), estimate.LogMarginalLikelihood, 1e-10);
        Assert.Equal(peak, Math.Log(estimate.LengthScale), 1e-6);
        Assert.InRange(estimate.GradientNorm, 0, 1e-6);
        Assert.InRange(estimate.Iterations, 1, estimate.Factorizations - 1);

        double Likelihood(double logLength)
        {
            var length = Math.Exp(logLength);
            var matrix = Matrix(s_y.Length, s_y.Length, (i, j) =>
            {
                var distance = Math.Sqrt(Math.Pow(s_x[2 * i] - s_x[2 * j], 2) + Math.Pow(s_x[2 * i + 1] - s_x[2 * j + 1], 2));
                var ratio = distance / length;
                return 1.4 * Math.Exp(squared ? -0.5 * ratio * ratio : -ratio) + (i == j ? Noise : 0);
            });
            var (weights, logDeterminant) = Eliminate(matrix, s_y);
            return -0.5 * (Dot(s_y, weights) + logDeterminant + s_y.Length * Math.Log(2 * Math.PI));
        }
    }

    // The last limit stops the search inside its first step, so the fit has to go back to the start.
    [Theory]
    [InlineData(true, false, 10000)]
    [InlineData(false, false, 10000)]
    [InlineData(true, true, 10000)]
    [InlineData(true, false, 2)]
    public void FittedModelHasTheBitsOfAFixedFit(bool squared, bool withTrend, int evaluations)
    {
        var trend = withTrend ? LinearTrend.Independent([0.5, 0, -0.3], [2, 0.4, 0]) : null;
        var x = Rows(2, s_x);
        var queries = Rows(2, s_queries);
        var options = new LbfgsOptions { MaxEvaluations = evaluations };
        var model = GaussianProcessRegressors.EstimatedLengthScale(Create(squared, 1.4, 0.4), Noise, trend, options)
            .Fit(x, s_y, cancellationToken: Token);
        var estimate = model.LengthScaleEstimate!;
        Assert.Equal(evaluations > 2, estimate.Converged);
        var expected = Exact(Create(squared, 1.4, estimate.LengthScale), Noise, trend)
            .Fit(x, s_y, cancellationToken: Token);

        Assert.Null(expected.LengthScaleEstimate);
        Assert.Same(trend, model.Trend);
        Assert.Equal(Noise, model.NoiseVariance);
        Assert.Equal(expected.LogMarginalLikelihood, model.LogMarginalLikelihood);
        Assert.Equal(expected.LogMarginalLikelihood, estimate.LogMarginalLikelihood);
        Assert.Equal(expected.Predict(queries), model.Predict(queries));
        Same(expected.PredictLatent(queries, Token), model.PredictLatent(queries, Token));
        Same(expected.PredictObservations(queries, Token), model.PredictObservations(queries, Token));
        Assert.Equal(Joint(expected), Joint(model));

        double[] Joint(ExactGaussianProcessModel fitted)
        {
            var covariance = fitted.PredictJointLatent(queries, Token).Covariance;
            var values = new double[(int)covariance.FlattenedLength];
            covariance.FlattenTo(values);
            return values;
        }

        static void Same(GaussianMarginals expected, GaussianMarginals actual)
        {
            Assert.Equal(expected.Mean, actual.Mean);
            Assert.Equal(expected.Variance, actual.Variance);
        }
    }

    [Fact]
    public void SearchStopsAtItsLimits()
    {
        var x = Rows(2, s_x);
        var start = Create(true, 1.4, 0.4);
        var once = Report(new LbfgsOptions { MaxIterations = 1 });
        Assert.Equal(SolverStatus.IterationLimit, once.Status);
        Assert.False(once.Converged);
        Assert.Equal(1, once.Iterations);
        Assert.True(once.LogMarginalLikelihood > once.InitialLogMarginalLikelihood);
        Assert.True(once.GradientNorm > 1e-6);

        var first = Report(new LbfgsOptions { MaxEvaluations = 1 });
        Assert.Equal(SolverStatus.EvaluationLimit, first.Status);
        Assert.False(first.Converged);
        Assert.Equal(0, first.Iterations);
        Assert.Equal(1, first.Factorizations);
        Assert.Equal(0.4, first.LengthScale);
        Assert.Equal(first.InitialLogMarginalLikelihood, first.LogMarginalLikelihood);

        // The second trial starts a step that the limit cuts off, and the third factorization goes back to the start.
        var second = Report(new LbfgsOptions { MaxEvaluations = 2 });
        Assert.Equal(SolverStatus.EvaluationLimit, second.Status);
        Assert.Equal(3, second.Factorizations);
        Assert.Equal(0.4, second.LengthScale);
        Assert.Equal(first.GradientNorm, second.GradientNorm);

        LengthScaleEstimate Report(LbfgsOptions options)
        {
            var count = 0;
            var estimate = GaussianProcessRegressors.EstimatedLengthScale(start, Noise, options: options)
                .Fit(x, s_y, number => count = number, Token).LengthScaleEstimate!;
            Assert.Equal(count, estimate.Factorizations);
            return estimate;
        }
    }

    [Fact]
    public void SearchReportsThatItCannotClimbAnyFurther()
    {
        // The likelihood of equal responses without noise keeps rising with the length scale, and more steeply. It rises
        // until the training covariance is singular to working precision, so no step ends on a gentler slope.
        var y = Enumerable.Repeat(1.0, s_grid.Length).ToArray();
        var x = Rows(1, s_grid);
        Assert.Throws<InvalidOperationException>(() => Exact(Create(true, 1, 100), 0).Fit(x, y, cancellationToken: Token));

        var model = GaussianProcessRegressors.EstimatedLengthScale(Create(true, 1, 1), 0)
            .Fit(x, y, cancellationToken: Token);
        var estimate = model.LengthScaleEstimate!;
        Assert.Equal(SolverStatus.LineSearchFailed, estimate.Status);
        Assert.False(estimate.Converged);
        Assert.Equal(0, estimate.Iterations);
        Assert.Equal(1, estimate.LengthScale);
        Assert.True(estimate.GradientNorm > 1);
        Assert.Equal(Exact(Create(true, 1, 1), 0).Fit(x, y, cancellationToken: Token).Predict(Rows(1, 2.5)),
            model.Predict(Rows(1, 2.5)));
    }

    [Fact]
    public void SearchTakesAShorterStepWhenATrialCannotBeFactorized()
    {
        // The first trial is e times the start. Rounding in the derivative without noise is up to about 1e-3 here.
        var grid = Enumerable.Range(0, 12).Select(i => (double)i).ToArray();
        var (x, y) = (Rows(1, grid), grid.Select(Math.Sin).ToArray());
        Assert.Throws<InvalidOperationException>(() =>
            Exact(Create(true, 1, 1.8 * Math.E), 0).Fit(x, y, cancellationToken: Token));

        var estimate = GaussianProcessRegressors.EstimatedLengthScale(Create(true, 1, 1.8), 0,
            options: new LbfgsOptions { GradientTolerance = 0.01 }).Fit(x, y, cancellationToken: Token)
            .LengthScaleEstimate!;
        Assert.True(estimate.Converged);
        Assert.True(estimate.Iterations > 0);
        Assert.InRange(estimate.LengthScale, 2.2, 2.3);
        Assert.True(estimate.LogMarginalLikelihood > estimate.InitialLogMarginalLikelihood);
    }

    // The likelihood of alternating responses is highest when the rows are independent, so it has no peak at a positive
    // length scale. The search has to follow it down to where it is flat, although it rejects a jump to there.
    [Fact]
    public void SearchConvergesWhenTheResponsesFavorIndependentRows()
    {
        var y = s_grid.Select(value => value % 2 == 0 ? 1.0 : -1).ToArray();
        var estimate = GaussianProcessRegressors.EstimatedLengthScale(Create(true, 1, 1), 0.1)
            .Fit(Rows(1, s_grid), y, cancellationToken: Token).LengthScaleEstimate!;
        Assert.True(estimate.Converged);
        Assert.InRange(estimate.LengthScale, 0, 0.25);
        var independent = -0.5 * y.Length * (1 / 1.1 + Math.Log(2 * Math.PI * 1.1));
        Assert.Equal(independent, estimate.LogMarginalLikelihood, 1e-6);
    }

    // A flat likelihood passes the test for convergence. The documentation tells the reader to look for this.
    [Fact]
    public void StartFarShorterThanTheRowSpacingStaysWhereItIs()
    {
        var (x, y) = (Rows(1, s_grid), s_grid.Select(Math.Sin).ToArray());
        var stuck = Estimate(Create(true, 1, 0.05)).Fit(x, y, cancellationToken: Token).LengthScaleEstimate!;
        Assert.True(stuck.Converged);
        Assert.Equal(0, stuck.Iterations);
        Assert.Equal(0.05, stuck.LengthScale);

        var better = Estimate(Create(true, 1, 1)).Fit(x, y, cancellationToken: Token).LengthScaleEstimate!;
        Assert.True(better.LogMarginalLikelihood > stuck.LogMarginalLikelihood + 1);
    }

    [Fact]
    public void SearchDoesNotDependOnTheUnitsOfTheFeatures()
    {
        // A power of two leaves every ratio of distance to length scale with the same bits.
        var original = Estimate(Create(true, 1.4, 0.4)).Fit(Rows(2, s_x), s_y, cancellationToken: Token)
            .LengthScaleEstimate!;
        var scaled = Estimate(Create(true, 1.4, 0.4 * 4096))
            .Fit(Rows(2, [.. s_x.Select(value => 4096 * value)]), s_y, cancellationToken: Token).LengthScaleEstimate!;
        Assert.Equal(4096 * original.LengthScale, scaled.LengthScale);
        Assert.Equal(original.LogMarginalLikelihood, scaled.LogMarginalLikelihood);
        Assert.Equal(original.GradientNorm, scaled.GradientNorm);
        Assert.Equal(original.Factorizations, scaled.Factorizations);
    }

    [Fact]
    public void SearchReadsAViewWithGapsLikeTheDenseMatrix()
    {
        var padded = Enumerable.Range(0, s_y.Length).SelectMany(i => new[] { s_x[2 * i], s_x[2 * i + 1], double.NaN });
        var view = new ReadOnlyTensorSpan<double>(padded.ToArray(), [s_y.Length, 2], [3, 1]);
        var plan = Estimate(Create(false, 1.4, 1));
        var expected = plan.Fit(Rows(2, s_x), s_y, cancellationToken: Token);
        var actual = plan.FitSpan(view, s_y, cancellationToken: Token);
        Assert.Equal(expected.LengthScaleEstimate!.LengthScale, actual.LengthScaleEstimate!.LengthScale);
        Assert.Equal(expected.Predict(Rows(2, s_queries)), actual.Predict(Rows(2, s_queries)));
    }

    [Fact]
    public void EachFoldEstimatesItsOwnLengthScale()
    {
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(Estimate(Create(true, 1.4, 1)));
        var result = Validation.CrossValidateWithModels(pipeline, Rows(2, s_x), s_y, Splits.KFold(2),
            new FitOptions { Seed = 7 }, Token);
        var estimates = result.FoldModels.Select(fold => fold.Model.LengthScaleEstimate!).ToArray();
        Assert.Equal(2, estimates.Length);
        Assert.All(estimates, estimate => Assert.True(estimate.Converged));
        Assert.NotEqual(estimates[0].LengthScale, estimates[1].LengthScale);
    }

    [Fact]
    public void CancellationStopsTheSearchBetweenTrials()
    {
        var plan = Estimate(Create(true, 1.4, 0.4));
        var x = Rows(2, s_x);
        var expected = plan.Fit(x, s_y, cancellationToken: Token).LengthScaleEstimate!;
        Assert.True(expected.Factorizations > 3);
        foreach (var last in new[] { 1, 3, expected.Factorizations })
        {
            using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var reached = 0;
            var error = Assert.Throws<OperationCanceledException>(() => plan.Fit(x, s_y, number =>
            {
                reached = number;
                if (number == last)
                {
                    source.Cancel();
                }
            }, source.Token));
            Assert.Equal(source.Token, error.CancellationToken);
            Assert.Equal(last, reached);
        }

        Assert.Throws<OperationCanceledException>(() => plan.Fit(x, s_y, cancellationToken: new(canceled: true)));
        Assert.Equal(expected.LengthScale, plan.Fit(x, s_y, cancellationToken: Token).LengthScaleEstimate!.LengthScale);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void StartMustBePositiveAndFinite(double start)
    {
        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => Estimate(Create(true, 1, start)));
        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => Estimate(Create(false, 1, start)));
    }

    [Fact]
    public void ConfigurationIsChecked()
    {
        Assert.Throws<ArgumentNullException>("initialKernel", () => Estimate(null!));
        var kernel = Create(true, 1, 1);
        Kernel[] unsupported = [Kernels.Constant(1), Kernels.Linear(1), kernel + Kernels.Constant(1),
            kernel * Create(false, 1, 1), Create(true, 0, 1), Create(false, 0, 1)];
        Assert.All(unsupported, other => Assert.Throws<ArgumentException>("initialKernel", () => Estimate(other)));
        foreach (var noise in new[] { -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("noiseVariance",
                () => GaussianProcessRegressors.EstimatedLengthScale(kernel, noise));
        }

        LbfgsOptions[] invalid = [new() { GradientTolerance = -1 }, new() { GradientTolerance = double.NaN },
            new() { MaxIterations = 0 }, new() { MaxEvaluations = 0 }];
        Assert.All(invalid, limits => Assert.Throws<ArgumentOutOfRangeException>("options",
            () => GaussianProcessRegressors.EstimatedLengthScale(kernel, Noise, options: limits)));

        var trend = LinearTrend.Independent([0, 0], [1, 1]);
        var chosen = new LbfgsOptions { MaxIterations = 3 };
        var plan = GaussianProcessRegressors.EstimatedLengthScale(kernel, Noise, trend, chosen);
        Assert.Same(kernel, plan.InitialKernel);
        Assert.Equal(Noise, plan.NoiseVariance);
        Assert.Same(trend, plan.Trend);
        Assert.Same(chosen, plan.Options);
        Assert.Equal(new LbfgsOptions(), Estimate(kernel).Options);
    }

    [Fact]
    public void AFitThatCannotStartThrows()
    {
        var kernel = Create(true, 1, 1);
        var trend = LinearTrend.Independent([0, 0], [1, 1]);
        Assert.Throws<ArgumentException>("features", () => GaussianProcessRegressors
            .EstimatedLengthScale(kernel, Noise, trend).Fit(Rows(2, s_x), s_y, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => Estimate(kernel).Fit(Rows(2, s_x), [1, 2], cancellationToken: Token));

        // Repeated rows without noise are singular at every length scale, so there is no fit to return.
        var count = 0;
        var singular = Assert.Throws<InvalidOperationException>(() => GaussianProcessRegressors
            .EstimatedLengthScale(kernel, 0).Fit(Rows(1, 0, 0), [1, 1], number => count = number, Token));
        Assert.Equal(1, count);
        Assert.Equal(Assert.Throws<InvalidOperationException>(() =>
            Exact(kernel, 0).Fit(Rows(1, 0, 0), [1, 1], cancellationToken: Token)).Message, singular.Message);
        Assert.Throws<OverflowException>(() =>
            Estimate(kernel).Fit(Rows(1, 0, 1), [1e200, 0], cancellationToken: Token));
    }

    private static Kernel Create(bool squared, double variance, double lengthScale) => squared
        ? Kernels.SquaredExponential(variance, lengthScale) : Kernels.Exponential(variance, lengthScale);

    private static EstimatedLengthScaleGaussianProcessRegressor Estimate(Kernel start) =>
        GaussianProcessRegressors.EstimatedLengthScale(start, Noise);

    private static ExactGaussianProcessRegressor Exact(Kernel kernel, double noise, LinearTrend? trend = null) =>
        trend is null ? GaussianProcessRegressors.Exact(kernel, noise) : GaussianProcessRegressors.Exact(kernel, noise, trend);

    // A search that may evaluate only its start reports the absolute slope there.
    private static double Slope(Kernel start, double noise, LinearTrend? trend, Tensor<double> x, double[] y) =>
        GaussianProcessRegressors.EstimatedLengthScale(start, noise, trend, new LbfgsOptions { MaxEvaluations = 1 })
            .Fit(x, y, cancellationToken: Token).LengthScaleEstimate!.GradientNorm;
}
