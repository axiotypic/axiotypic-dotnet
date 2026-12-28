// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Samples.Simulations;

internal enum Scenario { Recovery, Weak, Calibration, RandomStraight, TargetedStraight, RandomCurved, TargetedCurved }
internal enum Candidate { Rate, IgnoreData, OmitJacobian, Straight, Flexible }
internal enum Outcome { Unattempted, Completed, Blocked, Failed, Canceled }

internal sealed record Dataset(double Truth, ImmutableArray<int> Successes, ImmutableArray<int> Trials,
    ImmutableArray<double> Probabilities = default, string? Blocked = null);

internal readonly record struct JobId(Scenario Scenario, int Dataset, Candidate Candidate, int Fold, int Attempt);
internal sealed record Job(JobId Id, Dataset Data, ulong DataSeed, NutsOptions Options, ulong ParameterTies,
    ulong LikelihoodTies)
{
    internal PhiloxStreamRange Streams => new(Options.Seed, RandomStreamOperation.BayesianFit, Options.Chains);
}

internal sealed record Estimate(ElementSummary Target, string Findings, int? ParameterRank = null,
    int? LikelihoodRank = null, double? PredictionError = null);

internal sealed record Result(Job Job, Outcome Outcome = Outcome.Unattempted, Estimate? Estimate = null,
    string? Reason = null);

internal static class Schedule
{
    // One dataset per replicate. Fold zero uses the full dataset. An extra attempt is a new row.
    internal static Job[] Plan(ulong seed, int recovery, int calibration, int stress,
        Func<Scenario, ulong, Dataset> generate, int attempts = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attempts);
        var jobs = new List<Job>();
        foreach (var scenario in Enum.GetValues<Scenario>())
        {
            (int Count, Candidate[] Candidates) design = scenario switch
            {
                Scenario.Recovery or Scenario.Weak => (recovery, [Candidate.Rate]),
                Scenario.Calibration => (calibration, [Candidate.Rate, Candidate.IgnoreData, Candidate.OmitJacobian]),
                _ => (stress, [Candidate.Straight, Candidate.Flexible])
            };
            ArgumentOutOfRangeException.ThrowIfNegative(design.Count);
            for (var i = 0; i < design.Count; i++)
            {
                var dataSeed = NextSeed();
                var data = generate(scenario, dataSeed);
                foreach (var candidate in design.Candidates)
                {
                    var id = new JobId(scenario, i, candidate, 0, 0);
                    var options = new NutsOptions(NextSeed())
                    {
                        Chains = 4,
                        Warmup = 200,
                        Draws = 1000,
                        TargetAcceptance = 0.9,
                        MaxDegreeOfParallelism = 1
                    };
                    jobs.Add(new(id, data, dataSeed, options, NextSeed(), NextSeed()));
                }
            }
        }

        // Reserve retries only after the entire first pass. Increasing the budget must
        // leave every existing slot, generated dataset and stream assignment intact.
        var originals = jobs.Count;
        for (var attempt = 1; attempt < attempts && originals > 0; attempt++)
        {
            for (var i = 0; i < originals; i++)
            {
                var job = jobs[i];
                jobs.Add(job with
                {
                    Id = job.Id with { Attempt = attempt },
                    Options = job.Options with { Seed = NextSeed() },
                    ParameterTies = NextSeed(),
                    LikelihoodTies = NextSeed()
                });
            }
        }

        return [.. jobs];

        ulong NextSeed() => checked(seed++);
    }

    // The fit seed is unique within a plan. For a retry, select the next reserved
    // attempt by identity, even if the caller changed the execution order.
    internal static Job? Select(Job[] jobs, ulong fitSeed, bool retry)
    {
        var job = Array.Find(jobs, item => item.Options.Seed == fitSeed);
        if (job is null || !retry)
        {
            return job;
        }

        var next = job.Id with { Attempt = checked(job.Id.Attempt + 1) };
        return Array.Find(jobs, item => item.Id == next);
    }

    internal static Result[] Run(Job[] jobs, int workers, bool reverse,
        Func<Job, CancellationToken, Estimate> fit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workers);
        Validate(jobs);
        var results = jobs.Select(job => new Result(job)).ToArray();
        Parallel.For(0, jobs.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, (index, loop) =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                loop.Stop();
                return;
            }

            var slot = reverse ? jobs.Length - 1 - index : index;
            var job = jobs[slot];
            if (job.Data.Blocked is { } reason)
            {
                results[slot] = new(job, Outcome.Blocked, Reason: reason);
                return;
            }

            try
            {
                var estimate = fit(job, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                results[slot] = new(job, Outcome.Completed, estimate);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                results[slot] = new(job, Outcome.Canceled, Reason: "Canceled during fit or scoring");
                loop.Stop();
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or ArithmeticException or AggregateException)
            {
                results[slot] = new(job, Outcome.Failed, Reason: error.GetBaseException().Message);
            }
        });
        return results;
    }

    private static void Validate(Job[] jobs)
    {
        var ids = new HashSet<JobId>();
        var data = new Dictionary<(Scenario, int), (ulong Seed, Dataset Data)>();
        var seeds = new HashSet<ulong>();
        var fits = new Dictionary<ulong, PhiloxStreamRange>();
        foreach (var job in jobs)
        {
            if (!ids.Add(job.Id) || job.Options.MaxDegreeOfParallelism != 1)
            {
                throw new ArgumentException("Each job needs a unique ID and one worker.");
            }

            var key = (job.Id.Scenario, job.Id.Dataset);
            if (data.TryAdd(key, (job.DataSeed, job.Data)))
            {
                Reserve(job.DataSeed);
            }
            else if (data[key].Seed != job.DataSeed || !ReferenceEquals(data[key].Data, job.Data))
            {
                throw new ArgumentException("Candidates must share the original dataset.");
            }

            // Two and four chains under one seed share children zero and one.
            var range = job.Streams;
            if (fits.TryGetValue(range.Seed, out var previous) && previous.Intersect(range) is not null)
            {
                throw new ArgumentException("Overlapping NUTS chains.");
            }

            fits.Add(range.Seed, range);
            Reserve(range.Seed);
            Reserve(job.ParameterTies);
            Reserve(job.LikelihoodTies);
        }

        void Reserve(ulong seed)
        {
            if (!seeds.Add(seed))
            {
                throw new ArgumentException("Reused simulation seed.");
            }
        }
    }
}
