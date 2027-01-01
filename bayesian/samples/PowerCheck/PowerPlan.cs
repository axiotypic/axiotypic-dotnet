// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using static System.FormattableString;

namespace Axiotypic.Statistics.Bayesian.Samples.Planning;

// The plan is part of the source so that the choices and allowances are on record before the first fit.
internal sealed record PowerPlan(string Scenario, int Studies, int Workers, ulong? RetrySeed = null)
{
    internal const int GroupSize = 63;
    internal const ulong Seed = 726000;
    internal const int RetryStudy = 1;
    internal const double TrueGain = 0.5;
    internal const double PriorSd = 0.5;
    internal const double Threshold = 0.975;
    internal const double Level = 0.95;
    internal const double ExactPower = 0.765944;
    internal const double MaxDisagreement = 0.03;
    private const int StandardErrors = 4;
    internal static double DifferenceSd => Math.Sqrt(2.0 / GroupSize);
    internal double Allowance => StandardErrors * Math.Sqrt(ExactPower * (1 - ExactPower) / Studies);

    internal static PowerPlan Create(string scenario) => scenario switch
    {
        "run" => new(scenario, 4000, 4),
        "short" => new(scenario, 6, 4),
        "interrupt" => new(scenario, 6, 1, RetrySeed: 726001),
        _ => throw new InvalidDataException("Unknown study design.")
    };

    internal static NutsOptions Sampler(ulong seed) => new(seed)
    {
        Chains = 4,
        Warmup = 500,
        Draws = 2000,
        TargetAcceptance = 0.9,
        AdaptMass = true,
        InitialStepSize = null,
        MaxDepth = 10,
        MaxEnergyIncrease = 1000,
        MaxDegreeOfParallelism = 1
    };

    internal Dictionary<string, string> Settings()
    {
        var fit = Sampler(Seed);
        return new()
        {
            ["scenario"] = Scenario,
            ["schedule"] = Invariant($"{Studies} studies, {GroupSize} per group, seed {Seed}"),
            ["workers"] = Invariant($"{Workers}"),
            ["generator"] = Invariant($"Normal difference of two means, gain {TrueGain}, known score SD 1"),
            ["analysis"] = Invariant($"Normal likelihood with known variance 2/{GroupSize}, normal prior with mean 0 and SD {PriorSd}"),
            ["claim"] = Invariant($"CheckSampling passes and Pr(gain > 0) > {Threshold}"),
            ["interval"] = Invariant($"Wilson, level {Level}, count missing first as misses then as claims"),
            ["check"] = Invariant($"Power {ExactPower} within {StandardErrors} standard errors, disagreement at most {MaxDisagreement}"),
            ["chains"] = Invariant($"BayesianFit run 0, {fit.Chains} chains, {fit.MaxDegreeOfParallelism} worker per fit"),
            ["warmup"] = Invariant($"{fit.Warmup}"),
            ["draws"] = Invariant($"{fit.Draws}"),
            ["adaptation"] = Invariant($"Target {fit.TargetAcceptance}, adapt mass {fit.AdaptMass}, search for initial step size"),
            ["limits"] = Invariant($"Depth {fit.MaxDepth}, energy increase {fit.MaxEnergyIncrease}"),
            ["retry"] = RetrySeed is { } seed
                ? Invariant($"Report 1 repeats study {RetryStudy} of report 0 on the same data with seed {seed}. Count only report 0.")
                : "None"
        };
    }

    internal static double Generate(IRandomSource random) => TrueGain + (DifferenceSd * NormalDistribution.Standard.Sample(random));

    private static Philox Stream(ulong seed, int study) =>
        PhiloxStreams.Create(seed, RandomStreamOperation.NumericsStudySimulation, GroupSize, study);

    internal static double Replay(int study)
    {
        var random = Stream(Seed, study);
        _ = random.NextUInt64(); // StudySimulation takes the first number for the fit.
        return Generate(random);
    }

    // The posterior mean is k times the observed difference, with variance k times its sampling variance.
    internal static bool ExactClaim(int study)
    {
        var k = PriorSd * PriorSd / ((PriorSd * PriorSd) + (DifferenceSd * DifferenceSd));
        return Replay(study) > NormalDistribution.Standard.Quantile(Threshold) * DifferenceSd / Math.Sqrt(k);
    }

    internal void CheckStreams()
    {
        var seeds = Enumerable.Range(0, Studies).Select(i => Stream(Seed, i).NextUInt64());
        CheckStreams(RetrySeed is { } seed ? seeds.Append(Stream(seed, 0).NextUInt64()) : seeds);
    }

    // Every fit uses run zero and starts at chain zero. Even two and four chains overlap if the fit seed repeats.
    internal static void CheckStreams(IEnumerable<ulong> seeds)
    {
        var seen = new HashSet<ulong>();
        foreach (var seed in seeds)
        {
            if (!seen.Add(seed))
            {
                throw new InvalidDataException("Overlapping NUTS chains.");
            }
        }
    }
}
