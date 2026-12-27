#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Bayesian/Axiotypic.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Twenty batches of ten trials come from process A or B. How many more successes should we expect in a batch from B?
//
// Two models can reproduce how much the batches vary and still disagree about the processes. Fit them to one set of
// counts under two sets of labels, and see which model predicts a batch better each time.
using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Bayesian;
using Axiotypic.Modeling;

const int Simulations = 8000;

// Made-up counts. Only the labels differ between the two experiments. The balanced labels put complementary counts,
// such as one and nine successes, in the same process.
ImmutableArray<Batch> batches =
[
    new("b01", 1, 10, 'A', 'A'), new("b02", 1, 10, 'A', 'B'), new("b03", 2, 10, 'A', 'A'), new("b04", 2, 10, 'A', 'B'),
    new("b05", 2, 10, 'A', 'A'), new("b06", 3, 10, 'A', 'B'), new("b07", 3, 10, 'A', 'A'), new("b08", 4, 10, 'A', 'B'),
    new("b09", 5, 10, 'A', 'A'), new("b10", 5, 10, 'A', 'B'), new("b11", 5, 10, 'B', 'B'), new("b12", 5, 10, 'B', 'A'),
    new("b13", 6, 10, 'B', 'B'), new("b14", 7, 10, 'B', 'A'), new("b15", 7, 10, 'B', 'B'), new("b16", 8, 10, 'B', 'A'),
    new("b17", 8, 10, 'B', 'B'), new("b18", 8, 10, 'B', 'A'), new("b19", 9, 10, 'B', 'B'), new("b20", 9, 10, 'B', 'A'),
];
var counts = Response.Binomial([.. batches.Select(batch => batch.Successes)], [.. batches.Select(batch => batch.Trials)]);

Run("original", batch => batch.Original, 100);
Print($"");
Run("balanced", batch => batch.Balanced, 200);

// Each set of labels is a separate experiment. Never add its scores to those of the other one.
void Run(string name, Func<Batch, char> label, ulong seed)
{
    ImmutableArray<int> process = [.. batches.Select(batch => label(batch) == 'A' ? 0 : 1)];
    var observed = Statistics(i => batches[i].Successes);
    var deviation = Math.Sqrt(observed.Spread / (batches.Length * (batches.Length - 1)));
    Print($"Labels: {name}");
    Print($"Observed: standard deviation {deviation:F4}, absolute gap between process means {observed.Gap:F4}");

    // Decide before fitting which models could enter an average. The simple baseline is here only for comparison.
    var settings = new NutsOptions(seed) { Chains = 4, Warmup = 500, Draws = 2000 };
    const string Rate = "Beta(2, 2) rate";
    ImmutableArray<Attempt> attempts =
    [
        Examine(new(1, "common", "simplest baseline", Rate, false), Common, settings),
        Examine(new(2, "varying", "let any batch differ", "Beta(2, 2) mean, LogNormal(1, 1) size", true),
            Varying, settings with { Seed = seed + 10 }),
        // One step per path and very few draws. This trial is meant to fail its checks.
        Examine(new(3, "separate", "quick trial", Rate + " for A and B", true),
            Separate, settings with { Seed = seed + 20, Warmup = 20, Draws = 50, MaxDepth = 1 }),
        Examine(new(4, "separate", "repeat 3 with longer paths", Rate + " for A and B", true),
            Separate, settings with { Seed = seed + 30 }),
    ];
    Report(attempts);

    // Fit every model to a fresh graph.
    Model Common()
    {
        var model = new Model();
        model.Observe("successes", new Binomial(model.Parameter("rate", new Beta(2, 2))), counts);
        return model;
    }

    Model Varying()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Beta(2, 2));
        var size = model.Parameter("size", new LogNormal(1, 1));
        model.Observe("successes", BetaBinomial.FromMeanAndConcentration(mean, size), counts);
        return model;
    }

    Model Separate()
    {
        var model = new Model();
        var a = model.Parameter("a", new Beta(2, 2));
        var b = model.Parameter("b", new Beta(2, 2));
        model.Deterministic("difference", 10 * (b - a));
        var rate = Functions.Gather(Functions.Concat(a, b), process.AsSpan());
        model.Observe("successes", new Binomial(rate), counts);
        return model;
    }

    // The labels stay outside the models, so the same check applies to a model that ignores them.
    (double Spread, double Gap) Statistics(Func<int, double> successes)
    {
        double sum = 0, squares = 0, gap = 0;
        for (var i = 0; i < batches.Length; i++)
        {
            var value = successes(i);
            sum += value;
            squares += value * value;
            gap += process[i] == 1 ? value : -value;
        }

        // The spread is a multiple of the variance. It stays a whole number, so a simulation can tie with the data.
        // Each process has ten batches.
        return ((batches.Length * squares) - (sum * sum), Math.Abs(gap) / 10);
    }

    // Compare whole simulated datasets with the data. Counts tie often, so work out each tail separately.
    Check CheckCounts(Predictions draws)
    {
        (double Spread, double Gap) At(JointDraw draw) => Statistics(i => draw["successes", i]);
        var weights = draws.Weights();
        var meanGap = weights.Select((weight, i) => weight * At(draws.GetDraw(i / draws.Draws, i % draws.Draws)).Gap).Sum();
        return new(draws.Probability(draw => At(draw).Spread >= observed.Spread),
            draws.Probability(draw => At(draw).Gap >= observed.Gap),
            draws.Probability(draw => At(draw).Gap <= observed.Gap), meanGap);
    }

    Attempt Examine(Plan plan, Func<Model> build, NutsOptions options)
    {
        // The library separates the random streams of the prior, the fit and the simulations. Only the two simulations
        // need different seeds.
        var model = build().Compile();
        var before = CheckCounts(model.Simulate(model.SamplePrior(Simulations, options.Seed), options.Seed));
        var fit = model.Sample(options);
        var sampling = Sampling.Of(fit);
        if (!sampling.Passed)
        {
            return new(plan, options.Seed, before, null, sampling, new Unavailable("the sampling checks failed"), null);
        }

        // A model that has no labels cannot expect any difference. That zero is an assumption and not an estimate.
        Estimate difference = plan.Model == "separate" ? Sampled.Of(fit["difference"].Summary()) : new StructuralZero();
        return new(plan, options.Seed, before, CheckCounts(model.Simulate(fit, options.Seed + 1)), sampling, difference,
            model.LogLikelihood(fit, "successes").Loo());
    }

    void Report(ImmutableArray<Attempt> rows)
    {
        Print($"");
        Print($"{"attempt",-7} {"model",-8} {"seed",4} {"purpose",-26} {"average",-7} priors");
        foreach (var (plan, used, _, _, _, _, _) in rows)
        {
            Print($"{plan.Number,-7} {plan.Model,-8} {used,4} {plan.Purpose,-26} {(plan.Average ? "yes" : "no"),-7} {plan.Priors}");
        }

        Print($"");
        Print($"Share of simulated datasets at least as spread out, with at least the gap and with at most the gap");
        Print($"{"attempt",-7} {"from",-9} {"spread",7} {"gap >=",7} {"gap <=",7} {"mean gap",9}");
        foreach (var row in rows)
        {
            PrintCheck(row.Plan.Number, "prior", row.Prior);
            PrintCheck(row.Plan.Number, "posterior", row.Posterior);
        }

        Print($"");
        Print($"{"attempt",-7} {"divergent",9} {"depth",6} {"R-hat",7} {"bulk ESS",9} {"tail ESS",9} {"E-BFMI",7} sampling");
        foreach (var row in rows)
        {
            var s = row.Sampling;
            var effective = Text($"{s.BulkEss,9:F0} {s.TailEss,9:F0}");
            var verdict = s.Passed ? "passed" : "failed";
            Print($"{row.Plan.Number,-7} {s.Divergences,9} {s.DepthHits,6} {s.RHat,7:F4} {effective} {s.Ebfmi,7:F2} {verdict}");
        }

        Print($"");
        Print($"{"attempt",-7} {"ELPD",9} {"Pareto warnings",15} expected difference, B minus A");
        foreach (var row in rows)
        {
            var score = row.Score is { } known ? Text($"{known.Elpd,9:F4} {known.WarningCount,15}") : $"{"-",9} {"-",15}";
            Print($"{row.Plan.Number,-7} {score} {Describe(row.Difference)}");
        }

        // A failed fit or an unreliable score has no rank. An average also needs the choice made before fitting.
        var ranked = rows.Where(row => row.Score is { WarningCount: 0 }).OrderByDescending(row => row.Score!.Elpd).ToArray();
        Print($"");
        Print($"Ranking by ELPD: {Numbers(ranked)}");
        Print($"Left out of the ranking: {Numbers(rows.Except(ranked))}");
        Print($"Eligible for averaging: {Numbers(rows.Where(row => row.Plan.Average && ranked.Contains(row)))}");

        // Positive changes favor the first model of each pair.
        Print($"");
        PrintChange("varying minus common", rows[1], rows[0]);
        if (PrintChange("separate minus varying", rows[3], rows[1]) is { } change)
        {
            Print($"{"batch",-5} {"process",-7} {"successes",9} {"trials",6} {"change",8}");
            foreach (var (batch, value) in batches.Zip(change.PointwiseDifferences))
            {
                Print($"{batch.Key,-5} {label(batch),-7} {batch.Successes,9} {batch.Trials,6} {value,8:F4}");
            }
        }
    }
}

static ModelComparison? PrintChange(string name, Attempt candidate, Attempt reference)
{
    if (candidate.Score is not { WarningCount: 0 } first || reference.Score is not { WarningCount: 0 } second)
    {
        Print($"ELPD {name}: unavailable");
        return null;
    }

    var change = ModelComparison.Compare(reference: second, candidate: first);
    Print($"ELPD {name}: {change.ElpdDifference:F4}, paired standard error {change.StandardError:F4}");
    return change;
}

static void PrintCheck(int attempt, string source, Check? check)
{
    var shares = check is { } known
        ? Text($"{known.Spread,7:F4} {known.GapAtLeast,7:F4} {known.GapAtMost,7:F4} {known.MeanGap,9:F4}")
        : $"{"-",7} {"-",7} {"-",7} {"-",9}";
    Print($"{attempt,-7} {source,-9} {shares}");
}

static string Describe(Estimate estimate) => estimate switch
{
    StructuralZero => "0 by construction",
    Sampled found => Text($"{found.Mean:F4}, 90% interval {found.Lower:F4} to {found.Upper:F4}"),
    Unavailable missing => $"unavailable because {missing.Reason}",
};

static string Numbers(IEnumerable<Attempt> rows) => string.Join(", ", rows.Select(row => row.Plan.Number));

static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

static void Print(FormattableString text) => Console.WriteLine(Text(text));

/// <summary>One batch and its process in each experiment.</summary>
internal sealed record Batch(string Key, int Successes, int Trials, char Original, char Balanced);

/// <summary>What we decide before a fit. Average says whether the model may enter an average of models.</summary>
internal sealed record Plan(int Number, string Model, string Purpose, string Priors, bool Average);

/// <summary>Shares of simulated datasets in each tail, and the mean absolute gap in simulated counts.</summary>
internal sealed record Check(double Spread, double GapAtLeast, double GapAtMost, double MeanGap);

/// <summary>The model has no way to express a difference.</summary>
internal sealed record StructuralZero;

/// <summary>A posterior mean of the signed difference in expected counts, with a 90% interval.</summary>
internal sealed record Sampled(double Mean, double Lower, double Upper)
{
    public static Sampled Of(ElementSummary summary) => new(summary.Mean, summary.Lower, summary.Upper);
}

/// <summary>There is no estimate to report.</summary>
internal sealed record Unavailable(string Reason);

internal union Estimate(StructuralZero, Sampled, Unavailable);

/// <summary>The worst value of each diagnostic across chains and parameters.</summary>
internal sealed record Sampling(int Divergences, int DepthHits, double RHat, double BulkEss, double TailEss, double Ebfmi, bool Passed)
{
    public static Sampling Of(Posterior fit)
    {
        var rows = fit.Summary();
        var energy = Enumerable.Range(0, fit.Chains).Select(fit.Ebfmi).ToArray();

        // An undefined diagnostic is NaN and fails its comparison.
        var passed = fit.Divergences == 0 && fit.MaximumDepthHits == 0 && energy.All(value => value >= 0.3)
            && rows.All(row => row.RankNormalizedRHat <= 1.01 && row.BulkEffectiveSampleSize >= 400
                && row.TailEffectiveSampleSize >= 400);
        return new(fit.Divergences, fit.MaximumDepthHits, rows.Max(row => row.RankNormalizedRHat),
            rows.Min(row => row.BulkEffectiveSampleSize), rows.Min(row => row.TailEffectiveSampleSize), energy.Min(), passed);
    }
}

/// <summary>Everything to keep about one attempt, including one that failed.</summary>
internal sealed record Attempt(Plan Plan, ulong Seed, Check Prior, Check? Posterior, Sampling Sampling,
    Estimate Difference, PredictiveScore? Score);
