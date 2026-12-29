// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Samples.Simulations;

public sealed class SimulationScheduleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void WorkerCountAndOrderLeaveFreshFitsInTheirOriginalSlots()
    {
        var jobs = Schedule.Plan(10, 1, 1, 0, Generator.Generate);
        var serial = Schedule.Run(jobs, 1, false, Fit, Token);
        var parallel = Schedule.Run(jobs, 3, true, Fit, Token);
        Assert.All(serial, row => Assert.Equal(Outcome.Completed, row.Outcome));
        Assert.Equal(serial, parallel);
        Assert.Same(jobs[2].Data, jobs[3].Data);
        Assert.Same(jobs[2].Data, jobs[4].Data);
        Assert.All(jobs, job => Assert.Equal(1, job.Options.MaxDegreeOfParallelism));
    }

    [Fact]
    public void RejectsSharedChainsAndTieStreamsBeforeStarting()
    {
        var jobs = Schedule.Plan(40, 1, 0, 0, Generator.Generate);
        var first = jobs[0] with { Options = jobs[0].Options with { Chains = 2 } };
        var collision = jobs[1] with { Options = jobs[1].Options with { Seed = first.Options.Seed } };
        Assert.Equal(2, first.Streams.Intersect(collision.Streams)!.Count);
        var error = Assert.Throws<ArgumentException>(() => Schedule.Run([first, collision], 2, false, Fit, Token));
        Assert.Contains("Overlapping", error.Message, StringComparison.Ordinal);
        var reused = jobs[1] with { LikelihoodTies = first.ParameterTies };
        Assert.Throws<ArgumentException>(() => Schedule.Run([first, reused], 1, false, Fit, Token));
        var unbounded = first with { Options = first.Options with { MaxDegreeOfParallelism = 2 } };
        Assert.Throws<ArgumentException>(() => Schedule.Run([unbounded], 1, false, Fit, Token));
        Assert.Throws<OverflowException>(() => Schedule.Plan(ulong.MaxValue, 1, 0, 0, Generator.Generate));
    }

    [Fact]
    public void ReservingRetriesLeavesEveryEarlierSlotAndStreamIntact()
    {
        var original = Schedule.Plan(10, 2, 2, 1, Generator.Generate);
        var twice = Schedule.Plan(10, 2, 2, 1, Generator.Generate, attempts: 2);
        var extended = Schedule.Plan(10, 2, 2, 1, Generator.Generate, attempts: 3);
        Assert.Equal(3 * original.Length, extended.Length);
        Assert.Equal(original.Select(Assignment), twice.Take(original.Length).Select(Assignment));
        Assert.Equal(twice.Select(Assignment), extended.Take(twice.Length).Select(Assignment));

        // The first two recovery datasets still start at seeds 10 and 14.
        Assert.Equal(14UL, extended[1].DataSeed);
        var streams = new HashSet<ulong>(original.Select(job => job.DataSeed));
        foreach (var job in extended)
        {
            Assert.True(streams.Add(job.Options.Seed));
            Assert.True(streams.Add(job.ParameterTies));
            Assert.True(streams.Add(job.LikelihoodTies));
            var first = Assert.Single(extended, other => other.Id == (job.Id with { Attempt = 0 }));
            Assert.Same(first.Data, job.Data);
            Assert.Equal(first.DataSeed, job.DataSeed);
        }

        static (JobId, ulong, NutsOptions, ulong, ulong) Assignment(Job job) =>
            (job.Id, job.DataSeed, job.Options, job.ParameterTies, job.LikelihoodTies);
    }

    [Fact]
    public void FailureReplaysWithoutReplacingTheOriginalOrPoolingRetries()
    {
        var jobs = Schedule.Plan(80, 3, 0, 0, Generator.Generate, attempts: 2);
        var rows = Schedule.Run(jobs, 2, false, FailOne, Token);
        var failed = Assert.Single(rows, row => row.Outcome == Outcome.Failed);
        Assert.Same(jobs[1], failed.Job);
        var retry = Assert.Single(rows, row => row.Job.Id == (failed.Job.Id with { Attempt = 1 }));
        Assert.Equal(1, retry.Job.Id.Attempt);
        Assert.Equal(Outcome.Completed, retry.Outcome);
        Assert.Same(failed.Job.Data, retry.Job.Data);
        Assert.Null(failed.Job.Streams.Intersect(retry.Job.Streams));
        Assert.Equal(failed, Assert.Single(Schedule.Run([failed.Job], 1, false, FailOne, Token)));
        var rebuilt = Schedule.Plan(80, 3, 0, 0, Generator.Generate, attempts: 2);
        Array.Reverse(rebuilt);
        var replayJob = Schedule.Select(rebuilt, failed.Job.Options.Seed, retry: false);
        Assert.NotNull(replayJob);
        Assert.Equal(failed.Job.Id, replayJob.Id);
        Assert.Equal(failed.Job.Data.Successes.ToArray(), replayJob.Data.Successes.ToArray());
        var replay = Assert.Single(Schedule.Run([replayJob], 1, false, FailOne, Token));
        Assert.Equal(Outcome.Failed, replay.Outcome);
        Assert.Equal(failed.Reason, replay.Reason);
        Assert.Equal(Report.Single(failed, false), Report.Single(replay, false));
        Assert.Contains("injected failure", Report.Single(replay, false), StringComparison.Ordinal);
        var retryJob = Schedule.Select(rebuilt, failed.Job.Options.Seed, retry: true);
        Assert.NotNull(retryJob);
        Assert.Equal(retry.Estimate, Assert.Single(Schedule.Run([retryJob], 1, false, Fit, Token)).Estimate);
        Assert.Null(Schedule.Select(rebuilt, retryJob.Options.Seed, retry: true));
        Assert.Null(Schedule.Select(rebuilt, failed.Job.DataSeed, retry: false));
        var report = Report.Format(rows);
        Assert.Contains("attempt 0, 2 of 3 completed, 1 failed", report, StringComparison.Ordinal);
        Assert.Contains("attempt 1, 3 of 3 completed, 0 failed", report, StringComparison.Ordinal);
        Assert.Contains("unresolved", report, StringComparison.Ordinal);
        Assert.Contains("injected failure", report, StringComparison.Ordinal);

        Estimate FailOne(Job job, CancellationToken token) => job.Options.Seed == jobs[1].Options.Seed
            ? throw new InvalidOperationException("injected failure")
            : Fit(job, token);
    }

    [Fact]
    public void AFailedFoldDoesNotChangeTheOtherDenominator()
    {
        var jobs = Schedule.Plan(40, 1, 0, 0, Generator.Generate, attempts: 2);
        var first = jobs[0];
        var second = jobs[2] with { Id = first.Id with { Fold = 1 } };
        var rows = Schedule.Run([first, second], 2, true, (job, token) =>
            job.Id.Fold == 0 ? Fit(job, token) : throw new InvalidOperationException("Missing training data."), Token);
        var report = Report.Format(rows);
        Assert.Contains("fold 0, attempt 0, 1 of 1 completed, 0 failed", report, StringComparison.Ordinal);
        Assert.Contains("fold 1, attempt 0, 0 of 1 completed, 1 failed", report, StringComparison.Ordinal);
        Assert.Equal(1, Report.ExitCode(rows));
        Assert.Contains("unresolved", report, StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidReplicatesBlockBothCandidatesAndLeaveTheComparisonUnresolved()
    {
        var jobs = Schedule.Plan(93, 0, 0, 1, (_, seed) => Generator.Tutoring(new Philox(seed), true, true, 1));
        var rows = Schedule.Run(jobs, 2, false, Fit, Token);
        Assert.Equal(8, rows.Length);
        Assert.All(rows, row => Assert.Equal(Outcome.Blocked, row.Outcome));
        Assert.Equal(0, Report.ExitCode(rows));
        var report = Report.Format(rows);
        Assert.Contains("0 of 1 completed, 0 failed and 1 could not start", report, StringComparison.Ordinal);
        Assert.Contains("Empty tutoring cell", report, StringComparison.Ordinal);
        Assert.DoesNotContain("RMSE", report, StringComparison.Ordinal);
        Assert.Contains("Empty tutoring cell", Report.Single(rows[0], false), StringComparison.Ordinal);
    }

    [Fact]
    public void CancellationInsideTheSamplerPreservesTheRemainingSlots()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var jobs = Schedule.Plan(101, 2, 0, 0, Generator.Generate);
        var rows = Schedule.Run(jobs, 1, false, CancelDuringFit, source.Token);
        Assert.Equal(jobs, rows.Select(row => row.Job));
        Assert.Equal([Outcome.Completed, Outcome.Canceled, Outcome.Unattempted, Outcome.Unattempted],
            rows.Select(row => row.Outcome).ToArray());
        Assert.Contains("canceled 1 and left 0 unattempted", Report.Format(rows), StringComparison.Ordinal);
        Assert.Equal(1, Report.ExitCode(rows[..2]));
        Assert.Equal(1, Report.ExitCode([rows[2]]));
        Assert.Contains("Canceled during fit or scoring", Report.Single(rows[1], false), StringComparison.Ordinal);
        Assert.Contains("Unattempted", Report.Single(rows[2], false), StringComparison.Ordinal);

        Estimate CancelDuringFit(Job job, CancellationToken token)
        {
            if (job.Id == jobs[1].Id)
            {
                NutsSampler.Sample(new CancelingTarget(source), job.Options, cancellationToken: token);
                throw new InvalidOperationException("The fit did not observe cancellation.");
            }

            return Fit(job, token);
        }
    }

    private static Estimate Fit(Job job, CancellationToken token) =>
        Experiments.Extract(job, Candidates.Rate(job.Data.Successes[0], job.Data.Trials[0],
            job.Id.Candidate == Candidate.IgnoreData, job.Id.Candidate == Candidate.OmitJacobian), token);

    private sealed class CancelingTarget(CancellationTokenSource source) : ILogDensity
    {
        private int _calls;
        public int CoordinateCount => 1;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            if (++_calls == 5)
            {
                source.Cancel();
            }

            gradient[0] = -position[0];
            return -0.5 * position[0] * position[0];
        }
    }
}
