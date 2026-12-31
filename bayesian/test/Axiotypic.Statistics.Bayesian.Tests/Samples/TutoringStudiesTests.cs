// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.Samples.Simulations;

/// <summary>
/// Runs the tutoring models of the Simulations sample through <see cref="StudySimulation"/>. The sample has a scheduler of its
/// own, so the two can be compared fit by fit.
/// </summary>
public sealed class TutoringStudiesTests
{
    private const int Pupils = 60; // At each of three levels of prior attainment.
    private const ulong Seed = 718;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Each candidate has a run of its own. Both runs have the same seed, so they analyze the same data.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(nameof(Scenario.RandomStraight))]
    [InlineData(nameof(Scenario.TargetedCurved))]
    public void EachFitIsTheOneThatTheSchedulerOfTheSampleMakes(string name)
    {
        var scenario = Enum.Parse<Scenario>(name);
        var straight = Simulate(scenario, Candidate.Straight, Fit, workers: 1);
        var flexible = Simulate(scenario, Candidate.Flexible, Fit, workers: 4);

        var jobs = new List<Job>();
        foreach (var outcome in straight.Outcomes)
        {
            var study = outcome.Study;
            var random = RandomNumbers(straight, study);
            var dataSeed = random.NextUInt64();
            var data = Generator.Generate(scenario, dataSeed);

            // The sample wants a different seed for each fit, so compare the candidates one at a time below. It uses the last
            // two seeds only for the ranks of its calibration experiment.
            jobs.Add(new(new(scenario, study.Index, Candidate.Straight, 0, 0), data, dataSeed, Options(study.AnalysisSeed),
                (ulong)(2 * study.Index), (ulong)((2 * study.Index) + 1)));
        }

        foreach (var (candidate, report) in new[] { (Candidate.Straight, straight), (Candidate.Flexible, flexible) })
        {
            Job[] own = [.. jobs.Select(job => job with { Id = job.Id with { Candidate = candidate } })];
            var rows = Schedule.Run(own, workers: 4, reverse: true, Extract, Token);
            Assert.All(rows, row => Assert.Equal(Outcome.Completed, row.Outcome));
            Assert.Equal(rows.Select(row => row.Estimate), report.Outcomes.Select(outcome => outcome.Result));
            Assert.Equal(rows.Select(row => row.Job.Data.Truth), report.Outcomes.Select(outcome => outcome.Truth!.Value));
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AFailureOfOneCandidateLeavesTheOtherWithEveryStudy()
    {
        var straight = Simulate(Scenario.TargetedCurved, Candidate.Straight, FailOnce, workers: 2);
        var flexible = Simulate(Scenario.TargetedCurved, Candidate.Flexible, FailOnce, workers: 2);
        Assert.Equal((3, 0), (straight.Completed, straight.Failed));
        Assert.Equal((2, 1), (flexible.Completed, flexible.Failed));

        // The report of the failure still says which study it was and what was true.
        var failed = Assert.Single(flexible.Outcomes, outcome => outcome.Status == StudyStatus.Failed);
        Assert.Equal(straight.Outcomes[1].Study, failed.Study);
        Assert.Equal(straight.Outcomes[1].Truth, failed.Truth);
        Assert.Equal(0, straight.GetRate(estimate => estimate.Target.Mean > 1).Missing);
        Assert.Equal(1, flexible.GetRate(estimate => estimate.Target.Mean > 1).Missing);

        static Estimate FailOnce(Dataset data, StudyReplicate study, Candidate candidate, CancellationToken token) =>
            candidate == Candidate.Flexible && study.Index == 1
                ? throw new InvalidOperationException("injected failure")
                : Fit(data, study, candidate, token);
    }

    // The guide to simulated studies shows how to do this for a fit that failed or that you doubt.
    [Fact]
    [Trait("Tier", "Slow")]
    public void AStudyCanBeAnalyzedAgainOnTheSameData()
    {
        const Scenario Doubtful = Scenario.TargetedCurved;
        var report = Simulate(Doubtful, Candidate.Straight, Fit, workers: 2);
        var outcome = report.Outcomes[2];
        var data = Generate(Doubtful, RandomNumbers(report, outcome.Study));
        Assert.Equal(outcome.Result, Fit(data, outcome.Study, Candidate.Straight, Token));

        // Another seed gives other draws for the same question.
        var next = outcome.Study with { AnalysisSeed = unchecked(outcome.Study.AnalysisSeed + 1) };
        var again = Fit(data, next, Candidate.Straight, Token);
        Assert.NotEqual(outcome.Result.Target.Mean, again.Target.Mean);
        Assert.Equal(outcome.Result.Target.Mean, again.Target.Mean, 0.02);
    }

    [Fact]
    public void ACancellationDuringAFitStopsTheRunsAfterItToo()
    {
        const int Steps = 1000;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        CancelingTarget? target = null;
        var straight = Simulate(Scenario.RandomCurved, Candidate.Straight, CancelInTheSecondFit, workers: 1, source.Token);
        var flexible = Simulate(Scenario.RandomCurved, Candidate.Flexible, Fit, workers: 1, source.Token);
        Assert.Equal([StudyStatus.Completed, StudyStatus.Canceled, StudyStatus.NotStarted],
            straight.Outcomes.Select(outcome => outcome.Status));
        Assert.Equal(3, flexible.NotStarted);

        // The four starts take only a few steps, so a chain was running. It stopped long before the 4,800 draws of the fit.
        Assert.InRange(target!.Calls, Steps, 2 * Steps);

        Estimate CancelInTheSecondFit(Dataset data, StudyReplicate study, Candidate candidate, CancellationToken token)
        {
            if (study.Index != 1)
            {
                return Fit(data, study, candidate, token);
            }

            target = new CancelingTarget(CreateModel(data, candidate).Compile(), Steps, source);
            NutsSampler.Sample(target, Options(study.AnalysisSeed), cancellationToken: token);
            throw new InvalidOperationException("The fit did not notice the cancellation.");
        }
    }

    private static StudySimulationReport<Estimate> Simulate(Scenario scenario, Candidate candidate,
        Func<Dataset, StudyReplicate, Candidate, CancellationToken, Estimate> fit, int workers,
        CancellationToken? token = null) =>
        Assert.Single(StudySimulation.Run([Pupils], replicates: 3, Seed,
            generate: (_, random) =>
            {
                var data = Generate(scenario, random);
                return new SimulatedStudy<Dataset>(data, data.Truth);
            },
            analyze: (data, study, cancellationToken) => fit(data, study, candidate, cancellationToken),
            workers, cancellationToken: token ?? Token));

    private static Dataset Generate(Scenario scenario, IRandomSource random) => Generator.Generate(scenario, random.NextUInt64());

    // The first number of a study is the seed of its analysis. The rest make the data.
    private static Philox RandomNumbers(StudySimulationReport<Estimate> report, StudyReplicate study)
    {
        var random = PhiloxStreams.Create(report.Seed, report.Streams.Operation, report.Size, study.Index);
        Assert.Equal(study.AnalysisSeed, random.NextUInt64());
        return random;
    }

    private static Estimate Fit(Dataset data, StudyReplicate study, Candidate candidate, CancellationToken token) =>
        Extract(new(new(Scenario.RandomStraight, 0, candidate, 0, 0), data, 0, Options(study.AnalysisSeed), 0, 0), token);

    private static Estimate Extract(Job job, CancellationToken token) =>
        Experiments.Extract(job, CreateModel(job.Data, job.Id.Candidate), token);

    private static Model CreateModel(Dataset data, Candidate candidate) =>
        Candidates.Tutoring([.. data.Successes], [.. data.Trials], candidate == Candidate.Flexible);

    private static NutsOptions Options(ulong seed) => new(seed)
    {
        Warmup = 200,
        TargetAcceptance = 0.9,
        MaxDegreeOfParallelism = 1
    };

    // The density of a model that cancels the run after some steps of the sampler.
    private sealed class CancelingTarget(CompiledModel model, int steps, CancellationTokenSource source) : ILogDensity
    {
        public int CoordinateCount => model.CoordinateCount;

        public int Calls { get; private set; }

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            if (++Calls == steps)
            {
                source.Cancel();
            }

            return model.Evaluate(position, gradient);
        }
    }
}
