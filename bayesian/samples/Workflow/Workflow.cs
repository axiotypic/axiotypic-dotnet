#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Can a model predict the spread of batch counts and still miss the difference between processes?
using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

// The tests stage the fixture beside the published program. In a checkout it is beside this source file.
var path = Path.Combine(AppContext.BaseDirectory, "Batches.csv");
if (!File.Exists(path))
{
    path = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "Batches.csv");
}

var batches = File.ReadLines(path).Skip(1).Select(line =>
{
    var fields = line.Split(',');
    return new Batch(fields[0], int.Parse(fields[1], CultureInfo.InvariantCulture),
        int.Parse(fields[2], CultureInfo.InvariantCulture), fields[3], fields[4]);
}).ToArray();

const int Chains = 4;
const int Warmup = 500;
const int Draws = 2000;
const double TargetAcceptance = 0.8;

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine("Each batch has ten trials. Shares include ties for spread (upper tail) and gap (upper and lower tails).");
page.WriteLine("Seeds use offsets 0, 1, 2 and 3 for prior draws, prior predictions, fitting and posterior predictions.");
page.WriteLine("Offset 4 randomizes the posterior PIT within tied counts. Each interval covers one batch at a time.");
page.WriteLine($"{Chains} chains, {Warmup} warm-up steps, {Draws} draws per chain, target acceptance {TargetAcceptance}.");
page.WriteLine("R-hat is the maximum. E-BFMI and effective sample sizes are minima.");
page.WriteLine("Expected B-A is signed. The observed gap is absolute. Structural means zero by construction.");
page.WriteLine("ELPD changes are candidate minus reference with paired standard errors.");
Run("original", row => row.Original);
Run("balanced", row => row.Balanced);

void Run(string assignment, Func<Batch, string> label)
{
    var group = batches.Select(row => label(row) == "A" ? 0 : 1).ToArray();
    var counts = Response.Binomial(batches.Select(row => row.Successes).ToArray(), batches.Select(row => row.Trials).ToArray());
    var rowKeys = batches.Select(row => row.Key).ToArray();
    var groups = new PredictionGroups(rowKeys, batches.Select(label).ToArray());
    var target = new ObservationTarget("y", rowKeys,
        "successes per batch", $"known process with {assignment} labels");
    var observedGap = Math.Abs(batches.Sum(row => label(row) == "B" ? row.Successes : -row.Successes));
    page.WriteHeading(1, assignment);
    page.WriteLine($"Observed gap: {observedGap / 10.0:F1}");
    page.WriteLine($"A batches: {string.Join(" ", batches.Where(row => label(row) == "A").Select(row => row.Key))}");

    // Reuse seeds across assignments to isolate the change of labels. Fit fresh models each time.
    var common = new Model();
    var p = common.Parameter("p", new Beta(2, 2));
    common.Observe("y", new Binomial(p), counts);
    var baseline = Examine("common", "baseline", "Beta(2,2)", 10, common);

    var varying = new Model();
    var mean = varying.Parameter("mean", new Beta(2, 2));
    var size = varying.Parameter("size", new LogNormal(1, 1));
    varying.Observe("y", BetaBinomial.FromMeanAndConcentration(mean, size), counts);
    var flexible = Examine("varying", "candidate", "Beta(2,2) LogNormal(1,1)", 20, varying);

    // Deliberately limit the pilot to a single leapfrog step. Keep its failed diagnostic check visible.
    Examine("separate", "pilot", "2 x Beta(2,2)", 40, Separate(), maxDepth: 1);
    var separate = Examine("separate", "candidate", "2 x Beta(2,2)", 30, Separate());

    var predictors = batches.ToDictionary(row => row.Key, row => (Process: label(row), row.Successes), StringComparer.Ordinal);
    Compare("varying - common", baseline, flexible, predictors);
    Compare("separate - varying", flexible, separate, predictors);

    // The baseline helps explain the change. Only the two candidates are considered for averaging.
    var eligible = new[] { (Name: "varying", Score: flexible), (Name: "separate", Score: separate) }
        .Where(item => item.Score is { WarningCount: 0 })
        .OrderByDescending(item => item.Score!.Elpd)
        .Select(item => item.Name);
    page.WriteLine($"Candidates for averaging in ELPD order: {string.Join(" ", eligible)}");

    static (Model Model, Expr Rates) SeparatePrior()
    {
        var model = new Model();
        var a = model.Parameter("a", new Beta(2, 2));
        var b = model.Parameter("b", new Beta(2, 2));
        model.Deterministic("difference", 10 * (b - a));
        return (model, Functions.Concat(a, b));
    }

    Model Separate()
    {
        var (model, rates) = SeparatePrior();
        model.Observe("y", new Binomial(Functions.Gather(rates, group)), counts);
        return model;
    }

    RefitModel Rebuild(RefitSplit split)
    {
        var (model, rates) = SeparatePrior();
        Binomial Law(int[] labels) => new(Functions.Gather(rates, labels));
        return split.Prepare(model, Law(split.Training(group)), Law(split.HeldOut(group)));
    }

    void ShowInfluence(Posterior fit, PredictiveScore score)
    {
        // Batches 09 and 11 each have five successes. Delete one batch per fit, keeping both processes.
        var quantity = new InfluenceTarget(target, "difference", "expected B-A per ten trials", groups);
        var report = score.Influence(fit, quantity, ["09", "11"], fit.Options with { Seed = 7150 }, Rebuild, workers: 2);
        page.WriteHeading(2, $"Influence on {quantity.Scale}");
        page.WriteTable(report.Rows,
            new("Omit", row => row.RowKey),
            new("Process", row => label(batches[row.Attempt.Original.Unit])),
            new("Seed", row => row.Attempt.Options.Seed),
            new("Status", row => row.Attempt.Status),
            new("Original k", row => row.Attempt.Original.ParetoK) { Format = "F4" },
            new("Warning", row => row.Attempt.Original.HasWarning),
            new("Full", _ => report.Full.Mean) { Format = "F5" },
            new("Omitted", row => row.Omitted?.Mean) { Format = "F5" },
            new("Change", row => row.Change) { Format = "F5" });
    }

    // Integer multiples of variance and gap keep ties exact.
    static double Spread(ReadOnlySpan<double> values)
    {
        double sum = 0, squares = 0;
        foreach (var value in values)
        {
            sum += value;
            squares += value * value;
        }

        return (values.Length * squares) - (sum * sum);
    }

    static double Total(ReadOnlySpan<double> values)
    {
        double total = 0;
        foreach (var value in values)
        {
            total += value;
        }

        return total;
    }

    static Shares Check(string stage, PredictiveStatistic spread, GroupedStatistics totals)
    {
        // Equal group sizes let us compare totals within each draw.
        var gap = totals.Contrast("B", "A", (b, a) => Math.Abs(b - a));
        return new Shares(stage, spread.AtLeastObserved, gap.AtLeastObserved, gap.AtMostObserved);
    }

    void WriteShares(params Shares[] shares) => page.WriteTable(shares,
        new("Stage", row => row.Stage),
        new("Spread", row => row.Spread) { Format = "F5" },
        new("Gap high", row => row.High) { Format = "F5" },
        new("Gap low", row => row.Low) { Format = "F5" });

    PredictiveScore? Examine(string name, string purpose, string priors, ulong seed, Model builder, int maxDepth = 10)
    {
        builder.IdentifyObservations(target);
        var model = builder.Compile();
        var draws = model.SamplePrior(Chains * Draws, seed);
        var statistics = model.CheckStatistics(draws, "y", seed + 1, Spread, groups, Total);
        var prior = Check("Prior", statistics.Pooled, statistics.Grouped);
        var fit = model.Sample(new NutsOptions(seed + 2)
        {
            Chains = Chains,
            Warmup = Warmup,
            Draws = Draws,
            TargetAcceptance = TargetAcceptance,
            MaxDepth = maxDepth,
        });
        var rows = fit.Summary().ToArray();
        var energy = Enumerable.Range(0, fit.Chains).Min(fit.Ebfmi);
        var rHat = rows.Max(row => row.RankNormalizedRHat);
        var bulk = rows.Min(row => row.BulkEffectiveSampleSize);
        var tail = rows.Min(row => row.TailEffectiveSampleSize);
        page.WriteHeading(2, $"{name} ({purpose})");
        page.WriteLine($"Priors: {priors}");
        page.WriteTable(new[] { fit },
            new("Model", _ => name),
            new("Seed", _ => seed),
            new("Divergences", draw => draw.Divergences),
            new("Depth hits", draw => draw.MaximumDepthHits),
            new("E-BFMI", _ => energy) { Format = "F3" },
            new("R-hat", _ => rHat) { Format = "F4" },
            new("Bulk ESS", _ => bulk) { Format = "F0" },
            new("Tail ESS", _ => tail) { Format = "F0" });
        var check = fit.CheckSampling();
        page.Write(check);
        if (!check.Passed)
        {
            WriteShares(prior);
            page.WriteLine("Posterior predictions and scores are unavailable.");
            return null;
        }

        // The posterior interval and PIT below need the replicated counts.
        var predictions = model.CheckPredictions(fit, "y", seed + 3, groups);
        var posterior = Check("Posterior", predictions.Statistic(Spread), predictions.ByGroup(Total));
        WriteShares(prior, posterior);
        if (name == "separate")
        {
            page.WriteLine($"Expected B-A: {fit["difference"].Summary().Mean:F5}");
        }
        else
        {
            page.WriteLine("Expected B-A: 0 structural");
        }

        var score = model.LogLikelihood(fit, "y").Loo();
        page.WriteLine($"LOO ELPD: {score.Elpd:F5}");
        page.WriteLine($"Warnings: {score.WarningCount}");
        if (name == "common")
        {
            // A precise mean for p can coexist with poor predictions of both spread and gap.
            var rate = fit["p"].Summary();
            var precision = rate.MeetsMeanTolerance(0.002) ? "met" : "unmet";
            page.WriteLine($"Common rate mean MCSE: {rate.MonteCarloStandardError:F6}");
            page.WriteLine($"Tolerance 0.002 {precision}.");
        }

        var first = predictions.Intervals()[0];
        var pit = predictions.Pit(seed + 4);
        page.WriteLine($"Batch {batches[0].Key} observed {predictions.Observed[0]:F0}, 90% interval [{first.Lower:F0}, {first.Upper:F0}], PIT {pit[0]:F5}.");
        if (name == "separate" && purpose == "candidate")
        {
            ShowInfluence(fit, score);
        }

        return score;
    }
}

void Compare(string pair, PredictiveScore? reference, PredictiveScore? candidate,
    IReadOnlyDictionary<string, (string Process, int Successes)> predictors)
{
    page.WriteHeading(2, pair);
    if (reference is null || candidate is null)
    {
        page.WriteLine("Comparison unavailable.");
        return;
    }

    var comparison = ModelComparison.Compare(reference, candidate);
    page.WriteLine($"ELPD change: {comparison.ElpdDifference:F5}");
    page.WriteLine($"Standard error: {comparison.StandardError:F5}");
    if (comparison.HasWarnings)
    {
        page.WriteLine("Inspect the flagged units before interpreting this comparison.");
    }

    page.WriteTable(comparison.ByUnit(predictors),
        new("Batch", row => row.Pair.RowKeys[0]),
        new("Process", row => row.Predictor.Process),
        new("Count", row => row.Predictor.Successes),
        new("Reference ELPD", row => row.Pair.Reference.Elpd) { Format = "F5" },
        new("Candidate ELPD", row => row.Pair.Candidate.Elpd) { Format = "F5" },
        new("Change", row => row.Pair.ElpdDifference) { Format = "F5" },
        new("Reference k", row => row.Pair.Reference.ParetoK) { Format = "F4" },
        new("Candidate k", row => row.Pair.Candidate.ParetoK) { Format = "F4" });
}

internal sealed record Batch(string Key, int Successes, int Trials, string Original, string Balanced);
internal sealed record Shares(string Stage, double Spread, double High, double Low);
