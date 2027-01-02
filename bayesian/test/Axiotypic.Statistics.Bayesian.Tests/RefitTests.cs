// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

// Some of these tests need two workers at once. Parallel.ForEach adds a second worker only when the thread pool has one
// free, so they must not share the pool with other tests.
[Collection(nameof(RefitTests))]
[CollectionDefinition(nameof(RefitTests), DisableParallelization = true)]
public sealed class RefitTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static NutsOptions Short => new(100) { Chains = 2, Warmup = 75, Draws = 60 };
    private static SamplingCheckOptions SchedulingLimits => new(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);

    [Fact]
    public void ARefitKeepsTheLogScoreOfAnAlmostCertainSuccess()
    {
        var model = new Model();
        var logit = model.Parameter("logit", new Normal(50, 1));
        model.Observe("y", new Binomial(Functions.Logistic(logit)), Response.Binomial([1, 1], [1, 1]));
        var options = new NutsOptions(42) { Chains = 1, Warmup = 50, Draws = 2 };
        var fit = model.Sample(options, initialPositions: [[50]], cancellationToken: Token);
        var refit = model.LeaveOut(model.LogLikelihood(fit, "y", Token).Loo(Token), 0);
        var training = refit.Training.Sample(options, initialPositions: [[50]], cancellationToken: Token);
        var expected = -training["logit"].Draws().Average(x => Math.Exp(-x));
        Assert.Equal(expected, refit.LogPredictiveDensity(training, Token), -expected * 1e-12);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ChangingTheOmittedResponseChangesOnlyItsScore()
    {
        var first = Run(2.25);
        var second = Run(2.5);
        Assert.Equal(first.Fit["intercept"].Draws(), second.Fit["intercept"].Draws());
        Assert.Equal(first.Fit["prediction"].Draws(), second.Fit["prediction"].Draws());
        Assert.NotEqual(first.Score, second.Score);

        static (Posterior Fit, double Score) Run(double last)
        {
            double[] x = [-2, -1, 0, 1, 2, 3];
            var model = new Model();
            var mu = model.Parameter("intercept", new Normal(0, 1));
            var mean = mu + 0.5 * (Expr.Constant(x) - x.Average());
            model.Deterministic("prediction", mu + 0.5 * (3 - x.Average()));
            model.Observe("y", new Normal(mean, Expr.Constant([1.0, 1, 1, 1, 1, 0.35])), [-1, -0.5, 0, 0.5, 1, last]);
            var target = new ObservationTarget("y", ["a", "b", "c", "d", "e", "f"], "measurement", "known x");
            model.IdentifyObservations(target);
            var options = new NutsOptions(7140) { Chains = 4, Warmup = 500, Draws = 2000 };
            var full = model.Sample(options, cancellationToken: Token);
            var loo = model.LogLikelihood(full, "y", Token).Loo(Token);
            Assert.Throws<InvalidOperationException>(() => model.RefitFlagged(loo, options, cancellationToken: Token));
            var report = loo.RefitFlagged(options with { Seed = 7150 }, Rebuild, cancellationToken: Token);
            var attempt = Assert.Single(report.Attempts, a => a.Original.Unit == 5);
            Assert.Equal(RefitStatus.Succeeded, attempt.Status);
            Assert.True(attempt.Check!.Passed);
            Assert.True(attempt.Original.HasWarning);
            Assert.Equal(7155UL, attempt.Options.Seed);
            Assert.Equal(loo.Pointwise[5], attempt.Original);
            Assert.True(report.Score.Pointwise[5].IsExactRefit);
            Assert.Equal(attempt.Elpd, report.Score.Pointwise[5].Elpd);

            // Reuse the deletion operation independently of the warning and replay its reserved stream.
            var refit = Rebuild(loo.LeaveOut(5));
            var fit = refit.Training.Sample(attempt.Options, cancellationToken: Token);
            var score = refit.LogPredictiveDensity(fit, Token);
            Assert.Equal(attempt.Elpd, score);
            // Replay this stream for influence. Keep the original warning, even after a successful estimate.
            var quantity = new InfluenceTarget(target, "prediction", "expected measurement at x = 3");
            var influence = loo.Influence(full, quantity, ["f"], options with { Seed = 7150 }, Rebuild, cancellationToken: Token);
            var row = Assert.Single(influence.Rows);
            Assert.Equal(loo.Pointwise[5], row.Attempt.Original);
            Assert.True(row.Attempt.Original.HasWarning);
            Assert.Equal(fit["prediction"].Summary().Mean, row.Omitted!.Mean);
            Assert.Equal(row.Omitted.Mean - full["prediction"].Summary().Mean, row.Change);
            Assert.Null(row.Attempt.Elpd);

            var failed = loo.Influence(full, quantity, ["f"], options with { Seed = 7160 },
                _ => throw new InvalidOperationException("training failed"), cancellationToken: Token);
            Assert.Equal(RefitStatus.Failed, failed.Rows[0].Attempt.Status);
            Assert.Equal(loo.Pointwise[5], failed.Rows[0].Attempt.Original);
            Assert.Null(failed.Rows[0].Change);
            Assert.Null(failed.Rows[0].Attempt.Elpd);

            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
            stop.Cancel();
            var canceled = loo.Influence(full, quantity, ["f"], options with { Seed = 7150 }, Rebuild,
                cancellationToken: stop.Token);
            Assert.True(canceled.Rows[0].Attempt.Original.HasWarning);
            Assert.Null(canceled.Rows[0].Change);
            Assert.Null(canceled.Rows[0].Attempt.Elpd);
            Assert.Throws<ArgumentException>(() => refit.LogPredictiveDensity(full, Token));
            foreach (var value in fit["prediction"].Draws())
            {
                Assert.True(double.IsFinite(value));
            }

            CheckAnalytic(last, score);
            return (fit, score);

            RefitModel Rebuild(RefitSplit split)
            {
                var train = split.Training(x);
                var center = train.Average();
                Assert.Equal(0, center);
                var fresh = new Model();
                var intercept = fresh.Parameter("intercept", new Normal(0, 1));
                var prediction = fresh.Deterministic("prediction", intercept + 0.5 * (split.HeldOut(x).Single() - center));
                return split.Prepare(fresh, new Normal(intercept + 0.5 * (Expr.Constant(train) - center), 1),
                    new Normal(prediction, 0.35));
            }
        }
    }

    private static void CheckAnalytic(double y, double score)
    {
        // Training leaves a N(0, 1/6) intercept. Squaring a normal density halves its variance
        // and adds a multiplier of 1 / (2 sqrt(pi) sigma). Allow five errors at 500 effective draws.
        const double Sigma = 0.35;
        var mean = Density(1.0 / 6 + Sigma * Sigma);
        var second = Density(1.0 / 6 + Sigma * Sigma / 2) / (2 * Math.Sqrt(Math.PI) * Sigma);
        Assert.Equal(mean, Math.Exp(score), 5 * Math.Sqrt((second - mean * mean) / 500));
        double Density(double variance) =>
            Math.Exp(-(y - 1.5) * (y - 1.5) / (2 * variance)) / Math.Sqrt(2 * Math.PI * variance);
    }

    [Fact]
    public void DeletionKeepsTrialCountsAndAveragesTheJointLikelihood()
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(1, 2));
        model.Observe("hits", new Binomial(p), Response.Binomial([1, 0, 1, 1], [1, 2, 1, 3]));
        model.IdentifyObservations(new ObservationTarget("hits", ["a", "b", "c", "d"], "successes", "known trials"));
        var fit = model.Sample(Short, cancellationToken: Token);
        var scores = model.LogLikelihood(fit, "hits", Token).ByGroup([-9, 8, -9, 73]).Loo(Token);
        var refit = model.LeaveOut(scores, -9);
        Assert.Equal([1, 3], refit.Split.TrainingRows);
        Assert.Equal([0, 2], refit.Split.HeldOutRows);
        Assert.Throws<ArgumentException>(() => refit.Split.Training(Array.Empty<int>()));
        Assert.Throws<ArgumentException>(() => scores.LeaveOut(0));

        var settings = Short with { Seed = 711 };
        var actual = refit.Training.Sample(settings, cancellationToken: Token);
        var target = refit.Training.LogLikelihood(actual, "hits", Token).Loo(Token).Target.Identity!;
        Assert.Equal(["b", "d"], target.RowKeys);
        Assert.Equal("known trials", target.Conditioning);
        var manual = new Model();
        var probability = manual.Parameter("p", new Beta(1, 2));
        manual.Observe("hits", new Binomial(probability), Response.Binomial([0, 1], [2, 3]));
        var expected = manual.Sample(settings, cancellationToken: Token)["p"].Draws();
        Assert.Equal(expected, actual["p"].Draws());
        Assert.Equal(Math.Log(expected.Average(v => v * v)), refit.LogPredictiveDensity(actual, Token), 1e-12);
        Assert.Equal(scores.Elpd, model.LogLikelihood(fit, "hits", Token).ByGroup([-9, 8, -9, 73]).Loo(Token).Elpd);
    }

    [Fact]
    public void AutomaticRefitsScoreTheEntireReportedCountRange()
    {
        var model = new Model();
        var logRate = model.Parameter("logRate", new Normal(0, 1));
        model.Observe("events", new Poisson(Functions.Exp(logRate)),
            [new CountRange(0, 1), new CountRange(2), new CountRange(1, 3)]);
        var fit = model.Sample(Short with { Seed = 7, Chains = 1, Draws = 3 }, cancellationToken: Token);
        var score = model.LogLikelihood(fit, "events", Token).Loo(Token);
        var report = model.RefitFlagged(score, Short, checks: SchedulingLimits, cancellationToken: Token);
        var attempt = Assert.Single(report.Attempts, a => a.Original.Unit == 0);
        Assert.Equal(RefitStatus.Succeeded, attempt.Status);
        var manual = new Model();
        var rate = manual.Parameter("logRate", new Normal(0, 1));
        manual.Observe("events", new Poisson(Functions.Exp(rate)), [new CountRange(2), new CountRange(1, 3)]);
        var training = manual.Sample(attempt.Options, cancellationToken: Token);
        var expected = training["logRate"].Draws().Select(Math.Exp).Average(lambda => (1 + lambda) * Math.Exp(-lambda));
        Assert.Equal(Math.Log(expected), report.Score.Pointwise[0].Elpd, 1e-12);
    }

    [Fact]
    public void UnsafeDeletionIsRefusedBeforeStartingAnyWork()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), [0.5, 1, 2]);
        var posterior = model.Sample(Short, cancellationToken: Token);
        var terms = model.LogLikelihood(posterior, "y", Token);
        var score = terms.Loo(Token);
        Assert.Throws<InvalidOperationException>(() => model.LeaveOut(terms.Waic(Token), 1));
        Assert.Throws<InvalidOperationException>(() => terms.ByGroup([5, 5, 5]).Loo(Token).LeaveOut(5));

        var other = new Model();
        var intercept = other.Parameter("mu", new Normal(0, 1));
        other.Observe("y", new Normal(intercept, 1), [0.5, 1, 2]);
        Assert.Throws<ArgumentException>(() => other.LeaveOut(score, 1));
        var supplied = PointwiseLogLikelihood.FromValues(posterior, "y", terms.Kind, terms.AsTensorSpan(), [0.5, 1, 2]);
        Assert.Throws<ArgumentException>(() => model.LeaveOut(supplied.Loo(Token), 1));

        model.AddLogDensity(-mu * mu);
        Refused(model, "AddLogDensity");
        other.Observe("copy", new Normal(intercept, 1), [0.5, 1, 2]);
        Refused(other, "another factor");
        var process = new Model();
        var level = process.Parameter("level", new Normal(0, 1));
        process.ObserveGaussianProcess("y", [0, 1, 2], [0.5, 1, 2], 1, 1, 0.5, level);
        Refused(process, "Gaussian process");

        void Refused(Model unsafeModel, string reason)
        {
            var error = Assert.Throws<InvalidOperationException>(() =>
                unsafeModel.RefitFlagged(score, Short, cancellationToken: Token));
            Assert.Contains(reason, error.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void UnavailableChecksAndFailedFitsKeepTheOriginalWarnings()
    {
        var score = Warnings();
        var report = score.RefitFlagged(Short with { Draws = 2 }, split =>
        {
            if (split.Original.Unit == -8)
            {
                throw new InvalidOperationException("injected failure");
            }

            return NormalFit(split);
        }, workers: 2, cancellationToken: Token);
        Assert.Same(score, report.Original);
        Assert.Same(score, report.Score);
        Assert.False(report.IsComplete);
        Assert.Equal(4, report.Completed);
        Assert.Equal([31, -8, 77, 2], report.Attempts.Select(a => a.Original.Unit));
        Assert.Equal(RefitStatus.Failed, report.Attempts[1].Status);
        Assert.Equal("injected failure", report.Attempts[1].Failure!.Message);
        Assert.Null(report.Attempts[1].Check);
        Assert.All(report.Attempts.Where(a => a.Original.Unit != -8), a =>
        {
            Assert.Equal(RefitStatus.CheckFailed, a.Status);
            Assert.NotEmpty(a.Check!.Unavailable);
            Assert.Null(a.Elpd);
        });
    }

    [Fact]
    public void AFailedSamplerAndDepthFindingsLeaveAllScoresUnchanged()
    {
        var score = Warnings();
        var report = score.RefitFlagged(Short with { MaxDepth = 1 }, split =>
        {
            if (split.Original.Unit != -8)
            {
                return NormalFit(split);
            }

            // No possible initial position has finite density.
            var model = new Model();
            var mu = model.Parameter("mu", new Normal(0, 1));
            model.AddLogDensity(Functions.Log(-1 - mu * mu));
            var law = new Normal(mu, 1);
            return split.Prepare(model, law, law);
        }, cancellationToken: Token);
        Assert.Same(score, report.Score);
        Assert.Equal(4, report.Completed);
        Assert.Equal(RefitStatus.Failed, report.Attempts[1].Status);
        Assert.NotNull(report.Attempts[1].Failure);
        Assert.Null(report.Attempts[1].Check);
        Assert.All(report.Attempts.Where(a => a.Original.Unit != -8), attempt =>
        {
            Assert.Equal(RefitStatus.CheckFailed, attempt.Status);
            Assert.Contains(attempt.Check!.Findings, finding => finding.Diagnostic == SamplingDiagnostic.MaximumDepthHits);
            Assert.Null(attempt.Elpd);
        });
    }

    [Fact]
    public async Task WorkerOrderCannotChangeSlotsStreamsOrReplacements()
    {
        var score = Warnings();
        var serial = score.RefitFlagged(Short, NormalFit, checks: SchedulingLimits, cancellationToken: Token);
        Assert.True(serial.IsComplete);
        Assert.Equal(4, serial.Score.ExactRefitCount);
        Assert.Equal(4, serial.Completed);
        Assert.Equal(0, serial.Score.WarningCount);
        var remaining = serial.Score.RefitFlagged(Short, _ => throw new InvalidOperationException(), cancellationToken: Token);
        Assert.Empty(remaining.Attempts);
        Assert.Same(serial.Score, remaining.Score);
        Assert.Equal(4, score.WarningCount);
        Assert.Equal(score.Pointwise[1], serial.Score.Pointwise[1]);
        var events = new List<RefitProgress>();
        using var signal = new ManualResetEventSlim();

        // The second worker needs a thread from the pool. Give it the one that runs this test: run the first worker on
        // a thread outside the pool, and await the result.
        var parallel = await Task.Factory.StartNew(() => score.RefitFlagged(Short, split =>
        {
            // Delay the first slot until a second worker finishes another unit.
            if (split.Original.Unit == 31 && !signal.Wait(TimeSpan.FromSeconds(30), Token))
            {
                throw new TimeoutException();
            }

            return NormalFit(split);
        }, workers: 2, checks: SchedulingLimits, progress: item =>
        {
            events.Add(item);
            if (item.Status == RefitStatus.Succeeded)
            {
                signal.Set();
            }
        }, cancellationToken: Token), Token, TaskCreationOptions.LongRunning, TaskScheduler.Default)
            .ConfigureAwait(true);

        Assert.True(parallel.IsComplete);
        Assert.Equal(serial.Score.Pointwise, parallel.Score.Pointwise);
        Assert.Equal([100UL, 102, 103, 104], parallel.Attempts.Select(a => a.Options.Seed));
        Assert.Equal([31, -8, 77, 2], parallel.Attempts.Select(a => a.Original.Unit));
        Assert.NotEqual(31, events.First(e => e.Status == RefitStatus.Succeeded).Unit);
        Assert.Equal(4, events[^1].Completed);
        Assert.All(events, e => Assert.Equal(4, e.Scheduled));
        foreach (var attempt in parallel.Attempts)
        {
            Assert.Equal(1, attempt.Options.MaxDegreeOfParallelism);
            Assert.True(attempt.Check!.Passed);
            Assert.True(attempt.Original.HasWarning);
            Assert.Equal(double.PositiveInfinity, attempt.Original.ParetoK);
            var replaced = parallel.Score.Pointwise.Single(p => p.Unit == attempt.Original.Unit);
            Assert.True(replaced.IsExactRefit);
            Assert.Equal(attempt.Elpd, replaced.Elpd);
            Assert.All(parallel.Attempts.Where(a => a != attempt), a => Assert.Null(a.Streams.Intersect(attempt.Streams)));
        }
    }

    [Fact]
    public async Task ALongRefitHoldsUpNoOtherUnit()
    {
        const int units = 8;
        var score = Warnings([.. Enumerable.Range(0, units).Select(unit => -1.0 - unit),
            .. Enumerable.Range(0, units).Select(unit => -9.0 - 2 * unit)], [.. Enumerable.Range(0, units)]);
        using var others = new CountdownEvent(units - 1);

        // The second worker needs a thread from the pool. Give it the thread of this test: run the first worker on a
        // thread outside the pool, and await the result.
        var report = await Task.Factory.StartNew(() => score.RefitFlagged(Short, split =>
        {
            // Hold the second unit until the other worker has finished all the rest.
            if (split.Original.Unit == 1 && !others.Wait(TimeSpan.FromSeconds(30), Token))
            {
                throw new TimeoutException();
            }

            return NormalFit(split);
        }, workers: 2, checks: SchedulingLimits, progress: item =>
        {
            if (item.Unit != 1 && item.Status is RefitStatus.Succeeded or RefitStatus.CheckFailed or RefitStatus.Failed)
            {
                others.Signal();
            }
        }, cancellationToken: Token), Token, TaskCreationOptions.LongRunning, TaskScheduler.Default)
            .ConfigureAwait(true);
        Assert.Equal(units, report.Attempts.Count);
        Assert.All(report.Attempts, attempt => Assert.Null(attempt.Failure));
        Assert.True(report.IsComplete);
    }

    [Fact]
    public void CancellationKeepsFinishedChecksAndEveryUnstartedKey()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var score = Warnings();
        var starts = new List<int>();
        var report = score.RefitFlagged(Short, split =>
        {
            starts.Add(split.Original.Unit);
            return NormalFit(split);
        }, checks: SchedulingLimits, progress: item =>
        {
            if (item is { Unit: -8, Status: RefitStatus.Scoring })
            {
                stop.Cancel();
            }
        }, cancellationToken: stop.Token);
        Assert.Equal([31, -8], starts);
        Assert.False(report.IsComplete);
        Assert.Equal(2, report.Completed);
        Assert.Equal(1, report.Score.ExactRefitCount);
        Assert.Equal(3, report.Score.WarningCount);
        Assert.Equal([RefitStatus.Succeeded, RefitStatus.Canceled, RefitStatus.NotStarted, RefitStatus.NotStarted],
            report.Attempts.Select(a => a.Status));
        Assert.True(report.Attempts[1].Check!.Passed);
        Assert.IsAssignableFrom<OperationCanceledException>(report.Attempts[1].Failure);
        Assert.All(report.Attempts.Skip(1), item =>
        {
            Assert.Null(item.Elpd);
            Assert.Equal(item.Original, report.Score.Pointwise.Single(p => p.Unit == item.Original.Unit));
        });
        var canceled = score.RefitFlagged(Short, NormalFit, cancellationToken: stop.Token);
        Assert.Equal(0, canceled.Completed);
        Assert.Equal(report.Attempts.Select(a => a.Streams), canceled.Attempts.Select(a => a.Streams));
        Assert.All(canceled.Attempts, a => Assert.Equal(RefitStatus.NotStarted, a.Status));
    }

    [Fact]
    public void TheScheduleIsCheckedBeforeTheFirstFit()
    {
        var score = Warnings();
        var calls = 0;
        RefitModel Build(RefitSplit split)
        {
            calls++;
            return NormalFit(split);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => score.RefitFlagged(Short, Build, workers: 0, cancellationToken: Token));
        Assert.Throws<OverflowException>(() => score.RefitFlagged(Short with { Seed = ulong.MaxValue - 3 }, Build, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => score.RefitFlagged(Short with { Seed = 38 }, Build, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("options.Warmup",
            () => score.RefitFlagged(Short with { Warmup = 0 }, Build, cancellationToken: Token));
        Assert.Equal(0, calls);
    }

    private static RefitModel NormalFit(RefitSplit split)
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        var law = new Normal(mu, 1);
        return split.Prepare(model, law, law);
    }

    // The second unit is constant and needs no refit.
    private static PredictiveScore Warnings() => Warnings([-1, -2, -3, -4, -5, -2, -2, -4, -5, -6], [31, 6, -8, 77, -8, 2]);

    // Two draws whose log likelihoods differ give a unit an unfit tail.
    private static PredictiveScore Warnings(double[] values, int[] groups)
    {
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(41) { Chains = 1, Warmup = 10, Draws = 2 }, cancellationToken: Token);
        var terms = new ReadOnlyTensorSpan<double>(values, [1, 2, values.Length / 2]);
        return PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Density, terms,
            groups.Select((_, row) => (double)row).ToArray(), groups: groups).Loo(Token);
    }
}
