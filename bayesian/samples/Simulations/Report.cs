// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Bayesian.Samples.Simulations;

internal static class Report
{
    internal static string Format(Result[] results, bool full = false)
    {
        var text = new StringBuilder();
        text.AppendLine(full ? "Full experiment" : "Small illustration. Use --full for the calibration check.");
        var options = results[0].Job.Options;
        text.AppendLine(CultureInfo.InvariantCulture,
            $"First data seed {results[0].Job.DataSeed}, {options.Chains} chains, {options.Warmup} warmup, {options.Draws} draws each.");
        foreach (var group in results.GroupBy(r => (r.Job.Id.Scenario, r.Job.Id.Candidate, r.Job.Id.Attempt)))
        {
            var rows = group.ToArray();
            var data = rows[0].Job.Data;
            var completed = Count(Outcome.Completed);
            var warnings = rows.Where(r => r.Estimate?.Findings.Length > 0).ToArray();
            text.AppendLine(CultureInfo.InvariantCulture,
                $"{group.Key.Scenario} {group.Key.Candidate} attempt {group.Key.Attempt}  completed {completed}/{rows.Length}  failed {Count(Outcome.Failed)}  blocked {Count(Outcome.Blocked)}");
            text.AppendLine(CultureInfo.InvariantCulture,
                $"  canceled {Count(Outcome.Canceled)}  unattempted {Count(Outcome.Unattempted)}  fits with sampling warnings {warnings.Length}");
            foreach (var row in warnings)
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"  dataset {row.Job.Id.Dataset}, fit seed {row.Job.Options.Seed}  {row.Estimate!.Findings}");
            }

            if (completed != rows.Length)
            {
                text.AppendLine("  unresolved");
                foreach (var row in rows.Where(r => r.Outcome != Outcome.Completed))
                {
                    text.AppendLine(CultureInfo.InvariantCulture,
                        $"  dataset {row.Job.Id.Dataset}, fit seed {row.Job.Options.Seed}  {row.Outcome} {row.Reason}");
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

    internal static (double Bias, double Width, double Coverage) Recovery(Result[] rows) =>
        (rows.Average(r => r.Estimate!.Target.Mean - r.Job.Data.Truth),
            rows.Average(r => r.Estimate!.Target.Upper - r.Estimate.Target.Lower),
            rows.Average(r => r.Estimate!.Target.Lower <= r.Job.Data.Truth && r.Job.Data.Truth <= r.Estimate.Target.Upper
                ? 1.0 : 0.0));
}
