// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.TuningReuse;

/// <summary>Tables of the results, and the decision by the rule in the README.</summary>
internal sealed class Report(IReadOnlyList<Row> rows)
{
    // The limits of the rule, in percent and in percentage points. They were fixed before the main run.
    private const int LeastSaving = 25;
    private const int LargestFall = 3;

    // A model needs all three main methods to appear in the tables.
    private readonly string[] _problems = [.. Problem.Names.Where(name =>
        Study.MainMethods.All(method => rows.Any(row => row.Problem == name && row.Method == method)))];

    /// <summary>Applies the rule to the main run. Returns null if a row that the rule needs is missing or repeated.</summary>
    internal bool? MeetsRule()
    {
        foreach (var problem in Problem.Names)
        {
            foreach (var method in Study.MainMethods)
            {
                var found = Of(problem, method);
                if (!found.Select(row => row.Dataset).SequenceEqual(Enumerable.Range(1, Study.MainDatasets))
                    || Array.Exists(found, row => row.Fits != Problem.FoldCount))
                {
                    return null;
                }
            }
        }

        return Array.TrueForAll(Problem.Names, problem => Saves(problem) && KeepsPasses(problem));
    }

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
        var met = MeetsRule();
        output.WriteLine($"| Model | Refits | Gradients saved | Passed now | Passed with reuse | Change in points | Rule{(met is null ? " (provisional)" : "")} |");
        output.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | --- |");
        foreach (var problem in _problems)
        {
            var (now, again, reuse) = Main(problem);
            var saving = Saving(now, again, reuse);
            var change = Interval([.. reuse.Select((row, i) => Share(row) - ((Share(now[i]) + Share(again[i])) / 2))]);
            var (saves, passes) = (Saves(problem), KeepsPasses(problem));
            output.WriteLine(Line($"| `{problem}` | {reuse.Sum(row => row.Fits):N0} | {saving.Mean:P1} ({saving.Low:P1} to {saving.High:P1}) | {(Pass(now) + Pass(again)) / 2:P1} | {Pass(reuse):P1} | {100 * change.Mean:+0.0;−0.0} ({100 * change.Low:+0.0;−0.0} to {100 * change.High:+0.0;−0.0}) | {(saves && passes ? "Met" : !saves && !passes ? "Both limits missed" : saves ? "Too few passed" : "Too little saved")} |"));
        }

        output.WriteLine(met switch
        {
            true => "\nThe rule is met.\n",
            false => "\nThe rule is not met.\n",
            null => $"\nNo decision. The rule needs data sets 1 to {Study.MainDatasets} of every model.\n",
        });
    }

    // Both limits allow equality. Whole numbers keep rounding from moving a result across a limit. "Now" is the average
    // of two runs, so both sides are doubled.
    private bool Saves(string problem)
    {
        var (now, again, reuse) = Main(problem);
        return 200 * reuse.Sum(Gradients) <= (100 - LeastSaving) * (now.Sum(Gradients) + again.Sum(Gradients));
    }

    private bool KeepsPasses(string problem)
    {
        var (now, again, reuse) = Main(problem);
        var fall = now.Sum(row => row.Passed) + again.Sum(row => row.Passed) - (2 * reuse.Sum(row => row.Passed));
        return 100 * fall <= 2 * LargestFall * reuse.Sum(row => row.Fits);
    }

    private void Methods(TextWriter output)
    {
        output.WriteLine("| Model | Method | Refits | Warm-up gradients | Gradients for draws | Total against now | Passed | Now, on the same data sets | Lowest bulk ESS | ESS per 1,000 gradients |");
        output.WriteLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var problem in _problems)
        {
            foreach (var method in Method.All)
            {
                var chosen = Of(problem, method.Name);
                if (chosen.Length == 0)
                {
                    continue;
                }

                // Two methods ran on fewer data sets, so compare each method with both current runs on its own data sets.
                var sets = chosen.Select(row => row.Dataset).ToHashSet();
                var (first, second, _) = Main(problem);
                var now = first.Concat(second).Where(row => sets.Contains(row.Dataset)).ToArray();
                double fits = chosen.Sum(row => row.Fits);
                output.WriteLine(Line($"| `{problem}` | `{method.Name}` | {fits:N0} | {chosen.Sum(row => row.WarmupGradients) / fits:N0} | {chosen.Sum(row => row.DrawGradients) / fits:N0} | {2 * chosen.Sum(Cost) / now.Sum(Cost):P0} | {Pass(chosen):P1} | {Pass(now):P1} | {chosen.Average(row => row.LowestBulk):N0} | {1000 * chosen.Sum(row => row.LowestBulk * row.Fits) / chosen.Sum(Cost):F2} |"));
            }
        }

        output.WriteLine();
    }

    // The sum of the held-out log scores of a data set. The mean difference compares reuse with the average of both
    // current runs. The typical and largest differences compare single runs, so that chance affects both alike.
    private void Scores(TextWriter output)
    {
        output.WriteLine("| Model | Mean difference, reuse and now | Mean difference, second and first run | Typical difference, reuse | Typical difference, second run | Largest, reuse | Largest, second run |");
        output.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var problem in _problems)
        {
            var (now, again, reuse) = Main(problem);
            var changed = reuse.Zip(now, (a, b) => a.Elpd - b.Elpd).ToArray();
            var repeated = again.Zip(now, (a, b) => a.Elpd - b.Elpd).ToArray();
            var (left, right) = (Interval([.. changed.Zip(repeated, (a, b) => a - (b / 2))]), Interval(repeated));
            output.WriteLine(Line($"| `{problem}` | {left.Mean:F4} ({left.Low:F4} to {left.High:F4}) | {right.Mean:F4} ({right.Low:F4} to {right.High:F4}) | {Typical(changed):F3} | {Typical(repeated):F3} | {changed.Max(Math.Abs):F3} | {repeated.Max(Math.Abs):F3} |"));
        }

        output.WriteLine();

        static double Typical(double[] values) => Math.Sqrt(values.Average(value => value * value));
    }

    // What the refits cost if the fit to all rows has to be paid for too, or if every failed refit runs once more with
    // the normal warm-up. The rerun is the fit of the same fold by the second run of the current method. The results hold
    // the cost of ten folds together, so a rerun costs the average of the ten.
    private void Extras(TextWriter output)
    {
        output.WriteLine("| Model | Saved after paying for the fit to all rows | Passed after one rerun, now | Passed after one rerun, reuse | Saved with reruns, approximately |");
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

    private static long Gradients(Row row) => row.WarmupGradients + row.DrawGradients;
    private static double Cost(Row row) => Gradients(row);
    private static double Share(Row row) => (double)row.Passed / row.Fits;
    private static double Pass(Row[] rows) => (double)rows.Sum(row => row.Passed) / rows.Sum(row => row.Fits);

    /// <summary>Checks the decision on made-up results at the limits, just beyond them, and with a part missing.</summary>
    internal static bool DecidesCorrectly()
    {
        // Now, 800 of 1,000 refits pass at a cost of 1,000 for each data set. A fall of 30 passes is exactly 3 points.
        var edge = Results(fewer: 30, cost: 750);
        return new Report(edge).MeetsRule() is true
            && new Report(Results(fewer: 31, cost: 750)).MeetsRule() is false
            && new Report(Results(fewer: 30, cost: 751)).MeetsRule() is false
            && new Report([]).MeetsRule() is null
            && new Report([.. edge.Skip(1)]).MeetsRule() is null
            && new Report([.. edge, edge[0]]).MeetsRule() is null
            && new Report([.. edge.Where(row => row.Problem != Problem.Names[^1])]).MeetsRule() is null
            && new Report([.. edge.Select(row => row with { Fits = 9 })]).MeetsRule() is null;

        static Row[] Results(int fewer, long cost) =>
        [
            .. from problem in Problem.Names
               from dataset in Enumerable.Range(1, Study.MainDatasets)
               from method in Study.MainMethods
               let reuses = method == "reuse"
               select new Row(problem, dataset, method, 0, Problem.FoldCount, reuses && dataset <= fewer ? 7 : 8,
                   reuses ? cost : 1000, 0, 0, 0, ""),
        ];
    }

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
