#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Can a model predict the spread of batch counts and still miss the difference between processes?
using System.Globalization;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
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

Console.WriteLine($"""
    Each batch has ten trials. Shares include ties for spread (upper tail) and gap (upper and lower tails).
    Seeds use offsets 0, 1, 2 and 3 for prior draws, prior predictions, fitting and posterior predictions.
    Offset 4 randomizes the posterior PIT within tied counts. Each interval covers one batch at a time.
    {Chains} chains, {Warmup} warm-up steps, {Draws} draws per chain, target acceptance {TargetAcceptance}.
    R-hat is the maximum. E-BFMI and effective sample sizes are minima.
    Expected B-A is signed. The observed gap is absolute. Structural means zero by construction.
    ELPD changes are candidate minus reference with paired standard errors.
    """);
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
    Console.WriteLine();
    Console.WriteLine($"{assignment} | observed gap {observedGap / 10.0:F1} | A batches " +
        string.Join(" ", batches.Where(row => label(row) == "A").Select(row => row.Key)));
    Console.WriteLine("Model | Purpose | Priors | Seed | Prior spread gap-high gap-low | Divergences Depth E-BFMI R-hat Bulk Tail " +
        "| Posterior spread gap-high gap-low | Expected B-A | LOO ELPD | Warnings");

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
    Console.WriteLine("Candidates for averaging in ELPD order | " + string.Join(" ", eligible));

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
        Console.WriteLine($"Influence | {quantity.Scale} | seed | status | original k | warning | full | omitted | change");
        foreach (var row in report.Rows)
        {
            var attempt = row.Attempt;
            var original = attempt.Original;
            var result = row.Omitted is { } estimate ? $"{estimate.Mean:F5} | {row.Change:F5}" : "unavailable | unavailable";
            Console.WriteLine($"Omit {row.RowKey} | {label(batches[original.Unit])} | {attempt.Options.Seed} | {attempt.Status} | " +
                $"{original.ParetoK:F4} | {original.HasWarning} | {report.Full.Mean:F5} | {result}");
        }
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

    static string Check(PredictiveStatistic spread, GroupedStatistics totals)
    {
        // Equal group sizes let us compare totals within each draw.
        var gap = totals.Contrast("B", "A", (b, a) => Math.Abs(b - a));
        return $"{spread.AtLeastObserved:F5} {gap.AtLeastObserved:F5} {gap.AtMostObserved:F5}";
    }

    PredictiveScore? Examine(string name, string purpose, string priors, ulong seed, Model builder, int maxDepth = 10)
    {
        builder.IdentifyObservations(target);
        var model = builder.Compile();
        var draws = model.SamplePrior(Chains * Draws, seed);
        var statistics = model.CheckStatistics(draws, "y", seed + 1, Spread, groups, Total);
        var prior = Check(statistics.Pooled, statistics.Grouped);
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
        Console.Write($"{name} | {purpose} | {priors} | {seed} | {prior} | " +
            $"{fit.Divergences} {fit.MaximumDepthHits} {energy:F3} {rHat:F4} {bulk:F0} {tail:F0} | ");

        if (!fit.CheckSampling().Passed)
        {
            Console.WriteLine("unavailable | unavailable | unavailable | failed sampling check");
            return null;
        }

        // The posterior interval and PIT below need the replicated counts.
        var predictions = model.CheckPredictions(fit, "y", seed + 3, groups);
        var posterior = Check(predictions.Statistic(Spread), predictions.ByGroup(Total));
        var expected = name == "separate" ? $"{fit["difference"].Summary().Mean:F5}" : "0 structural";
        var score = model.LogLikelihood(fit, "y").Loo();
        Console.WriteLine($"{posterior} | {expected} | {score.Elpd:F5} | {score.WarningCount}");
        if (name == "common")
        {
            // A precise mean for p can coexist with poor predictions of both spread and gap.
            var rate = fit["p"].Summary();
            var precision = rate.MeetsMeanTolerance(0.002) ? "met" : "unmet";
            Console.WriteLine($"Common rate | sampling passed | mean MCSE {rate.MonteCarloStandardError:F6} | tolerance 0.002 {precision}");
        }

        var first = predictions.Intervals()[0];
        var pit = predictions.Pit(seed + 4);
        Console.WriteLine($"Batch {batches[0].Key} | {name} | observed {predictions.Observed[0]:F0} | " +
            $"90% interval [{first.Lower:F0}, {first.Upper:F0}] | PIT {pit[0]:F5}");
        if (name == "separate" && purpose == "candidate")
        {
            ShowInfluence(fit, score);
        }

        return score;
    }
}

static void Compare(string pair, PredictiveScore? reference, PredictiveScore? candidate,
    IReadOnlyDictionary<string, (string Process, int Successes)> predictors)
{
    if (reference is null || candidate is null)
    {
        Console.WriteLine($"{pair} | unavailable");
        return;
    }

    var comparison = ModelComparison.Compare(reference, candidate);
    Console.WriteLine($"{pair} | {comparison.ElpdDifference:F5} | {comparison.StandardError:F5}");
    if (comparison.HasWarnings)
    {
        Console.WriteLine("Inspect the flagged units before interpreting this comparison.");
    }

    Console.WriteLine("Batch | Process | Count | Reference ELPD | Candidate ELPD | Change | Reference k | Candidate k");
    foreach (var (row, predictor) in comparison.ByUnit(predictors))
    {
        Console.WriteLine($"{row.RowKeys[0]} | {predictor.Process} | {predictor.Successes} | " +
            $"{row.Reference.Elpd:F5} | {row.Candidate.Elpd:F5} | {row.ElpdDifference:F5} | " +
            $"{row.Reference.ParetoK:F4} | {row.Candidate.ParetoK:F4}");
    }
}

internal sealed record Batch(string Key, int Successes, int Trials, string Original, string Balanced);
