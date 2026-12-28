// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Bayesian.Sampling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Bayesian.Samples.Simulations;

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
    public void FailureReplaysWithoutReplacingTheOriginalOrPoolingRetries()
    {
        var jobs = Schedule.Plan(80, 3, 0, 0, Generator.Generate, attempts: 2);
        var rows = Schedule.Run(jobs, 2, false, FailOne, Token);
        var failed = Assert.Single(rows, row => row.Outcome == Outcome.Failed);
        Assert.Same(jobs[2], failed.Job);
        var retry = rows[3];
        Assert.Equal(1, retry.Job.Id.Attempt);
        Assert.Equal(Outcome.Completed, retry.Outcome);
        Assert.Same(failed.Job.Data, retry.Job.Data);
        Assert.Null(failed.Job.Streams.Intersect(retry.Job.Streams));
        Assert.Equal(failed, Assert.Single(Schedule.Run([failed.Job], 1, false, FailOne, Token)));
        var report = Report.Format(rows);
        Assert.Contains("attempt 0  completed 2/3  failed 1", report, StringComparison.Ordinal);
        Assert.Contains("attempt 1  completed 3/3  failed 0", report, StringComparison.Ordinal);
        Assert.Contains("unresolved", report, StringComparison.Ordinal);
        Assert.Contains("injected failure", report, StringComparison.Ordinal);

        Estimate FailOne(Job job, CancellationToken token) => job.Options.Seed == jobs[2].Options.Seed
            ? throw new InvalidOperationException("injected failure")
            : Fit(job, token);
    }

    [Fact]
    public void InvalidReplicatesBlockBothCandidatesAndLeaveTheComparisonUnresolved()
    {
        var jobs = Schedule.Plan(93, 0, 0, 1, (_, seed) => Generator.Tutoring(new Philox(seed), true, true, 1));
        var rows = Schedule.Run(jobs, 2, false, Fit, Token);
        Assert.Equal(8, rows.Length);
        Assert.All(rows, row => Assert.Equal(Outcome.Blocked, row.Outcome));
        var report = Report.Format(rows);
        Assert.Contains("completed 0/1  failed 0  blocked 1", report, StringComparison.Ordinal);
        Assert.Contains("Empty tutoring cell", report, StringComparison.Ordinal);
        Assert.DoesNotContain("RMSE", report, StringComparison.Ordinal);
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
        Assert.Contains("canceled 1  unattempted 0", Report.Format(rows), StringComparison.Ordinal);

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
