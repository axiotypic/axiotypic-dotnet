// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ForecastValidationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static NutsOptions Short => new(7220) { Chains = 2, Warmup = 100, Draws = 100 };
    private static SamplingCheckOptions Limits => new(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);

    [Fact]
    public void FullFitsReplayThePrefixAndScoreTheEntireFutureWindowAtOneDraw()
    {
        double[] y = [-0.5, 0.2, 0.1, 0.5, 0.9, -1];
        var model = Series(y);
        var report = model.ValidateForecasts("y", 2, 3, Short, refitEveryOrigin: true, checks: Limits, cancellationToken: Token);
        Assert.True(report.IsComplete);
        Assert.Equal(2, report.SeparateOrigins);
        Assert.Null(report.StandardError);
        Assert.Equal(["t2", "t3", "t4"], report.Attempts.Select(a => a.Origin));
        Assert.Equal([2, 3, 4], report.Attempts.Select(a => a.TrainingCutoff));
        Assert.Equal(["t3", "t4"], report.Attempts[0].Keys);
        foreach (var attempt in report.Attempts)
        {
            Assert.True(attempt.Check!.Passed);
            Assert.Null(attempt.Weights);
            Assert.False(attempt.UsedApproximation);
            Assert.False(attempt.IsReplacement);
            var n = attempt.TrainingCutoff;
            var fit = Series(y[..n]).Sample(attempt.Options, cancellationToken: Token);
            var draws = fit["mu"].Draws();
            Assert.All(attempt.Predictions!, value => Assert.Equal(draws.Average(), value, 1e-12));
            var density = draws.Average(mu =>
            {
                var first = y[n] - mu;
                var second = y[n + 1] - mu;
                return Math.Exp(-0.5 * (first * first + second * second)) / (2 * Math.PI);
            });
            Assert.Equal(Math.Log(density), attempt.Elpd!.Value, 1e-12);
        }

        Assert.Equal(report.Attempts.Sum(a => a.Elpd!.Value), report.Elpd!.Value, 1e-12);
    }

    [Fact]
    public void RecordedCutoffsReplayConsecutiveOriginsAfterMoreObservationsArrive()
    {
        double[] y = [-0.5, 0.2, 0.1, 0.5, 0.9, -1];
        var original = Series(y).ValidateForecasts("y", 2, 3, Short, checks: Limits, cancellationToken: Token);
        int[] cutoffs = [2, 3, 4];
        var replay = Series([.. y, 100, -100]).ValidateForecastsAt("y", 2, cutoffs, Short, checks: Limits,
            progress: _ => cutoffs[2] = 6, cancellationToken: Token);

        Assert.Equal(0, replay.ElpdDifference(original));
        Assert.Equal(original.Target.RowKeys, replay.Target.RowKeys);
        for (var i = 0; i < original.Attempts.Count; i++)
        {
            var expected = original.Attempts[i];
            var actual = replay.Attempts[i];
            Assert.Equal(expected.Streams, actual.Streams);
            Assert.Equal(expected.Keys, actual.Keys);
            Assert.Equal(expected.SourceOrigin, actual.SourceOrigin);
            Assert.Equal(expected.Weights, actual.Weights);
            Assert.Equal(expected.Predictions, actual.Predictions);
            Assert.Equal(expected.Elpd, actual.Elpd);
        }
    }

    [Fact]
    public void DisjointWindowsAndPairedScoresUseEveryCutoff()
    {
        var model = Series([-0.5, 0.2, 0.1, 0.5, 0.9, -1, 0.2, 0.4, 1.1, -0.1]);
        var report = Run([2, 3, 6, 8]);
        Assert.True(report.IsComplete);
        Assert.Equal(["t2", "t3", "t6", "t8"], report.Attempts.Select(a => a.Origin));
        Assert.Equal(["t7", "t8"], report.Attempts[2].Keys);
        Assert.Equal(3, report.SeparateOrigins);
        Assert.Null(report.StandardError);
        var other = Run([2, 4, 6, 8]);
        Assert.Equal(4, other.SeparateOrigins);
        Assert.Null(other.StandardError);
        Assert.Throws<ArgumentException>("reference", () => report.ElpdDifference(other));

        ForecastValidationReport Run(int[] cutoffs) =>
            model.ValidateForecastsAt("y", 2, cutoffs, Short, checks: Limits, cancellationToken: Token);
    }

    [Fact]
    public void InvalidCutoffsAreRejectedBeforeTheFirstFit()
    {
        var model = Series([-0.5, 0.2, 0.1, 0.5, 0.9, -1]);
        int[][] invalid = [[], [-1], [0], [2, 2], [3, 2], [1, 5], [int.MaxValue]];
        var started = false;
        foreach (var cutoffs in invalid)
        {
            Assert.Throws<ArgumentException>("trainingCutoffs", () => model.ValidateForecastsAt("y", 2, cutoffs, Short,
                progress: _ => started = true, cancellationToken: Token));
        }

        Assert.False(started);
    }

    [Fact]
    public void ReplayChecksTheTrialsInsideTheWindowAndIgnoresLaterBatches()
    {
        var original = Run([4, 5, 6, 7]);
        Assert.Equal(0, original.ElpdDifference(Run([4, 5, 6, 7, 8])));
        Assert.Throws<ArgumentException>("reference", () => original.ElpdDifference(Run([4, 5, 6, 8, 8])));

        static ForecastValidationReport Run(int[] trials)
        {
            var model = new Model();
            var p = model.Parameter("p", new Beta(2, 2));
            model.Observe("y", new Binomial(p), Response.Binomial(new int[trials.Length], trials));
            var keys = Enumerable.Range(1, trials.Length).Select(i => $"batch{i}").ToArray();
            model.IdentifyObservations(new ObservationTarget("y", keys, "successes", "known trial counts"));
            return model.ValidateForecastsAt("y", 2, [2], Short, checks: Limits, cancellationToken: Token);
        }
    }

    [Fact]
    public void ReplayIgnoresRangesOnlyBeyondTheLastWindow()
    {
        foreach (var counts in new[] { false, true })
        {
            var original = Run(counts, 3, -1);
            Assert.Equal(0, original.ElpdDifference(Run(counts, 4, 3)));
            Assert.Throws<ArgumentException>("reference", () => original.ElpdDifference(Run(counts, 4, 2)));
        }

        static ForecastValidationReport Run(bool counts, int rows, int ranged)
        {
            var model = new Model();
            if (counts)
            {
                var rate = model.Parameter("rate", new Gamma(2, 1));
                model.Observe("y", new Poisson(rate), Enumerable.Range(0, rows)
                    .Select(i => new CountRange(1, i == ranged ? 2 : 1)).ToArray());
            }
            else
            {
                var mean = model.Parameter("mu", new Normal(0, 1));
                model.Observe("y", new Normal(mean, 1), Enumerable.Range(0, rows)
                    .Select(i => new ValueRange(1, i == ranged ? 2 : 1)).ToArray());
            }

            var keys = Enumerable.Range(1, rows).Select(i => $"t{i}").ToArray();
            model.IdentifyObservations(new("y", keys, "reading", "past rows"));
            return model.ValidateForecastsAt("y", 1, [2], Short, checks: Limits, cancellationToken: Token);
        }
    }

    [Theory]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1.0)]
    public void ReplayIgnoresEntryLimitsOnlyBeyondTheLastWindow(double lower)
    {
        var original = Run([lower, lower, lower]);
        Assert.Equal(0, original.ElpdDifference(Run([lower, lower, lower, 0])));
        Assert.Throws<ArgumentException>("reference", () => original.ElpdDifference(Run([lower, lower, 0, 0])));

        static ForecastValidationReport Run(double[] limits)
        {
            var model = new Model();
            var mean = model.Parameter("mu", new Normal(0, 1));
            var response = Truncated.ByRow(new Normal(mean, 1), limits);
            model.Observe("y", response, Enumerable.Repeat(1.0, limits.Length).ToArray());
            var keys = Enumerable.Range(1, limits.Length).Select(i => $"t{i}").ToArray();
            model.IdentifyObservations(new("y", keys, "reading", "past rows"));
            return model.ValidateForecastsAt("y", 1, [2], Short, checks: Limits, cancellationToken: Token);
        }
    }

    [Fact]
    public void ForwardWeightsIncludeTheChangeInEveryTrainingFactor()
    {
        double[] y = [-0.5, 0.2, 0.1, 0.5, 0.9, -1];
        var model = Series(y);
        var report = model.ValidateForecasts("y", 1, 3, Short, Rebuild, checks: Limits, cancellationToken: Token);
        Assert.True(report.IsComplete);
        var first = report.Attempts[0];
        var next = report.Attempts[1];
        Assert.True(next.UsedApproximation);
        Assert.Null(next.Check);
        Assert.Equal(first.Origin, next.SourceOrigin);
        Assert.Equal(first.Origin, report.Attempts[2].SourceOrigin);

        // The center changes from 0.1 to 0.15. Replaying only the fourth factor would miss
        // the change in the first three. Compute the full log ratio directly for each retained draw.
        var initial = new Model();
        var mean = initial.Parameter("mu", new Normal(0, 1));
        initial.Observe("y", new Normal(mean + 0.1, 1), y.AsSpan(0, 3));
        var fit = initial.Sample(first.Options, cancellationToken: Token);
        var updated = fit.Reweight(draw =>
        {
            var mu = draw["mu"];
            return LogLikelihood(4, mu + 0.15) - LogLikelihood(3, mu + 0.1);
        }, cancellationToken: Token);
        Assert.Equal(updated["mu"].Summary(0, 0.9, Token).Mean + 0.15, next.Predictions![0], 1e-10);
        Assert.Equal(3, report.SeparateOrigins);

        double LogLikelihood(int count, double mu) => -0.5 * y.Take(count).Sum(value => (value - mu) * (value - mu));

        ValidationModel Rebuild(ValidationSplit split)
        {
            Assert.Equal(Enumerable.Range(0, split.Fold), split.TrainingRows);
            Assert.Equal([split.Fold], split.HeldOutRows);
            Assert.Equal(y[..split.Fold], split.Training(y));
            Assert.Equal([y[split.Fold]], split.HeldOut(y));
            var training = new Model();
            var mu = training.Parameter("mu", new Normal(0, 1));
            var center = (split.TrainingRows.Count - 1) * 0.05;
            var law = new Normal(mu + center, 1);
            return split.Prepare(training, law, law);
        }
    }

    [Fact]
    public void ARejectedUpdateKeepsItsDiagnosticsAndReplaysTheReservedFit()
    {
        var model = Series([-0.5, 0.2, 0.1, 0.5, 0.9, -1]);
        var exact = model.ValidateForecasts("y", 1, 3, Short, refitEveryOrigin: true, checks: Limits, cancellationToken: Token);
        var report = model.ValidateForecasts("y", 1, 3, Short, minimumEffectiveSampleSize: 200, checks: Limits, cancellationToken: Token);
        Assert.True(report.IsComplete);
        Assert.Equal(0, report.ElpdDifference(exact));
        Assert.Equal(exact.Attempts.Select(a => a.Streams), report.Attempts.Select(a => a.Streams));
        Assert.Equal(["t3", "t4"], report.Attempts.Skip(1).Select(a => a.SourceOrigin));
        Assert.All(report.Attempts.Skip(1), a =>
        {
            Assert.True(a.Weights!.EffectiveSampleSize < 200);
            Assert.NotNull(a.RefitReason);
            Assert.True(a.Check!.Passed);
            Assert.True(a.IsReplacement);
            Assert.False(a.UsedApproximation);
        });
    }

    [Fact]
    public void ASharpChangeTriggersTheParetoCheckEvenWithoutAnEffectiveSizeMinimum()
    {
        var model = Series([-0.5, 0.2, 0.1, 0.5, 25, -1]);
        var report = model.ValidateForecasts("y", 1, 2, Short, checks: Limits, cancellationToken: Token);
        var last = report.Attempts[1];
        Assert.False(last.Weights!.Passed);
        Assert.True(last.Weights.ParetoK >= last.Weights.Threshold);
        Assert.True(last.IsReplacement);
        Assert.True(last.Check!.Passed);
        Assert.NotNull(last.Elpd);
    }

    [Fact]
    public void FailedSamplingChecksCannotSupplyDrawsToLaterOrigins()
    {
        var model = Series([-0.5, 0.2, 0.1, 0.5, 0.9, -1]);
        var report = model.ValidateForecasts("y", 1, 3, Short with { Draws = 2 }, cancellationToken: Token);
        Assert.Null(report.Elpd);
        Assert.All(report.Attempts, attempt =>
        {
            Assert.Equal(RefitStatus.CheckFailed, attempt.Status);
            Assert.Null(attempt.SourceOrigin);
            Assert.NotEmpty(attempt.Check!.Unavailable);
            Assert.Null(attempt.Predictions);
        });
    }

    [Fact]
    public void AnInvalidScheduleOrAnIncompatiblePredictionQuestionIsRefused()
    {
        double[] y = [-0.5, 0.2, 0.1, 0.5, 0.9, -1];
        var model = Series(y);
        Assert.Throws<ArgumentOutOfRangeException>(() => model.ValidateForecasts("y", 0, 2, Short, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => model.ValidateForecasts("y", 1, 0, Short, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => model.ValidateForecasts("y", 3, 4, Short, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => model.ValidateForecasts("y", 1, int.MaxValue, Short, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => model.ValidateForecasts("y", 1, 2, Short,
            minimumEffectiveSampleSize: double.NaN, cancellationToken: Token));
        Assert.Throws<OverflowException>(() => model.ValidateForecasts("y", 1, 2, Short with { Seed = ulong.MaxValue }, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("options.Draws",
            () => model.ValidateForecasts("y", 1, 2, Short with { Draws = 0 }, cancellationToken: Token));
        var unkeyed = new Model();
        var mu = unkeyed.Parameter("mu", new Normal(0, 1));
        unkeyed.Observe("y", new Normal(mu, 1), y);
        Assert.Throws<InvalidOperationException>(() => unkeyed.ValidateForecasts("y", 1, 2, Short, cancellationToken: Token));

        var original = Run(model);
        Assert.Throws<ArgumentException>(() => original.ElpdDifference(Run(model, origins: 3)));
        Assert.Throws<ArgumentException>(() => original.ElpdDifference(Run(model, horizon: 2)));
        Assert.Throws<ArgumentException>(() => original.ElpdDifference(Run(Series(y, "known future inputs"))));
        Assert.Throws<ArgumentException>(() => original.ElpdDifference(Run(Series(y, horizon: "one year"))));
        Assert.Throws<ArgumentException>(() => original.ElpdDifference(Run(Series(y.Reverse().ToArray()))));

        static ForecastValidationReport Run(Model series, int horizon = 1, int origins = 2) =>
            series.ValidateForecasts("y", horizon, origins, Short, checks: Limits, cancellationToken: Token);
    }

    [Fact]
    public void FailedAndCanceledOriginsKeepTheirKeysAndNeverSupplyPartialPredictions()
    {
        var model = Series([-0.5, 0.2, 0.1, 0.5, 0.9, -1]);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var result = model.ValidateForecasts("y", 1, 4, Short, split =>
        {
            if (split.Fold == 3)
            {
                throw new ArgumentException("No transform for this history.");
            }

            var training = new Model();
            var mu = training.Parameter("mu", new Normal(0, 1));
            return split.Prepare(training, new Normal(mu, 1), new Normal(mu, 1));
        }, minimumEffectiveSampleSize: 200, checks: Limits, progress: item =>
        {
            if (item is { Unit: 4, Status: RefitStatus.Scoring })
            {
                stop.Cancel();
            }
        }, cancellationToken: stop.Token);
        Assert.Equal(["t2", "t3", "t4", "t5"], result.Attempts.Select(a => a.Origin));
        Assert.Equal([RefitStatus.Succeeded, RefitStatus.Failed, RefitStatus.Canceled, RefitStatus.NotStarted],
            result.Attempts.Select(a => a.Status));
        Assert.Equal([7220UL, 7221UL, 7222UL, 7223UL], result.Attempts.Select(a => a.Options.Seed));
        Assert.IsType<ArgumentException>(result.Attempts[1].Failure);
        var canceled = result.Attempts[2];
        Assert.IsAssignableFrom<OperationCanceledException>(canceled.Failure);
        Assert.NotNull(canceled.Weights);
        Assert.NotNull(canceled.RefitReason);
        Assert.True(canceled.Check!.Passed);
        Assert.False(canceled.IsReplacement);
        Assert.False(result.IsComplete);
        Assert.Null(result.Elpd);
        Assert.Throws<InvalidOperationException>(() => result.ElpdDifference(result));
        Assert.All(result.Attempts.Skip(1), a =>
        {
            Assert.Null(a.Predictions);
            Assert.Null(a.Elpd);
        });
    }

    private static Model Series(double[] y, string conditioning = "history", string? horizon = null)
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), y);
        var keys = Enumerable.Range(1, y.Length).Select(i => $"t{i}").ToArray();
        model.IdentifyObservations(new ObservationTarget("y", keys, "measurement", conditioning, horizon));
        return model;
    }
}
