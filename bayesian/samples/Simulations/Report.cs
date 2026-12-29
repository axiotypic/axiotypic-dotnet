// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Statistics.Bayesian.Samples.Simulations;

internal static class Report
{
    // The experiment expects blocked jobs, because some datasets cannot be fitted.
    internal static int ExitCode(Result[] results) =>
        results.All(row => row.Outcome is Outcome.Completed or Outcome.Blocked) ? 0 : 1;

    internal static string Format(Result[] results, bool full = false)
    {
        var text = new StringBuilder();
        text.AppendLine(full ? "Full experiment" : "Small illustration. Use --full for the calibration check.");
        var options = results[0].Job.Options;
        text.AppendLine(CultureInfo.InvariantCulture,
            $"First data seed {results[0].Job.DataSeed}, {options.Chains} chains, {options.Warmup} warmup, {options.Draws} draws each.");
        foreach (var group in results.GroupBy(r => (r.Job.Id.Scenario, r.Job.Id.Candidate, r.Job.Id.Fold, r.Job.Id.Attempt)))
        {
            var rows = group.ToArray();
            var data = rows[0].Job.Data;
            var completed = Count(Outcome.Completed);
            var warnings = rows.Where(r => r.Estimate?.Findings.Length > 0).ToArray();
            text.AppendLine(CultureInfo.InvariantCulture,
                $"{group.Key.Scenario} {group.Key.Candidate} fold {group.Key.Fold} attempt {group.Key.Attempt}  completed {completed}/{rows.Length}  failed {Count(Outcome.Failed)}  blocked {Count(Outcome.Blocked)}");
            text.AppendLine(CultureInfo.InvariantCulture,
                $"  canceled {Count(Outcome.Canceled)}  unattempted {Count(Outcome.Unattempted)}  fits with sampling warnings {warnings.Length}");
            foreach (var row in warnings)
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"  dataset {row.Job.Id.Dataset}  {Replay(row.Job, full)}  {row.Estimate!.Findings}");
            }

            if (completed != rows.Length)
            {
                text.AppendLine("  unresolved");
                foreach (var row in rows.Where(r => r.Outcome != Outcome.Completed))
                {
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"  dataset {row.Job.Id.Dataset}  {Replay(row.Job, full)}  {row.Outcome} {row.Reason}");
                }

                continue;
            }

            var estimates = rows.Select(r => r.Estimate!).ToArray();
            switch (group.Key.Scenario)
            {
                case Scenario.Recovery:
                case Scenario.Weak:
                    var observed = Recovery(rows);
                    var exact = Experiments.Exact(data.Truth, data.Trials[0]);
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"  p = {data.Truth:F2}, n = {data.Trials[0]}  bias {observed.Bias:F3}  width {observed.Width:F3}  coverage {observed.Coverage:F3}");
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"  exact bias {exact.Bias:F3}  width {exact.Width:F3}  coverage {exact.Coverage:F3}");
                    break;
                case Scenario.Calibration:
                    var limits = Experiments.Limits(rows.Length);
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"  ranks 0 to 4, simultaneous limits [{limits.Lower}, {limits.Upper}]  minimum bulk ESS {estimates.Min(x => x.Target.BulkEffectiveSampleSize):F1}");
                    Ranks("p", estimates.Select(x => x.ParameterRank!.Value), limits);
                    Ranks("log likelihood", estimates.Select(x => x.LikelihoodRank!.Value), limits);
                    break;
                default:
                    var movement = rows.Average(r => r.Estimate!.Target.Mean - r.Job.Data.Truth);
                    var error = estimates.Average(x => x.PredictionError!.Value);
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"  true gain {data.Truth:F3}  movement {movement:F3}  mean prediction RMSE {error:F3}");
                    break;
            }

            int Count(Outcome outcome) => rows.Count(r => r.Outcome == outcome);

            void Ranks(string name, IEnumerable<int> ranks, (int Lower, int Upper) bounds)
            {
                var counts = Experiments.Histogram(ranks);
                var outside = counts.Any(n => n < bounds.Lower || n > bounds.Upper);
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"  {name}  [{string.Join(", ", counts)}]  {(outside ? "outside" : "inside")}");
            }
        }

        return text.ToString();
    }

    // A single fit can explain a failure. It cannot estimate coverage or test calibration.
    internal static string Single(Result result, bool full)
    {
        var text = new StringBuilder();
        var job = result.Job;
        var id = job.Id;
        var data = job.Data;
        var options = job.Options;
        text.AppendLine(CultureInfo.InvariantCulture,
            $"{id.Scenario} {id.Candidate} dataset {id.Dataset} fold {id.Fold} attempt {id.Attempt}  {result.Outcome}");
        text.AppendLine(CultureInfo.InvariantCulture,
            $"  data seed {job.DataSeed}  fit seed {options.Seed}  {Replay(job, full)}");
        if (id.Scenario == Scenario.Calibration)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"  parameter tie seed {job.ParameterTies}  likelihood tie seed {job.LikelihoodTies}");
        }

        text.AppendLine(CultureInfo.InvariantCulture,
            $"  {options.Chains} chains, {options.Warmup} warmup, {options.Draws} draws each, target acceptance {options.TargetAcceptance}");
        text.AppendLine(CultureInfo.InvariantCulture,
            $"  truth {data.Truth:R}  successes [{string.Join(", ", data.Successes)}]  trials [{string.Join(", ", data.Trials)}]");
        if (result.Estimate is { } estimate)
        {
            var summary = estimate.Target;
            text.AppendLine(CultureInfo.InvariantCulture,
                $"  {summary.Name} mean {summary.Mean:R}  90% interval [{summary.Lower:R}, {summary.Upper:R}]");
            if (estimate.ParameterRank is int rank)
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"  p rank {rank}  log likelihood rank {estimate.LikelihoodRank}");
            }

            if (estimate.PredictionError is double error)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  prediction RMSE {error:R}");
            }

            if (estimate.Findings.Length > 0)
            {
                text.AppendLine(estimate.Findings);
            }
        }
        else if (result.Reason is { } reason)
        {
            text.AppendLine(reason);
        }

        return text.ToString();
    }

    private static string Replay(Job job, bool full) =>
        string.Create(CultureInfo.InvariantCulture, $"--replay {(full ? "full" : "short")} {job.Options.Seed}");

    internal static (double Bias, double Width, double Coverage) Recovery(Result[] rows) =>
        (rows.Average(r => r.Estimate!.Target.Mean - r.Job.Data.Truth),
            rows.Average(r => r.Estimate!.Target.Upper - r.Estimate.Target.Lower),
            rows.Average(r => r.Estimate!.Target.Lower <= r.Job.Data.Truth && r.Job.Data.Truth <= r.Estimate.Target.Upper
                ? 1.0 : 0.0));
}
