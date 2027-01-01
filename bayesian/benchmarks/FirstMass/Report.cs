// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.FirstMass;

// One part of the rule. The change goes in only if every part is met.
internal sealed record Part(string Name, string Value, string Limit, bool Met);

// Tables of the results and the decision by the rule in the README.
internal sealed class Report(IReadOnlyList<Row> rows, Func<string, (int Pairs, int Draws, Reference[] Known)> plan)
{
    // The limits were fixed before the main run.
    private const double LargeCost = 0.8;
    private const double AnyCost = 1.1;
    private const double LostPasses = 0.03;
    private const double LeastChance = 0.05;
    private const double LeastYield = 0.9;
    private const double LostAccuracy = 0.01;
    private const double LargestDistance = 5;

    internal void Write(TextWriter output)
    {
        string[] cases = [.. Case.Names.Where(name => Pairs(name).Length > 0)];
        output.WriteLine("| Model | Pairs | Share of warm-up gradients in the first 100 iterations, equal masses | Warm-up gradients, ratio | ESS per gradient, ratio | Passed, equal masses | Passed, mass from the gradient | Lost | Gained |");
        output.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var name in cases.Where(Case.JudgesCost))
        {
            var pairs = Pairs(name);
            output.WriteLine(Line($"| `{name}` | {pairs.Length} | {100.0 * pairs.Sum(pair => pair.Equal.Early) / pairs.Sum(pair => pair.Equal.Warmup):F0}% | {Show(Ratio(pairs, row => row.Warmup))} | {Show(Ratio(pairs, row => row.Yield))} | {pairs.Count(pair => pair.Equal.Passed)} | {pairs.Count(pair => pair.Gradient.Passed)} | {pairs.Count(Lost)} | {pairs.Count(Gained)} |"));
        }

        // The rule uses only the runs with the settings of the targets' own study. The others show the accuracy with the defaults.
        output.WriteLine("\n| Target with a known answer | Pairs | Inaccurate fits, equal masses | Inaccurate fits, mass from the gradient | Largest distance, equal masses | Largest distance, mass from the gradient |");
        output.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: |");
        foreach (var name in cases.Where(name => plan(name).Known.Length > 0))
        {
            var pairs = Pairs(name);
            output.WriteLine(Line($"| `{name}` | {pairs.Length} | {pairs.Count(pair => Inaccurate(pair.Equal))} | {pairs.Count(pair => Inaccurate(pair.Gradient))} | {Distance(name, Fit.Equal):F1} | {Distance(name, Fit.Gradient):F1} |"));
        }

        output.WriteLine("\n| Model | Masses | Failed fits by kind of check | Steps per draw | Divergences in warm-up, for each fit | Smallest inverse mass at the start |");
        output.WriteLine("| --- | --- | --- | ---: | ---: | ---: |");
        foreach (var name in cases)
        {
            foreach (var arm in new[] { Fit.Equal, Fit.Gradient })
            {
                var fits = Of(name, arm);
                var failed = fits.Where(row => !row.Passed).GroupBy(row => row.Failed).OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => $"{group.Key} {group.Count()}");
                output.WriteLine(Line($"| `{name}` | {(arm == Fit.Equal ? "Equal" : "From the gradient")} | {string.Join(", ", failed)} | {Mean(fits, row => row.Steps) / (4 * plan(name).Draws):F0} | {fits.Average(row => row.WarmupDivergences):F1} | {fits.Min(row => row.SmallestMass):G2} |"));
            }
        }

        if (Decide() is not { } parts)
        {
            output.WriteLine("\nNo decision. The rule needs every planned model, seed and arm exactly once.");
            return;
        }

        output.WriteLine("\n| Part of the rule | Result | Limit | Met |");
        output.WriteLine("| --- | --- | --- | --- |");
        foreach (var part in parts)
        {
            output.WriteLine($"| {part.Name} | {part.Value} | {part.Limit} | {(part.Met ? "Yes" : "No")} |");
        }

        output.WriteLine($"\n{(parts.All(part => part.Met) ? "The rule is met." : "The rule is not met.")}");
    }

    /// <summary>Applies the rule. Returns null if a planned fit is missing or repeated, or if there are others.</summary>
    internal Part[]? Decide()
    {
        var planned = Case.Names.SelectMany(name => Enumerable.Range(1, plan(name).Pairs).SelectMany(seed => new[] { Fit.Equal, Fit.Gradient }
            .Select(arm => (name, arm, (ulong)seed)))).Order();
        if (!planned.SequenceEqual(rows.Select(row => (row.Case, row.Arm, row.Seed)).Order()))
        {
            return null;
        }

        string[] judged = [.. Case.Names.Where(Case.JudgesCost)];
        string[] known = [.. Case.Names.Where(name => !Case.JudgesCost(name))];
        var costs = judged.ToDictionary(name => name, name => Ratio(Pairs(name), row => row.Warmup).Mean);
        string[] sampled = [.. judged.Where(Case.JudgesDraws)];
        var yields = sampled.ToDictionary(name => name, name => Ratio(Pairs(name), row => row.Yield).Mean);
        var largest = Math.Exp(judged.Where(Case.IsLargest).Average(name => Math.Log(costs[name])));
        var (dearest, lowest) = (judged.MaxBy(name => double.IsNaN(costs[name]) ? double.PositiveInfinity : costs[name])!, sampled.MinBy(name => yields[name])!);

        // A model whose fits never pass cannot show a loss, and would only make the change in the share look smaller. The small
        // models have most of the seeds, so the large ones also have a test of their own.
        var able = sampled.Select(Pairs).Where(pairs => pairs.Any(pair => pair.Equal.Passed || pair.Gradient.Passed)).SelectMany(pairs => pairs).ToArray();
        var change = able.Select(pair => (pair.Gradient.Passed ? 1.0 : 0) - (pair.Equal.Passed ? 1 : 0)).DefaultIfEmpty(double.NaN).Average();
        var large = sampled.Where(Case.IsLarge).SelectMany(Pairs).ToArray();
        var (lost, gained) = (large.Count(Lost), large.Count(Gained));
        var chance = Chance(lost, gained);
        var broken = known.Concat(judged).Select(name => (Equal: Of(name, Fit.Equal).Count(Broken), Gradient: Of(name, Fit.Gradient).Count(Broken))).ToArray();

        // No fit of the centered funnel passes its own study with either start, so it cannot lose a pass.
        string[] accurate = [.. known.Where(name => !name.StartsWith("centered", StringComparison.Ordinal))];
        var errors = accurate.Max(name => Pairs(name).Average(pair => (Inaccurate(pair.Gradient) ? 1.0 : 0) - (Inaccurate(pair.Equal) ? 1 : 0)));
        var distance = accurate.Select(name => Distance(name, Fit.Gradient)).Aggregate(Math.Max);
        return
        [
            new("Warm-up gradients with about 5,000 parameters, mean over the three models", Line($"{largest:F3}"), Line($"At most {LargeCost}"), largest <= LargeCost),
            new("Warm-up gradients, the model with the highest ratio", Line($"{costs[dearest]:F3} (`{dearest}`)"), Line($"At most {AnyCost}"), costs.Values.All(value => value <= AnyCost)),
            new("Change in the share of fits that pass, over the models where any fit passes", Line($"{100 * change:+0.0;-0.0;0.0} points"), Line($"At least {-100 * LostPasses:F0} points"), change >= -LostPasses),
            new("Large models: pairs that lost a pass and pairs that gained one", Line($"{lost} and {gained} (chance {chance:F3})"), Line($"Chance at least {LeastChance}"), chance >= LeastChance),
            new("ESS per gradient after warm-up, the model with the lowest ratio", Line($"{yields[lowest]:F3} (`{lowest}`)"), Line($"At least {LeastYield}"), yields.Values.All(value => value >= LeastYield)),
            new("Fits that stopped with an error", $"{broken.Sum(pair => pair.Gradient)}, against {broken.Sum(pair => pair.Equal)}", "No more than with equal masses", broken.Sum(pair => pair.Gradient) <= broken.Sum(pair => pair.Equal)),
            new("Rise in the share of inaccurate fits of a target with a known answer, in the `(0.8)` runs", Line($"{100 * errors:F1} points"), Line($"At most {100 * LostAccuracy:F0} point"), errors <= LostAccuracy),
            new("Largest distance from a known answer over all fits, in standard errors, in the `(0.8)` runs", Line($"{distance:F1}"), Line($"At most {LargestDistance}"), distance <= LargestDistance),
        ];
    }

    private static bool Lost((Row Equal, Row Gradient) pair) => pair.Equal.Passed && !pair.Gradient.Passed;
    private static bool Gained((Row Equal, Row Gradient) pair) => !pair.Equal.Passed && pair.Gradient.Passed;

    // The chance of at least this many losses among the pairs that changed, if a loss and a gain were equally likely.
    private static double Chance(int lost, int gained) => lost == 0 ? 1 : new BinomialDistribution(lost + gained, 0.5).UpperProbability(lost - 1);

    private static bool Broken(Row row) => row.Failed == "X";
    private static bool Inaccurate(Row row) => Broken(row) || row.Inaccurate.Length > 0;

    // The distance of the mean over all fits of one arm from the known answer, for the quantity that is furthest away. The spread
    // between the fits gives the standard error, so a fit that misjudges its own error does no harm. Math.Max keeps a NaN, which
    // meets no limit. Enumerable.Max would ignore it.
    private double Distance(string name, string arm)
    {
        var fits = Of(name, arm).Where(row => !Broken(row)).ToArray();
        return fits.Length == 0 ? double.NaN : plan(name).Known.SelectMany((quantity, i) => new[]
        {
            Away(2 * i, quantity.Mean, quantity.MeanError), Away((2 * i) + 1, quantity.MeanSquare, quantity.MeanSquareError),
        }).Aggregate(Math.Max);

        double Away(int i, double expected, double error)
        {
            double[] values = [.. fits.Select(row => row.Averages[i])];
            return Math.Abs(values.Average() - expected) / double.Hypot(Deviation(values) / Math.Sqrt(values.Length), error);
        }
    }

    // Both arms of a pair have the same start and random numbers, so compare them seed by seed. The interval is a 95% t interval
    // for the mean logarithm of the ratio. A pair with a fit that stopped has no ratio. A model with an
    // undefined ratio gets NaN, which meets no limit.
    private static (double Mean, double Low, double High) Ratio((Row Equal, Row Gradient)[] pairs, Func<Row, double> measure)
    {
        double[] logs = [.. pairs.Where(pair => !Broken(pair.Equal) && !Broken(pair.Gradient)).Select(pair => Math.Log(measure(pair.Gradient) / measure(pair.Equal)))];
        var mean = logs.DefaultIfEmpty(double.NaN).Average();
        if (!double.IsFinite(mean))
        {
            return (double.NaN, double.NaN, double.NaN);
        }

        if (logs.Length < 2)
        {
            return (Math.Exp(mean), 0, double.PositiveInfinity);
        }

        var margin = new StudentTDistribution(logs.Length - 1).Quantile(0.975) * Deviation(logs) / Math.Sqrt(logs.Length);
        return (Math.Exp(mean), Math.Exp(mean - margin), Math.Exp(mean + margin));
    }

    private static double Deviation(double[] values)
    {
        var mean = values.Average();
        return Math.Sqrt(values.Sum(value => (value - mean) * (value - mean)) / (values.Length - 1));
    }

    // A run that stopped can leave a fit without its partner. The tables leave that fit out, and Decide refuses the file.
    private (Row Equal, Row Gradient)[] Pairs(string name) =>
    [
        .. rows.Where(row => row.Case == name && row.Arm == Fit.Equal).OrderBy(row => row.Seed)
            .Join(rows.Where(row => row.Case == name && row.Arm == Fit.Gradient), row => row.Seed, row => row.Seed, (equal, gradient) => (equal, gradient)),
    ];

    private Row[] Of(string name, string arm) => [.. Pairs(name).Select(pair => arm == Fit.Equal ? pair.Equal : pair.Gradient)];

    private static double Mean(Row[] fits, Func<Row, double> measure) =>
        fits.Where(row => !Broken(row)).Select(measure).DefaultIfEmpty(double.NaN).Average();
    private static string Show((double Mean, double Low, double High) ratio) => Line($"{ratio.Mean:F2} ({ratio.Low:F2} to {ratio.High:F2})");
    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>Checks the rule on made-up results: one study that meets it, then the same study with one fault at a time.</summary>
    internal static bool DecidesCorrectly()
    {
        const int Seeds = 100;
        static (int, int, Reference[]) Plan(string name) => (Seeds, 1_000, Case.JudgesCost(name) ? [] : [new("x", 0, 1)]);
        Row[] study = [.. Case.Names.SelectMany(name => Enumerable.Range(1, Seeds).SelectMany(seed => new[]
        {
            Made(name, Fit.Equal, seed), Made(name, Fit.Gradient, seed) with { Warmup = Case.IsLargest(name) ? 790 : 1_090 },
        }))];

        return Meets(row => row)
            && Fails(0, row => Case.IsLargest(row.Case) ? row with { Warmup = 810 } : row)
            && Fails(1, row => row.Case == "scales" ? row with { Warmup = 1_110 } : row)
            && Meets(row => row.Seed <= 3 && !Case.IsLarge(row.Case) ? row with { Failed = "D" } : row)
            && Fails(2, row => row.Seed <= 9 && !Case.IsLarge(row.Case) ? row with { Failed = "D" } : row)
            && Meets(row => row is { Case: "linear-1000", Seed: <= 4 } ? row with { Failed = "R" } : row)
            && Fails(3, row => row is { Case: "linear-1000", Seed: <= 5 } ? row with { Failed = "R" } : row)
            && Meets(row => row.Case == "poisson" ? row with { Steps = 1_090 } : row)
            && Fails(4, row => row.Case == "poisson" ? row with { Steps = 1_120 } : row)
            && Fails(5, row => row is { Case: "tail", Seed: 1 } ? row with { Failed = "X" } : row)
            && Meets(row => row is { Case: "rotated (0.8)", Seed: 1 } ? row with { Inaccurate = "M" } : row)
            && Fails(6, row => row is { Case: "rotated (0.8)", Seed: <= 2 } ? row with { Inaccurate = "M" } : row)
            && Meets(row => row.Case == "centered (0.8)" ? row with { Inaccurate = "T" } : row)
            && Fails(7, row => row.Case == "radon (0.8)" ? row with { Averages = [row.Averages[0] + 0.1, row.Averages[1]] } : row)
            && Fails(1, row => row.Case == "poisson" ? row with { Failed = "X" } : row)
            && Fails(4, row => row is { Case: "poisson", Seed: 1 } ? row with { Bulk = double.NaN } : row)
            && Fails(7, row => row.Case == "rotated (0.8)" ? row with { Failed = "X" } : row)
            && Fails(4, row => row.Case == "poisson" ? row with { Bulk = 449.96 } : row)
            && !new Report([.. study.Select(row => row with { Failed = "D" })], Plan).Decide()![2].Met
            && Row.Parse((study[0] with { Averages = [1 / 3.0] }).ToString()).Averages[0] == 1 / 3.0
            && new Report([.. study, study[0]], Plan).Decide() is null
            && Refuses(study[1..]) && Refuses([.. study[1..].Select(row => row.Arm == Fit.Gradient ? row with { Failed = "X" } : row)]);

        bool Meets(Func<Row, Row> change) => Decision(change).All(part => part.Met);
        bool Fails(int part, Func<Row, Row> change) => !Decision(change)[part].Met;

        // The rows go through the format of the file, as the recorded ones do.
        Part[] Decision(Func<Row, Row> change) =>
            new Report([.. study.Select(row => Row.Parse((row.Arm == Fit.Equal ? row : change(row)).ToString()))], Plan).Decide()!;

        // The tables must still appear for a file that gives no decision.
        static bool Refuses(Row[] stopped)
        {
            using var text = new StringWriter();
            new Report(stopped, Plan).Write(text);
            return text.ToString().Contains("No decision", StringComparison.Ordinal);
        }

        static Row Made(string name, string arm, int seed) => new(name, arm, (ulong)seed, 500, 1_000, 1_000, 0, 500, 500, 1, 1, 0, 0, 1, 1, 1, "", "",
            Case.JudgesCost(name) ? [] : [0.1 * (((seed % 2) * 2) - 1), 1 + (0.1 * (((seed % 2) * 2) - 1))]);
    }
}
