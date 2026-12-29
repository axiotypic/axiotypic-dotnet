// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class ValidationProgressTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly double[] s_y = [3, 0, 1, 2, 4, 6, 1, 7, 3, 9, 7, 5];
    private static readonly Tensor<double> s_x = Tensor.Create(new double[] { 6, 1, 9, 3, 5, 2, 8, 7, 4, 10, 12, 11 }, [12, 1]);
    private static readonly ValidationSplit s_split = Splits.KFold(3);

    private static FitOptions Options(int workers) => new() { Seed = 847, MaxDegreeOfParallelism = workers };

    private static ValidationScores Request(ValidationProgress? progress) =>
        new(ValidationScore.RootMeanSquaredError) { Progress = progress, KeepModels = true };

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AFixedPlanCountsEachScoredFoldOnce(int workers)
    {
        var progress = new ValidationProgress();
        var scores = Request(progress);
        var plan = Regressors.Ridge(1);
        var before = progress.Read();
        var expected = Validation.CrossValidate(Request(null), plan, s_x, s_y, s_split, Options(workers), Token);
        var result = Validation.CrossValidate(scores, plan, s_x, s_y, s_split, Options(workers), Token);
        SameReport(expected, result);
        var last = progress.Read();
        Assert.Equal(3, last.FoldCount);
        Assert.Equal(3, last.CompletedFolds);
        Assert.Equal(0, last.CandidateCount);
        Assert.Empty(last.Searches);
        Assert.Equal(0, before.FoldCount);
        Assert.Throws<InvalidOperationException>(() =>
            Validation.CrossValidate(scores, plan, s_x, s_y, s_split, Options(workers), Token));
        Assert.Equal(3, progress.Read().CompletedFolds);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AReaderCanSkipTheEntireWeightedSearchWithoutChangingATieOrTheRefit(int workers)
    {
        var progress = new ValidationProgress();
        IRegressor<RidgeRegressionModel>[] plans = [Regressors.Ridge(1), Regressors.Ridge(1)];
        var expected = Run(null);
        var result = Run(progress);
        Assert.Equal(0, result.BestIndex);
        Assert.Equal(expected.BestIndex, result.BestIndex);
        Assert.Equal(expected.Seed, result.Seed);
        Assert.Equal(expected.FoldAssignments, result.FoldAssignments);
        Assert.Equal(expected.Predictions, result.Predictions);
        Assert.Equal(expected.Model.Predict(s_x), result.Model.Predict(s_x));
        SameScores(expected.Scores, result.Scores);
        var last = progress.Read();
        Assert.Equal(6, last.FoldCount);
        Assert.Equal(6, last.CompletedFolds);
        Assert.Equal(2, last.CandidateCount);
        Finished(Assert.Single(last.Searches), 3);

        PlanSelection<RidgeRegressionModel> Run(ValidationProgress? monitor) =>
            Validation.SelectBest(Request(monitor).WithWeights([1, 1, 3, 2, 1, 4, 3, 2, 1, 2, 3, 1]),
                plans, s_x, s_y, s_split, Options(workers), Token);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void EachOuterFoldKeepsItsOwnSplitAndRefit(int workers)
    {
        var progress = new ValidationProgress();
        IRegressor<RidgeRegressionModel>[] plans = [Regressors.Ridge(1), Regressors.Ridge(10)];
        var expected = Run(null);
        var result = Run(progress);
        SameReport(expected.Outer, result.Outer);
        var last = progress.Read();
        Assert.Equal(3, last.FoldCount);
        Assert.Equal(3, last.CompletedFolds);
        Assert.Equal(2, last.CandidateCount);
        Assert.Equal(3, last.Searches.Count);
        for (var i = 0; i < last.Searches.Count; i++)
        {
            var choice = result.Selections[i];
            var control = expected.Selections[i];
            Assert.Equal(control.Seed, choice.Seed);
            Assert.Equal(control.TestRows, choice.TestRows);
            Assert.Equal(control.BestIndex, choice.BestIndex);
            SameScores(control.Scores, choice.Scores);
            Assert.Equal(expected.Outer.FoldModels[i].Predict(s_x), result.Outer.FoldModels[i].Predict(s_x));
            Finished(last.Searches[i], choice.TestRows.Contains(0) ? 2 : 4);
        }

        NestedValidationResult<RidgeRegressionModel> Run(ValidationProgress? monitor) =>
            Validation.EvaluateSelection(Request(monitor), plans, s_x, s_y, s_split,
                rows => Splits.KFold(rows.Contains(0) ? 4 : 2), Options(workers), Token);
    }

    [Fact]
    public void AReaderCanMissACandidateAndStillSeeTheRefit()
    {
        var progress = new ValidationProgress();
        ValidationSnapshot? early = null;
        ValidationSnapshot? refit = null;
        var plan = new Probe((call, _, _) =>
        {
            if (call == 2)
            {
                early = progress.Read();
            }
            else if (call == 7)
            {
                refit = progress.Read();
            }
        });

        Validation.SelectBest(Request(progress), [plan, plan], s_x, s_y, s_split, Options(1), Token);
        Assert.NotNull(early);
        Assert.Equal(1, early.CompletedFolds);
        var first = Assert.Single(early.Searches);
        Assert.Equal(0, first.CandidateIndex);
        Assert.Equal(1, first.CompletedFolds);
        Assert.False(first.RefitStarted);
        Assert.NotNull(refit);
        Assert.Equal(6, refit.CompletedFolds);
        var during = Assert.Single(refit.Searches);
        Assert.Equal(1, during.CandidateIndex);
        Assert.Equal(3, during.CompletedFolds);
        Assert.True(during.RefitStarted);
        Assert.False(during.RefitCompleted);
        Finished(Assert.Single(progress.Read().Searches), 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationDuringConcurrentInnerFitsJoinsBothWorkersAndPreservesAFailure(bool fail)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new ValidationProgress();
        var failure = new ArithmeticException("Inner fit failed.");
        var plan = new Probe((call, options, token) =>
        {
            Assert.Equal(1, options.MaxDegreeOfParallelism);
            Assert.Equal(stop.Token, token);
            if (call == 2)
            {
                stop.Cancel();
                if (fail)
                {
                    throw failure;
                }
            }

            // Keep the first worker in its fit until the second search has entered its own fit.
            Assert.True(token.WaitHandle.WaitOne(TimeSpan.FromSeconds(30)));
            token.ThrowIfCancellationRequested();
        });

        // The second worker needs a thread from the pool, and other tests can hold all but the one that runs this test.
        // Give that one back: run the first worker on a thread outside the pool, and await the result.
        Task Run() => Task.Factory.StartNew(() => Validation.EvaluateSelection(Request(progress), [plan], s_x, s_y,
            Splits.KFold(2), rows => Splits.KFold(rows.Contains(0) ? 2 : 3), Options(2), stop.Token),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        if (fail)
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(Run).ConfigureAwait(true);
            Assert.Same(failure, error.GetBaseException());
            Assert.Contains("outer fold", error.Message, StringComparison.Ordinal);
        }
        else
        {
            var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(Run).ConfigureAwait(true);
            Assert.Equal(stop.Token, error.CancellationToken);
        }

        Assert.Equal(0, plan.Active);
        Assert.Equal(2, plan.Calls);
        var last = progress.Read();
        Assert.Equal(0, last.CompletedFolds);
        Assert.Equal([2, 3], last.Searches.Select(search => search.FoldCount).Order());
        Assert.All(last.Searches, search =>
        {
            Assert.Equal(0, search.CandidateIndex);
            Assert.Equal(0, search.CompletedFolds);
            Assert.False(search.RefitStarted);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellationInTheLastPooledScoreSkipsTheWinnersRefit(bool nested)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new ValidationProgress();
        var plan = new Probe((_, _, _) => { });
        var pooled = 0;
        var metric = new ValidationScore("error", Measure, BestScore.Smallest);
        var scores = new ValidationScores(metric) { Progress = progress };
        var error = Assert.ThrowsAny<OperationCanceledException>(() =>
        {
            if (nested)
            {
                Validation.EvaluateSelection(scores, [plan, plan], s_x, s_y, s_split, _ => Splits.KFold(2),
                    Options(1), stop.Token);
            }
            else
            {
                Validation.SelectBest(scores, [plan, plan], s_x, s_y, s_split, Options(3), stop.Token);
            }
        });

        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(0, plan.Active);
        Assert.Equal(nested ? 4 : 6, plan.Calls);
        var last = progress.Read();
        Assert.Equal(nested ? 0 : 6, last.CompletedFolds);
        var first = last.Searches[0];
        Assert.Equal(1, first.CandidateIndex);
        Assert.Equal(nested ? 2 : 3, first.CompletedFolds);
        Assert.False(first.RefitStarted);
        Assert.All(last.Searches.Skip(1), waiting => Assert.Null(waiting.CandidateIndex));

        double Measure(ReadOnlySpan<double> actual, ReadOnlySpan<double> predicted)
        {
            if (actual.Length == (nested ? 8 : 12) && ++pooled == 2)
            {
                stop.Cancel();
            }

            return Metrics.RootMeanSquaredError(actual, predicted);
        }
    }

    [Fact]
    public void CancellationWaitsForAnOuterScoreThatCannotCheckTheToken()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new ValidationProgress();
        ValidationSnapshot? during = null;
        var scored = false;
        var scores = new ValidationScores(new ValidationScore("error", Measure, BestScore.Smallest)) { Progress = progress };
        IRegressor<RidgeRegressionModel>[] plans = [Regressors.Ridge(1), Regressors.Ridge(10)];
        var error = Assert.ThrowsAny<OperationCanceledException>(() => Validation.EvaluateSelection(scores, plans, s_x, s_y,
            s_split, _ => Splits.KFold(4), Options(1), stop.Token));
        Assert.Equal(stop.Token, error.CancellationToken);

        // The call waited for the score, which cannot check the token.
        Assert.True(scored);
        Assert.NotNull(during);
        Assert.Equal(0, during.CompletedFolds);
        Finished(during.Searches[0], 4);
        Assert.Null(during.Searches[1].CandidateIndex);
        var last = progress.Read();
        Assert.Equal(1, last.CompletedFolds);
        Assert.Null(last.Searches[1].CandidateIndex);

        double Measure(ReadOnlySpan<double> actual, ReadOnlySpan<double> predicted)
        {
            // Four rows belong to the outer test fold. Inner scoring sees two rows per fold or eight pooled.
            if (actual.Length == 4)
            {
                // Hold the score while another thread cancels and reads. Do not take that thread from the pool, because
                // other tests can keep the pool busy.
                var reader = new Thread(() =>
                {
                    stop.Cancel();
                    during = progress.Read();
                })
                { IsBackground = true };
                reader.Start();
                Assert.True(reader.Join(TimeSpan.FromSeconds(30)));
                scored = true;
            }

            return Metrics.RootMeanSquaredError(actual, predicted);
        }
    }

    [Fact]
    public void APreCanceledCallNeverStartsAFold()
    {
        var progress = new ValidationProgress();
        var token = new CancellationToken(canceled: true);
        var error = Assert.ThrowsAny<OperationCanceledException>(() =>
            Validation.CrossValidate(Request(progress), Regressors.Mean(), s_x, s_y, s_split, Options(1), token));
        Assert.Equal(token, error.CancellationToken);
        Assert.Equal(0, progress.Read().FoldCount);
    }

    private sealed class Probe(Action<int, FitOptions, CancellationToken> onFit) : IRegressor<RidgeRegressionModel>
    {
        private int _calls;
        private int _active;

        internal int Calls => Volatile.Read(ref _calls);
        internal int Active => Volatile.Read(ref _active);

        public RidgeRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _active);
            try
            {
                onFit(Interlocked.Increment(ref _calls), options!, cancellationToken);
                return Regressors.Ridge(1).Fit(features, targets, options, cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }
    }

    private static void SameReport(CrossValidationResult expected, CrossValidationResult actual)
    {
        Assert.Equal(expected.Seed, actual.Seed);
        Assert.Equal(expected.FoldAssignments, actual.FoldAssignments);
        Assert.Equal(expected.Predictions, actual.Predictions);
        Assert.Equal(expected.FoldScores, actual.FoldScores);
        Assert.Equal(expected.PooledScore, actual.PooledScore);
    }

    private static void SameScores(IReadOnlyList<PlanScores> expected, IReadOnlyList<PlanScores> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].FoldScores, actual[i].FoldScores);
            Assert.Equal(expected[i].PooledScore, actual[i].PooledScore);
            Assert.Equal(expected[i].MeanFoldScore, actual[i].MeanFoldScore);
        }
    }

    private static void Finished(ValidationSearchProgress search, int folds)
    {
        Assert.Equal(1, search.CandidateIndex);
        Assert.Equal(folds, search.FoldCount);
        Assert.Equal(folds, search.CompletedFolds);
        Assert.True(search.RefitStarted);
        Assert.True(search.RefitCompleted);
    }
}
