// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

// Some of these tests need two workers at once, so they must not share the thread pool with other tests.
[Collection(nameof(RefitTests))]
public sealed class RefitProgressTests
{
    private const string Private = "Caller data in the message of the callback";
    private static readonly double[] s_values = [-0.5, 0.2, 0.1, 0.5, 0.9, -1];
    private static readonly ObservationTarget s_observations = new("y", ["a", "b", "c", "d", "e", "f"], "measurement", "history");

    private static readonly string[] s_operations =
        [nameof(Model.RefitFlagged), nameof(PredictiveScore.Influence), nameof(Model.CrossValidate), nameof(Model.ValidateForecasts)];

    // Influence reports Estimating where the others report Scoring.
    private static readonly RefitStatus[] s_phases = [RefitStatus.Running, RefitStatus.Scoring, RefitStatus.Succeeded];

    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static NutsOptions Short => new(7300) { Chains = 2, Warmup = 100, Draws = 100 };
    private static SamplingCheckOptions Limits => new(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);

    public static TheoryData<string, RefitStatus, int> EveryPhase()
    {
        var data = new TheoryData<string, RefitStatus, int>();
        foreach (var operation in s_operations)
        {
            foreach (var phase in s_phases)
            {
                data.Add(operation, phase, 1);
                if (operation != nameof(Model.ValidateForecasts))
                {
                    data.Add(operation, phase, 2);
                }
            }
        }

        return data;
    }

    public static TheoryData<string, RefitStatus> EveryPhaseWithOneWorker()
    {
        var data = new TheoryData<string, RefitStatus>();
        foreach (var operation in s_operations)
        {
            foreach (var phase in s_phases)
            {
                data.Add(operation, phase);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryPhase))]
    public async Task ACallbackThatThrowsLosesItsReportsAndChangesNoAttempt(string operation, RefitStatus phase, int workers)
    {
        var expected = Run(operation, 1, FailThird, null, Token);
        Assert.Null(expected.ProgressFailure);
        Assert.Equal([RefitStatus.Succeeded, RefitStatus.Succeeded, RefitStatus.Failed, RefitStatus.Succeeded], expected.Statuses);

        var error = new InvalidOperationException(Private);
        var events = new List<(int Slot, RefitStatus Status, int Completed)>();
        using var thrown = new ManualResetEventSlim();

        // The second worker needs a thread from the pool. Give it the one that runs this test.
        var actual = await Task.Factory.StartNew(() => Run(operation, workers, slot =>
        {
            // With two workers, keep the first fit active until the callback fails for the second.
            if (workers == 2 && slot == 0 && !thrown.Wait(TimeSpan.FromSeconds(30), Token))
            {
                throw new TimeoutException();
            }

            FailThird(slot);
        }, (slot, item) =>
        {
            Assert.Equal(4, item.Scheduled);
            events.Add((slot, item.Status, item.Completed));
            if (slot == 1 && PhaseOf(item.Status) == phase)
            {
                thrown.Set();
                throw error;
            }
        }, Token), Token, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(true);

        Assert.Same(error, actual.ProgressFailure);
        Assert.Equal(expected.Statuses, actual.Statuses);
        Assert.Equal(expected.Scores, actual.Scores);
        Assert.Equal([null, null, "The model failed.", null], actual.Failures.Select(failure => failure?.Message));
        Assert.Equal(4, actual.Completed);

        // The callback got nothing after the report that it failed on.
        Assert.Equal((1, phase), (events[^1].Slot, PhaseOf(events[^1].Status)));
        Assert.Single(events, item => item.Slot == 1 && PhaseOf(item.Status) == phase);
        Assert.Equal(events.Count(item => PhaseOf(item.Status) is not (RefitStatus.Running or RefitStatus.Scoring)), events[^1].Completed);
        if (workers == 1)
        {
            // The first attempt sends three reports.
            Assert.Equal(4 + Array.IndexOf(s_phases, phase), events.Count);
        }

        Assert.Contains("The progress callback threw InvalidOperationException", actual.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Private, actual.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("progress callback", expected.Text, StringComparison.Ordinal);

        static void FailThird(int slot)
        {
            if (slot == 2)
            {
                throw new InvalidOperationException("The model failed.");
            }
        }
    }

    [Theory]
    [MemberData(nameof(EveryPhaseWithOneWorker))]
    public void ACallbackThatChecksTheCanceledTokenHasNotFailed(string operation, RefitStatus phase)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var events = new List<(int Slot, RefitStatus Status)>();
        var result = Run(operation, 1, _ => { }, (slot, item) =>
        {
            events.Add((slot, item.Status));
            if (slot == 1 && PhaseOf(item.Status) == phase)
            {
                stop.Cancel();
            }

            stop.Token.ThrowIfCancellationRequested();
        }, stop.Token);

        // The second attempt had already finished if the request came with its last report.
        var second = phase == RefitStatus.Succeeded ? RefitStatus.Succeeded : RefitStatus.Canceled;
        Assert.Null(result.ProgressFailure);
        Assert.Equal([RefitStatus.Succeeded, second, RefitStatus.NotStarted, RefitStatus.NotStarted], result.Statuses);
        Assert.Equal((1, second), events[^1]);
        Assert.Equal(2, result.Completed);
        Assert.Equal([true, second == RefitStatus.Succeeded, false, false], result.Scores.Select(score => score.HasValue));
    }

    [Theory]
    [InlineData(nameof(Model.RefitFlagged))]
    [InlineData(nameof(PredictiveScore.Influence))]
    [InlineData(nameof(Model.CrossValidate))]
    [InlineData(nameof(Model.ValidateForecasts))]
    public void ACancellationAfterACallbackFailureKeepsBoth(string operation)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        // Nobody canceled the caller's token when the callback threw this, so it is a failure of the callback.
        var error = new OperationCanceledException("The display closed.");
        var result = Run(operation, 1, slot =>
        {
            if (slot == 2)
            {
                stop.Cancel();
            }
        }, (_, _) => throw error, stop.Token);
        Assert.Same(error, result.ProgressFailure);
        Assert.Equal([RefitStatus.Succeeded, RefitStatus.Succeeded, RefitStatus.Canceled, RefitStatus.NotStarted], result.Statuses);
        Assert.Equal(3, result.Completed);
        Assert.IsAssignableFrom<OperationCanceledException>(result.Failures[2]);
        Assert.NotSame(error, result.Failures[2]);
    }

    [Theory]
    [InlineData(nameof(Model.RefitFlagged))]
    [InlineData(nameof(PredictiveScore.Influence))]
    [InlineData(nameof(Model.CrossValidate))]
    [InlineData(nameof(Model.ValidateForecasts))]
    public void ACanceledDisplayHasFailedEvenAfterTheBatchIsCanceled(string operation)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var display = new CancellationTokenSource();
        display.Cancel();
        var events = new List<(int Slot, RefitStatus Status)>();
        var result = Run(operation, 1, _ => { }, (slot, item) =>
        {
            events.Add((slot, item.Status));
            if (slot == 1)
            {
                stop.Cancel();
                display.Token.ThrowIfCancellationRequested();
            }
        }, stop.Token);
        var error = Assert.IsType<OperationCanceledException>(result.ProgressFailure);
        Assert.Equal(display.Token, error.CancellationToken);
        Assert.Equal([RefitStatus.Succeeded, RefitStatus.Canceled, RefitStatus.NotStarted, RefitStatus.NotStarted], result.Statuses);
        Assert.NotSame(error, result.Failures[1]);
        Assert.Equal((1, RefitStatus.Running), events[^1]);
        Assert.Equal(4, events.Count);
    }

    private static RefitStatus PhaseOf(RefitStatus status) => status == RefitStatus.Estimating ? RefitStatus.Scoring : status;

    // Each operation schedules four attempts. The builder and the callback get the position of the attempt.
    private static Result Run(string operation, int workers, Action<int> build, Action<int, RefitProgress>? report,
        CancellationToken token)
    {
        // A forecast reports its training cutoff, and the first is two.
        var first = operation == nameof(Model.ValidateForecasts) ? 2 : 0;
        Action<RefitProgress>? progress = report is null ? null : item => report(item.Unit - first, item);
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), s_values);
        model.IdentifyObservations(s_observations);
        switch (operation)
        {
            case nameof(Model.RefitFlagged):
            {
                // Three draws are too few to fit a tail, so each of the four groups has a warning.
                var fit = model.Sample(new NutsOptions(17) { Chains = 1, Warmup = 30, Draws = 3 }, cancellationToken: Token);
                var score = model.LogLikelihood(fit, "y", Token).ByGroup([0, 1, 2, 3, 3, 3]).Loo(Token);
                var loo = score.RefitFlagged(Short, LeaveOut, workers, Limits, progress, token);
                Assert.Equal(loo.Attempts.Count(attempt => attempt.Status != RefitStatus.NotStarted), loo.Completed);
                return new([.. loo.Attempts.Select(a => a.Status)], [.. loo.Attempts.Select(a => a.Elpd)],
                    [.. loo.Attempts.Select(a => a.Failure)], loo.ProgressFailure, loo.ToString());
            }

            case nameof(PredictiveScore.Influence):
            {
                var fit = model.Sample(Short with { Seed = 71 }, cancellationToken: Token);
                var influence = model.LogLikelihood(fit, "y", Token).Loo(Token).Influence(fit,
                    new InfluenceTarget(s_observations, "mu", "mean"), ["a", "b", "c", "d"], Short, LeaveOut, workers, Limits,
                    progress, token);
                return new([.. influence.Rows.Select(r => r.Attempt.Status)], [.. influence.Rows.Select(r => r.Change)],
                    [.. influence.Rows.Select(r => r.Attempt.Failure)], influence.ProgressFailure, influence.ToString());
            }

            case nameof(Model.CrossValidate):
            {
                var folds = model.CrossValidate("y", [0, 1, 2, 3, 3, 3], Short, [0, 1, 2, 3, 3, 3], Prepare, workers, Limits,
                    progress, token);
                Assert.Equal(folds.Attempts.Count(attempt => attempt.Status != RefitStatus.NotStarted), folds.Completed);
                return new([.. folds.Attempts.Select(a => a.Status)], [.. folds.Attempts.Select(a => a.Units[0].Elpd)],
                    [.. folds.Attempts.Select(a => a.Failure)], folds.ProgressFailure, folds.ToString());
            }

            default:
            {
                var forecasts = model.ValidateForecasts("y", 1, 4, Short, Prepare, checks: Limits, progress: progress,
                    cancellationToken: token);
                return new([.. forecasts.Attempts.Select(a => a.Status)], [.. forecasts.Attempts.Select(a => a.Elpd)],
                    [.. forecasts.Attempts.Select(a => a.Failure)], forecasts.ProgressFailure, forecasts.ToString());
            }
        }

        RefitModel LeaveOut(RefitSplit split)
        {
            build(split.Original.Unit);
            return model.LeaveOut(split);
        }

        ValidationModel Prepare(ValidationSplit split)
        {
            build(split.Fold - first);
            var training = new Model();
            var law = new Normal(training.Parameter("mu", new Normal(0, 1)), 1);
            return split.Prepare(training, law, law);
        }
    }

    private sealed record Result(RefitStatus[] Statuses, double?[] Scores, Exception?[] Failures, Exception? ProgressFailure,
        string Text)
    {
        public int Completed => Statuses.Count(status => status != RefitStatus.NotStarted);
    }
}
