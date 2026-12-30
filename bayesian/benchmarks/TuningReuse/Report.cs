// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.TuningReuse;

/// <summary>Tables of the results, and the decision by the rule in the README.</summary>
internal sealed class Report(IReadOnlyList<Row> rows)
{
    // The limits of the rule. They were fixed before the main run.
    private const double LeastSaving = 0.25;
    private const double LargestFall = 0.03;

    private readonly string[] _problems = [.. Problem.Names.Where(name => rows.Any(row => row.Problem == name))];

    internal void Write(TextWriter output)
    {
        Decide(output);
        Methods(output);
        Scores(output);
        Extras(output);
        Findings(output);
    }

    private void Decide(TextWriter output)
    {
        output.WriteLine("| Model | Refits | Gradients saved | Passed now | Passed with reuse | Change in points | Rule |");
        output.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | --- |");
        var go = true;
        foreach (var problem in _problems)
        {
            var (now, again, reuse) = Main(problem);
            var saving = Saving(now, again, reuse);
            var change = Interval([.. reuse.Select((row, i) => Share(row) - ((Share(now[i]) + Share(again[i])) / 2))]);
            var saves = saving.Mean >= LeastSaving;
            var passes = change.Mean >= -LargestFall;
            go &= saves && passes;
            output.WriteLine(Line($"| `{problem}` | {reuse.Sum(row => row.Fits):N0} | {saving.Mean:P1} ({saving.Low:P1} to {saving.High:P1}) | {(Pass(now) + Pass(again)) / 2:P1} | {Pass(reuse):P1} | {100 * change.Mean:+0.0;−0.0} ({100 * change.Low:+0.0;−0.0} to {100 * change.High:+0.0;−0.0}) | {(saves && passes ? "Met" : !saves && !passes ? "Both limits missed" : saves ? "Too few passed" : "Too little saved")} |"));
        }

        output.WriteLine(go ? "\nThe rule is met.\n" : "\nThe rule is not met.\n");
    }

    private void Methods(TextWriter output)
    {
        output.WriteLine("| Model | Method | Refits | Warm-up gradients | Gradients for draws | Total against now | Passed | Lowest bulk ESS | ESS per 1,000 gradients |");
        output.WriteLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var problem in _problems)
        {
            foreach (var method in Method.All)
            {
                var chosen = Of(problem, method.Name);
                if (chosen.Length == 0)
                {
                    continue;
                }

                // Two methods ran on fewer data sets, so compare each method with the current one on its own data sets.
                var sets = chosen.Select(row => row.Dataset).ToHashSet();
                var now = Of(problem, "current").Where(row => sets.Contains(row.Dataset)).Sum(Cost);
                double fits = chosen.Sum(row => row.Fits);
                output.WriteLine(Line($"| `{problem}` | `{method.Name}` | {fits:N0} | {chosen.Sum(row => row.WarmupGradients) / fits:N0} | {chosen.Sum(row => row.DrawGradients) / fits:N0} | {chosen.Sum(Cost) / now:P0} | {Pass(chosen):P1} | {chosen.Average(row => row.LowestBulk):N0} | {1000 * chosen.Sum(row => row.LowestBulk * row.Fits) / chosen.Sum(Cost):F2} |"));
            }
        }

        output.WriteLine();
    }

    // The sum of the held-out log scores of a data set. A second run of the current method shows the simulation error.
    private void Scores(TextWriter output)
    {
        output.WriteLine("| Model | Mean difference, reuse | Mean difference, second run | Typical difference, reuse | Typical difference, second run | Largest, reuse | Largest, second run |");
        output.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var problem in _problems)
        {
            var (now, again, reuse) = Main(problem);
            var changed = reuse.Zip(now, (a, b) => a.Elpd - b.Elpd).ToArray();
            var repeated = again.Zip(now, (a, b) => a.Elpd - b.Elpd).ToArray();
            var (left, right) = (Interval(changed), Interval(repeated));
            output.WriteLine(Line($"| `{problem}` | {left.Mean:F4} ({left.Low:F4} to {left.High:F4}) | {right.Mean:F4} ({right.Low:F4} to {right.High:F4}) | {Typical(changed):F3} | {Typical(repeated):F3} | {changed.Max(Math.Abs):F3} | {repeated.Max(Math.Abs):F3} |"));
        }

        output.WriteLine();

        static double Typical(double[] values) => Math.Sqrt(values.Average(value => value * value));
    }

    // What the refits cost if the fit to all rows has to be paid for too, or if every failed refit runs once more with
    // the normal warm-up. The rerun is the fit of the same fold by the second run of the current method.
    private void Extras(TextWriter output)
    {
        output.WriteLine("| Model | Saved after paying for the fit to all rows | Passed after one rerun, now | Passed after one rerun, reuse | Saved with reruns |");
        output.WriteLine("| --- | ---: | ---: | ---: | ---: |");
        foreach (var problem in _problems)
        {
            var (now, again, reuse) = Main(problem);
            var current = (now.Sum(Cost) + again.Sum(Cost)) / 2;
            var paid = reuse.Sum(Cost) + Of(problem, "all-rows").Sum(Cost);
            var first = Rerun(now, again);
            var second = Rerun(reuse, again);
            output.WriteLine(Line($"| `{problem}` | {1 - (paid / current):P1} | {first.Passed:P1} | {second.Passed:P1} | {1 - (second.Cost / first.Cost):P1} |"));
        }

        output.WriteLine();

        static (double Passed, double Cost) Rerun(Row[] fits, Row[] spare)
        {
            var failed = fits.Zip(spare, (a, b) => Failures(a).Keys.Intersect(Failures(b).Keys).Count()).Sum();
            var reruns = fits.Zip(spare, (a, b) => Failures(a).Count * Cost(b) / b.Fits).Sum();
            return (1 - ((double)failed / fits.Sum(row => row.Fits)), fits.Sum(Cost) + reruns);
        }
    }

    private void Findings(TextWriter output)
    {
        output.WriteLine("| Model | Method | Failed | Divergences | R-hat | Bulk ESS | Tail ESS | E-BFMI | Depth limit |");
        output.WriteLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var problem in _problems)
        {
            foreach (var method in Method.All[..3])
            {
                var codes = Of(problem, method.Name).SelectMany(row => Failures(row).Values).ToArray();
                output.WriteLine(Line($"| `{problem}` | `{method.Name}` | {codes.Length:N0} | {With('D')} | {With('R')} | {With('B')} | {With('T')} | {With('E')} | {With('M')} |"));

                int With(char code) => codes.Count(text => text.Contains(code, StringComparison.Ordinal));
            }
        }

        output.WriteLine();
    }

    private Row[] Of(string problem, string method) =>
        [.. rows.Where(row => row.Problem == problem && row.Method == method).OrderBy(row => row.Dataset)];

    private (Row[] Now, Row[] Again, Row[] Reuse) Main(string problem)
    {
        var (now, again, reuse) = (Of(problem, "current"), Of(problem, "current-again"), Of(problem, "reuse"));
        return now.Select(row => row.Dataset).SequenceEqual(again.Select(row => row.Dataset))
            && now.Select(row => row.Dataset).SequenceEqual(reuse.Select(row => row.Dataset)) ? (now, again, reuse)
            : throw new InvalidOperationException($"The methods for {problem} did not run on the same data sets.");
    }

    private static double Cost(Row row) => row.WarmupGradients + row.DrawGradients;
    private static double Share(Row row) => (double)row.Passed / row.Fits;
    private static double Pass(Row[] rows) => (double)rows.Sum(row => row.Passed) / rows.Sum(row => row.Fits);

    // Each entry names a fold by its digit and then the checks that failed.
    private static Dictionary<int, string> Failures(Row row) =>
        row.Failed.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToDictionary(text => text[0] - '0', text => text[1..]);

    // One minus the ratio of the totals. Its error comes from the spread of the data sets about that ratio.
    private static (double Mean, double Low, double High) Saving(Row[] now, Row[] again, Row[] reuse)
    {
        var current = now.Zip(again, (a, b) => (Cost(a) + Cost(b)) / 2).ToArray();
        var ratio = reuse.Sum(Cost) / current.Sum();
        var (_, low, high) = Interval([.. reuse.Select((row, i) => (Cost(row) - (ratio * current[i])) / current.Average())]);
        return (1 - ratio, 1 - ratio + low, 1 - ratio + high);
    }

    // A 95% interval. The ten refits of a data set share a tuning, so the data set is the unit.
    private static (double Mean, double Low, double High) Interval(double[] values)
    {
        var mean = values.Average();
        var error = Math.Sqrt(values.Sum(value => (value - mean) * (value - mean)) / (values.Length - 1.0) / values.Length);
        var width = error * new StudentTDistribution(values.Length - 1).Quantile(0.975);
        return (mean, mean - width, mean + width);
    }

    private static string Line(FormattableString text) => text.ToString(s_culture);

    private static readonly CultureInfo s_culture = Culture();

    private static CultureInfo Culture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.PercentPositivePattern = 1;
        culture.NumberFormat.PercentNegativePattern = 1;
        culture.NumberFormat.NegativeSign = "−";
        return culture;
    }
}
