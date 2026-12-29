// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>
/// A smooth kernel with little noise makes every prediction refine its result from the exact training covariances.
/// </summary>
public sealed class TrainingCovariancesTests
{
    private const int Rows = 24;
    private const int Pairs = Rows * (Rows + 1) / 2;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SingleQueryStopsInsideItsFirstCorrection(bool meanOnly)
    {
        // With less noise the mean alone needs refinement. Otherwise the variance needs it first.
        var model = Fit(Kernels.SquaredExponential(1, 0.3), meanOnly ? 1e-10 : 1e-8);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        model.Covariances.Evaluating = pair =>
        {
            if (pair == 5)
            {
                stop.Cancel();
            }
        };

        var query = Column(0.31);
        var error = Assert.Throws<OperationCanceledException>(() =>
        {
            if (meanOnly)
            {
                _ = model.Predict(query, stop.Token);
            }
            else
            {
                _ = model.PredictLatent(query, stop.Token);
            }
        });

        Assert.Equal(stop.Token, error.CancellationToken);
        // Pair five is in the third row. Stop before evaluating the diagonal of that row.
        Assert.Equal(5, model.Covariances.Evaluations);
    }

    [Fact]
    public void ANewPredictionCanReuseBothBuffersAfterCancellation()
    {
        var model = Fit(Kernels.SquaredExponential(1, 0.3), 1e-8);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var query = Column(0.31, 0.52);
        double[] means = [double.NaN, double.NaN];
        double[] variances = [double.NaN, double.NaN];
        model.Covariances.Evaluating = _ => stop.Cancel();

        var error = Assert.Throws<OperationCanceledException>(() =>
            model.PredictObservationsInto(query, means, variances, stop.Token));
        Assert.Equal(stop.Token, error.CancellationToken);

        // No part of the canceled output is safe to read. Refill the same buffers with a fresh token.
        model.Covariances.Evaluating = null;
        var expected = model.PredictObservations(query, Token);
        var count = model.PredictObservationsInto(query, means, variances, Token);
        Assert.Equal(expected.ClampedVarianceCount, count);
        Assert.Equal(expected.Mean, means);
        Assert.Equal(expected.Variance, variances);
    }

    [Fact]
    public async Task CancelingOneJointPredictionLeavesTheCacheUsableByAnother()
    {
        var kernel = Kernels.SquaredExponential(1, 0.3);
        var model = Fit(kernel, 1e-8);
        var query = Column(0.31, 0.52);
        var expected = Fit(kernel, 1e-8).PredictJointLatent(query, Token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var resume = new ManualResetEventSlim();
        Task<JointGaussianPrediction>? second = null;
        model.Covariances.Evaluating = pair =>
        {
            if (pair == 5)
            {
                // Hold the first reader until a second one arrives. Do not take the second reader's thread from the
                // pool, because other tests can keep the pool busy.
                second = Task.Factory.StartNew(() => model.PredictJointLatent(query, Token), Token,
                    TaskCreationOptions.LongRunning, TaskScheduler.Default);
                Assert.True(resume.Wait(TimeSpan.FromSeconds(10), Token));
            }
            else if (pair == 6)
            {
                // The second reader has reached the same partly populated table.
                stop.Cancel();
                resume.Set();
            }
        };

        var error = Assert.Throws<OperationCanceledException>(() => model.PredictJointLatent(query, stop.Token));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.NotNull(second);
        Check(await second.ConfigureAwait(true));
        Check(model.PredictJointLatent(query, Token));

        void Check(JointGaussianPrediction actual)
        {
            Assert.Equal(expected.Mean.ToArray(), actual.Mean.ToArray());
            for (var i = 0; i < expected.Mean.Length; i++)
            {
                for (var j = 0; j < expected.Mean.Length; j++)
                {
                    Assert.Equal(expected.Covariance[i, j], actual.Covariance[i, j]);
                }
            }
        }
    }

    [Theory]
    [InlineData(1e-4, 2.4862461550993277e-05, 2.4624320725159535e-05, 4.475669176965933e-05)]
    [InlineData(1e-6, 3.1102359445327497e-07, 2.9637835600262954e-07, 5.245536696054911e-07)]
    public void NoiseThatLimitsRoundingErrorsMakesExactVariancesUnnecessary(double noise, double first, double second,
        double third)
    {
        // The expected variances were solved with 300 bits in python-flint. No mean is close to zero, so none needs
        // the training covariances either.
        var model = Fit(Kernels.SquaredExponential(1, 0.3), noise);
        var variances = model.PredictLatent(Column(0.31, 0.6, 0.98), Token).Variance;
        Assert.Equal(0, model.Covariances.Evaluations);
        Assert.Equal(first, variances[0], first * 1e-8);
        Assert.Equal(second, variances[1], second * 1e-8);
        Assert.Equal(third, variances[2], third * 1e-8);
    }

    [Fact]
    public void LaterQueriesReuseTheCovariancesOfTheFirst()
    {
        var model = Fit(Kernels.SquaredExponential(1, 0.3));
        Assert.Equal(0, model.Covariances.Evaluations);
        _ = model.PredictLatent(Column(0.31), Token);
        Assert.Equal(Pairs, model.Covariances.Evaluations);

        _ = model.PredictLatent(Column(0.52, 0.77), Token);
        _ = model.Predict(Column(0.12));
        _ = model.PredictObservations(Column(0.98), Token);
        _ = model.PredictJointLatent(Column(0.44, 0.45, 2.5), Token);
        Assert.Equal(Pairs, model.Covariances.Evaluations);
    }

    [Fact]
    public void AQueryThatNeedsMorePrecisionEvaluatesThePairsOnceMore()
    {
        // A distant query has a large prior variance, which amplifies errors in the training covariances.
        var kernel = Kernels.Linear(1) + Kernels.SquaredExponential(1, 0.3);
        var model = Fit(kernel);
        var near = Bits(model.PredictLatent(Column(0.31), Token));
        Assert.Equal(Pairs, model.Covariances.Evaluations);
        var far = Column(1e60);
        Assert.Equal(Bits(Fit(kernel).PredictLatent(far, Token)), Bits(model.PredictLatent(far, Token)));
        Assert.Equal(2 * Pairs, model.Covariances.Evaluations);

        // The more precise entries also serve the queries that need less.
        Assert.Equal(near, Bits(model.PredictLatent(Column(0.31), Token)));
        Assert.Equal(2 * Pairs, model.Covariances.Evaluations);
    }

    [Fact]
    public void PairsOfAJointPredictionShareTheCorrectionsOfTheirQueries()
    {
        // The posterior correlations of these queries range down to about 2^-67, so most pairs need higher precision.
        // A model that keeps no covariances evaluates all of them once for each correction.
        var model = Fit(Kernels.SquaredExponential(1, 0.02));
        model.Covariances.ByteLimit = 0;
        var queries = Enumerable.Range(0, 12).Select(i => 0.03 + 0.08 * i).ToArray();
        _ = model.PredictJointLatent(Column(queries), Token);
        Assert.InRange(model.Covariances.Evaluations / Pairs, 1, 3 * queries.Length);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public async Task ConcurrentPredictionsMatchASequentialRun()
    {
        // The magnitudes make some queries ask for more precision while others are running.
        var kernel = Kernels.Linear(1) + Kernels.SquaredExponential(1, 0.3);
        var queries = Enumerable.Range(0, 48).Select(i => Column(i / 48.0, Math.ScaleB(1 + i / 48.0, i % 8 * 25))).ToArray();
        var sequential = Fit(kernel);
        var expected = queries.Select(query => Bits(sequential.PredictLatent(query))).ToArray();

        for (var repeat = 0; repeat < 4; repeat++)
        {
            var model = Fit(kernel);
            var actual = new long[queries.Length][];
            using var start = new Barrier(8);
            var threads = Enumerable.Range(0, 8).Select(worker => Task.Factory.StartNew(() =>
            {
                start.SignalAndWait(Token);
                for (var i = worker; i < queries.Length; i += 8)
                {
                    actual[i] = Bits(model.PredictLatent(queries[i]));
                }
            }, Token, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
            await Task.WhenAll(threads);
            Assert.Equal(expected, actual);
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(0)]
    [InlineData(20_000)]
    public void AModelAboveTheLimitEvaluatesTheRestAgain(int limit)
    {
        var kernel = Kernels.SquaredExponential(1, 0.3);
        var query = Column(0.31, 0.52);
        var limited = Fit(kernel);
        limited.Covariances.ByteLimit = limit;
        Assert.Equal(Bits(Fit(kernel).PredictLatent(query, Token)), Bits(limited.PredictLatent(query, Token)));

        // A model that keeps nothing evaluates every pair again. The larger limit holds some of them, but not most.
        var nothingKept = Fit(kernel);
        nothingKept.Covariances.ByteLimit = 0;
        var every = LaterEvaluations(nothingKept);
        var again = LaterEvaluations(limited);
        if (limit == 0)
        {
            Assert.Equal(every, again);
        }
        else
        {
            Assert.InRange(again, 1, every * 4 / 5);
        }

        long LaterEvaluations(ExactGaussianProcessModel model)
        {
            _ = model.PredictLatent(query);
            var before = model.Covariances.Evaluations;
            _ = model.PredictLatent(Column(0.31));
            return model.Covariances.Evaluations - before;
        }
    }

    private static ExactGaussianProcessModel Fit(Kernel kernel, double noiseVariance = 1e-10)
    {
        var x = Enumerable.Range(0, Rows).Select(i => i / (Rows - 1.0)).ToArray();
        var y = Array.ConvertAll(x, value => Math.Sin(6 * value));
        return GaussianProcessRegressors.Exact(kernel, noiseVariance).Fit(Column(x), y, cancellationToken: Token);
    }

    private static Tensor<double> Column(params double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static long[] Bits(GaussianMarginals result) =>
        Array.ConvertAll([.. result.Mean, .. result.Variance], BitConverter.DoubleToInt64Bits);
}
