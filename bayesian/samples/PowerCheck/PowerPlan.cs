// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Samples.Planning;

// One scenario, candidate and fold per file. Study numbers start at zero. Each retry names its original study.
internal sealed record Job(int Study, int Attempt, ulong FitSeed, int Chains);

internal sealed record Streams(string Scheme, RandomStreamOperation Data, RandomStreamOperation Fit, int FitRun);

internal sealed record Sampler(int Warmup, int Draws, double TargetAcceptance, bool AdaptMass, double? InitialStepSize,
    int MaxDepth, double MaxEnergyIncrease, int WorkersPerFit)
{
    internal NutsOptions Options(Job job) => new(job.FitSeed)
    {
        Chains = job.Chains,
        Warmup = Warmup,
        Draws = Draws,
        TargetAcceptance = TargetAcceptance,
        AdaptMass = AdaptMass,
        InitialStepSize = InitialStepSize,
        MaxDepth = MaxDepth,
        MaxEnergyIncrease = MaxEnergyIncrease,
        MaxDegreeOfParallelism = WorkersPerFit
    };
}

internal sealed record Design(string Scenario, int Studies, int GroupSize, ulong Seed, Streams Streams, string Generator, double TrueGain,
    double ScoreSd, string Candidate, double PriorSd, int Fold, string Decision, double Threshold, string Interval,
    double Level, double ExactPower, int StandardErrors, double MaxDisagreement, Sampler Sampler)
{
    internal double DifferenceSd => ScoreSd * Math.Sqrt(2.0 / GroupSize);
    internal double Allowance => StandardErrors * Math.Sqrt(ExactPower * (1 - ExactPower) / Studies);

    internal double Generate(IRandomSource random) => TrueGain + (DifferenceSd * NormalDistribution.Standard.Sample(random));

    // The posterior mean is k times the observed difference, with variance k times its sampling variance.
    internal bool ExactClaim(double difference)
    {
        var k = PriorSd * PriorSd / ((PriorSd * PriorSd) + (DifferenceSd * DifferenceSd));
        return difference > NormalDistribution.Standard.Quantile(Threshold) * DifferenceSd / Math.Sqrt(k);
    }

    internal double Replay(int study)
    {
        var random = Stream(study);
        _ = random.NextUInt64(); // Analysis seed of the original attempt.
        return Generate(random);
    }

    internal Philox Stream(int study) => PhiloxStreams.Create(Seed, Streams.Data, GroupSize, study);
}

internal sealed record PowerPlan(Design Design, Job[] Jobs)
{
    internal static PowerPlan Create(string scenario)
    {
        var count = scenario switch
        {
            "run" => 4000,
            "short" or "interrupt" => 6,
            _ => throw new InvalidDataException("Unknown study design.")
        };
        var design = new Design(scenario, count, GroupSize: 63, Seed: 726000,
            Streams: new(PhiloxStreams.Scheme, RandomStreamOperation.NumericsStudySimulation, RandomStreamOperation.BayesianFit, 0),
            Generator: "Normal difference of two independent means, known score SD", TrueGain: 0.5, ScoreSd: 1,
            Candidate: "Normal likelihood, normal prior centered at zero", PriorSd: 0.5, Fold: 0,
            Decision: "CheckSampling must pass and Pr(gain > 0) must exceed the threshold", Threshold: 0.975,
            Interval: "Wilson, missing studies first all misses then all claims", Level: 0.95,
            ExactPower: 0.765944, StandardErrors: 4, MaxDisagreement: 0.03,
            Sampler: new(Warmup: 500, Draws: 2000, TargetAcceptance: 0.9, AdaptMass: true, InitialStepSize: null,
                MaxDepth: 10, MaxEnergyIncrease: 1000, WorkersPerFit: 1));

        // StudySimulation takes the first word of the study's stream as the analysis seed, then generates the data.
        var jobs = new List<Job>();
        for (var i = 0; i < count; i++)
        {
            jobs.Add(new(i, 0, design.Stream(i).NextUInt64(), 4));
        }

        if (scenario == "interrupt")
        {
            jobs.Add(new(1, 1, 726001, 4));
        }

        return new(design, [.. jobs]);
    }

    // Check the actual assignments before comparing them with the schedule that this version of the sample supports.
    internal void Validate()
    {
        var expected = Create(Design.Scenario);
        if (Design != expected.Design || Jobs.Length != expected.Jobs.Length)
        {
            throw new InvalidDataException("The design or number of jobs changed.");
        }

        var streams = new Dictionary<ulong, PhiloxStreamRange>();
        foreach (var job in Jobs)
        {
            if (job is null || job.Chains <= 0)
            {
                throw new InvalidDataException("Missing job or chains.");
            }

            var range = new PhiloxStreamRange(job.FitSeed, Design.Streams.Fit, job.Chains, Design.Streams.FitRun);
            if (streams.TryGetValue(job.FitSeed, out var earlier) && earlier.Intersect(range) is not null)
            {
                throw new InvalidDataException("Overlapping NUTS chains.");
            }

            streams.Add(job.FitSeed, range);
        }

        if (!Jobs.SequenceEqual(expected.Jobs))
        {
            throw new InvalidDataException("The study, attempt or stream assignment changed.");
        }
    }
}
