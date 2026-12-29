// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Statistics.Bayesian.Samples.Simulations;

internal static class Report
{
    // The experiment expects blocked jobs, because some datasets cannot be fitted.
    internal static int ExitCode(Result[] results) =>
        results.All(row => row.Outcome is Outcome.Completed or Outcome.Blocked) ? 0 : 1;

    internal static void Write(ContentWriter page, Result[] results, bool full)
    {
        page.WriteLine(full ? "Full experiment" : "Small illustration. Use --full for the calibration check.");
        var options = results[0].Job.Options;
        page.WriteLine($"First data seed {results[0].Job.DataSeed}, {options.Chains} chains, {options.Warmup} warmup, {options.Draws} draws each.");
        foreach (var group in results.GroupBy(r => (r.Job.Id.Scenario, r.Job.Id.Candidate, r.Job.Id.Fold, r.Job.Id.Attempt)))
        {
            var rows = group.ToArray();
            var data = rows[0].Job.Data;
            var completed = Count(Outcome.Completed);
            var warnings = rows.Where(r => r.Estimate?.Findings.Length > 0).ToArray();
            page.WriteHeading(1, $"{group.Key.Scenario} with {group.Key.Candidate}");
            page.Write($"Of the jobs in fold {group.Key.Fold}, attempt {group.Key.Attempt}, {completed} of {rows.Length} completed, ");
            page.WriteLine($"{Count(Outcome.Failed)} failed and {Count(Outcome.Blocked)} could not start.");
            page.WriteLine($"The run canceled {Count(Outcome.Canceled)} and left {Count(Outcome.Unattempted)} unattempted.");
            page.WriteLine($"Of the completed fits, {warnings.Length} had sampling warnings.");
            foreach (var row in warnings)
            {
                page.WriteLine($"Replay dataset {row.Job.Id.Dataset} with {Replay(page, row.Job, full)}");
                page.WriteLine(row.Estimate!.Findings);
            }

            if (completed != rows.Length)
            {
                page.WriteLine("The aggregate is unresolved because these jobs did not finish.");
                page.WriteTable(rows.Where(r => r.Outcome != Outcome.Completed),
                    new("Dataset", row => row.Job.Id.Dataset),
                    new("Replay", row => Replay(page, row.Job, full)),
                    new("Outcome", row => row.Outcome),
                    new("Reason", row => row.Reason));
                continue;
            }

            switch (group.Key.Scenario)
            {
                case Scenario.Recovery:
                case Scenario.Weak:
                    page.WriteLine($"The true probability is {data.Truth:F2} in {data.Trials[0]} trials.");
                    var observed = Recovery(rows);
                    var exact = Experiments.Exact(data.Truth, data.Trials[0]);
                    page.WriteTable([("Simulation", observed), ("Exact", exact)],
                        new("Method", row => row.Item1),
                        new("Bias", row => row.Item2.Bias) { Format = "F3" },
                        new("Width", row => row.Item2.Width) { Format = "F3" },
                        new("Coverage", row => row.Item2.Coverage) { Format = "F3" });
                    break;
                case Scenario.Calibration:
                    Calibration(page, rows.Select(r => r.Estimate!).ToArray());
                    break;
                default:
                    var movement = rows.Average(r => r.Estimate!.Target.Mean - r.Job.Data.Truth);
                    var error = rows.Average(r => r.Estimate!.PredictionError!.Value);
                    page.WriteTable([("True gain", data.Truth), ("Movement", movement), ("Mean prediction RMSE", error)],
                        new("Measure", row => row.Item1),
                        new("Value", row => row.Item2) { Format = "F3" });
                    break;
            }

            int Count(Outcome outcome) => rows.Count(r => r.Outcome == outcome);
        }
    }

    private static void Calibration(ContentWriter page, Estimate[] estimates)
    {
        var (lower, upper) = Experiments.Limits(estimates.Length);
        page.WriteLine($"The simultaneous limits for each rank count are [{lower}, {upper}].");
        page.WriteLine($"Minimum bulk ESS = {estimates.Min(x => x.Target.BulkEffectiveSampleSize):F1}");
        var probability = Experiments.Histogram(estimates.Select(x => x.ParameterRank!.Value));
        var likelihood = Experiments.Histogram(estimates.Select(x => x.LikelihoodRank!.Value));
        page.WriteTable([("p", probability), ("Log likelihood", likelihood)],
            new("Quantity", row => row.Item1),
            new("Rank 0", row => row.Item2[0]),
            new("Rank 1", row => row.Item2[1]),
            new("Rank 2", row => row.Item2[2]),
            new("Rank 3", row => row.Item2[3]),
            new("Rank 4", row => row.Item2[4]),
            new("Limits", row => row.Item2.Any(n => n < lower || n > upper) ? "outside" : "inside"));
    }

    // A single fit can explain a failure. It cannot estimate coverage or test calibration.
    internal static void WriteSingle(ContentWriter page, Result result, bool full)
    {
        var job = result.Job;
        var id = job.Id;
        var data = job.Data;
        var options = job.Options;
        page.WriteHeading(1, $"{id.Scenario} {id.Candidate} dataset {id.Dataset} fold {id.Fold} attempt {id.Attempt}");
        page.WriteLine($"{result.Outcome}. Replay with {Replay(page, job, full)}");
        page.WriteLine($"{options.Chains} chains, {options.Warmup} warmup, {options.Draws} draws each, target acceptance {options.TargetAcceptance}");
        List<(string Stream, ulong Seed)> seeds = [("Data", job.DataSeed), ("Fit", options.Seed)];
        if (id.Scenario == Scenario.Calibration)
        {
            seeds.Add(("Parameter ties", job.ParameterTies));
            seeds.Add(("Likelihood ties", job.LikelihoodTies));
        }

        page.WriteTable(seeds, new("Stream", row => row.Stream), new("Seed", row => row.Seed));
        page.WriteLine($"Truth = {data.Truth:R}");
        page.WriteTable(Enumerable.Range(0, data.Trials.Length),
            new("Cell", i => i + 1),
            new("Successes", i => data.Successes[i]),
            new("Trials", i => data.Trials[i]));
        if (result.Estimate is { } estimate)
        {
            page.WriteLine("The 5% and 95% quantiles give the central 90% interval.");
            page.WriteTable([estimate.Target],
                new("Quantity", row => row.Name),
                new("Mean", row => row.Mean) { Format = "R" },
                new("5%", row => row.Lower) { Format = "R" },
                new("95%", row => row.Upper) { Format = "R" });
            if (estimate.ParameterRank is int rank)
            {
                page.WriteTable([("p", rank), ("Log likelihood", estimate.LikelihoodRank!.Value)],
                    new("Statistic", row => row.Item1), new("Rank", row => row.Item2));
            }

            if (estimate.PredictionError is double error)
            {
                page.WriteLine($"Prediction RMSE = {error:R}");
            }

            if (estimate.Findings.Length > 0)
            {
                page.WriteLine(estimate.Findings);
            }
        }
        else if (result.Reason is { } reason)
        {
            page.WriteLine(reason);
        }
    }

    private static RichText Replay(ContentWriter page, Job job, bool full) =>
        page.Options.Text($"--replay {(full ? "full" : "short")} {job.Options.Seed}");

    // The schedule tests read the same report without a terminal.
    internal static string Format(Result[] results, bool full = false) => Render(page => Write(page, results, full));
    internal static string Single(Result result, bool full) => Render(page => WriteSingle(page, result, full));

    private static string Render(Action<ContentWriter> write)
    {
        using var output = new StringWriter(ContentOptions.Default.FormatProvider);
        using (var page = new TextContentWriter(output))
        {
            write(page);
        }

        return output.ToString();
    }

    internal static (double Bias, double Width, double Coverage) Recovery(Result[] rows) =>
        (rows.Average(r => r.Estimate!.Target.Mean - r.Job.Data.Truth),
            rows.Average(r => r.Estimate!.Target.Upper - r.Estimate.Target.Lower),
            rows.Average(r => r.Estimate!.Target.Lower <= r.Job.Data.Truth && r.Job.Data.Truth <= r.Estimate.Target.Upper
                ? 1.0 : 0.0));
}
