// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.WholeCurve;

/// <summary>Tables of the results, the two checks and the decision by the rule in the README.</summary>
internal sealed class Report(IReadOnlyList<Row> rows)
{
    // The limits were fixed before the main run.
    internal const double DensityTolerance = 1e-10;
    private const double LargestDistance = 5;
    private const double LeastGain = 1.25;
    private const double LargestSpread = 0.5;

    private readonly string[] _models = [.. Problem.Names.Where(name => rows.Any(row => row.Model == name))];

    internal bool Write(TextWriter output)
    {
        output.WriteLine("| Model | Form | Parameters | Fits | Passed | Divergences | Fits with any | Steps per draw | Lowest ESS | ESS per 1,000 gradients |");
        output.WriteLine("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var model in _models)
        {
            foreach (var form in Problem.Forms)
            {
                var fits = Of(model, form);
                output.WriteLine(Line($"| `{model}` | {(form == Problem.Whole ? "Whole curve" : "Present")} | {fits[0].Coordinates:N0} | {fits.Length} | {fits.Count(Passed)} | {fits.Sum(row => row.Divergences)} | {fits.Count(row => row.Divergences > 0)} | {Mean(fits, row => row.DrawSteps / 4000.0):F0} | {Mean(fits, row => row.Ess):N0} | {Mean(fits, PerGradient):F2} |"));
            }
        }

        output.WriteLine("\n| Model | Ratio of ESS per gradient | With warm-up | Whole-curve form | SD of whole level over level | SD of whole slope over slope | Level against curve | Slope against curve |");
        output.WriteLine("| --- | ---: | ---: | --- | ---: | ---: | ---: | ---: |");
        foreach (var model in _models)
        {
            var (ratio, low, high) = Ratio(model, PerGradient);
            var fits = Of(model, Problem.Whole);
            output.WriteLine(Line($"| `{model}` | {ratio:F2} ({low:F2} to {high:F2}) | {Ratio(model, row => row.Ess / (row.WarmupSteps + row.DrawSteps)).Mean:F2} | {Verdict(model)} | {Median(fits, row => row.LevelSpread)} | {Median(fits, row => row.SlopeSpread)} | {Median(fits, row => row.LevelCorrelation)} | {Median(fits, row => row.SlopeCorrelation)} |"));
        }

        output.WriteLine();
        output.WriteLine(Recommendation() ?? "No recommendation for the guide. The rule needs every planned model, seed and form exactly once.");
        output.WriteLine(Line($"\nLargest relative difference in log density: {Largest([.. rows.Select(row => row.DensityDifference)]):E1}."));
        var distances = _models.SelectMany(Distances).ToArray();
        output.WriteLine(Line($"Largest distance between two posterior means, over {distances.Length} pairs: {Largest(distances):F1} Monte Carlo standard errors. Root mean square: {Math.Sqrt(distances.Select(value => value * value).DefaultIfEmpty().Average()):F2}, where chance alone gives about 1."));

        output.WriteLine("\n| Model | Form | Failed | Worst quantities |");
        output.WriteLine("| --- | --- | --- | --- |");
        foreach (var model in _models)
        {
            foreach (var form in Problem.Forms)
            {
                var fits = Of(model, form);
                var failed = fits.Where(row => row.Failed.Length > 0).GroupBy(row => row.Failed).Select(group => $"{group.Key} {group.Count()}");
                var worst = fits.GroupBy(row => row.Worst).OrderByDescending(group => group.Count()).Take(3).Select(group => $"`{group.Key}` {group.Count()}");
                output.WriteLine($"| `{model}` | {form} | {string.Join(", ", failed)} | {string.Join(", ", worst)} |");
            }
        }

        WriteSpreads(output);
        var passed = ChecksPass();
        output.WriteLine($"\nThe checks of the log densities and the posterior means {(passed ? "passed" : "FAILED")}.");
        return passed;
    }

    /// <summary>Checks every density difference and every distance. A value that is not a number fails, because it is not below the limit.</summary>
    internal bool ChecksPass() => rows.All(row => row.DensityDifference <= DensityTolerance)
        && _models.SelectMany(Distances).All(distance => distance <= LargestDistance);

    // Max skips a value that is not a number, which would hide it.
    private static double Largest(double[] values) => Array.Exists(values, double.IsNaN) ? double.NaN : values.DefaultIfEmpty().Max();

    // The plan did not have this table. It asks whether the spread of one data set says which form suits that data set.
    private void WriteSpreads(TextWriter output)
    {
        var pairs = _models.SelectMany(model => Of(model, Problem.Present).Zip(Of(model, Problem.Whole)))
            .Select(pair => (Spread: Spread(pair.Second), Gain: PerGradient(pair.Second) / PerGradient(pair.First), pair.First, pair.Second)).ToArray();
        output.WriteLine("\n| Larger spread of the data set | Data sets | Ratio of ESS per gradient | Whole-curve form had more | Passed, present | Passed, whole curve |");
        output.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: |");
        double[] limits = [0, 0.1, 0.25, 0.5, 1, 1.5, double.PositiveInfinity];
        for (var i = 1; i < limits.Length; i++)
        {
            var (low, high) = (limits[i - 1], limits[i]);
            var group = pairs.Where(pair => pair.Spread > low && pair.Spread <= high).ToArray();
            if (group.Length > 0)
            {
                var label = double.IsInfinity(high) ? Line($"Above {low}") : low == 0 ? Line($"At most {high}") : Line($"{low} to {high}");
                output.WriteLine(Line($"| {label} | {group.Length} | {Math.Exp(group.Average(pair => Math.Log(pair.Gain))):F2} | {group.Count(pair => pair.Gain > 1)} | {group.Count(pair => Passed(pair.First))} | {group.Count(pair => Passed(pair.Second))} |"));
            }
        }
    }

    // The larger of the two spreads, or the only one if the model has no slope.
    private static double Spread(Row row) => Problem.HasSlope(row.Model) ? Math.Max(row.LevelSpread, row.SlopeSpread) : row.LevelSpread;

    /// <summary>Says how the whole-curve form did on one model: better, worse or neither.</summary>
    internal string Verdict(string model)
    {
        var (ratio, low, high) = Ratio(model, PerGradient);
        if (!double.IsFinite(ratio))
        {
            throw new InvalidOperationException($"A fit of '{model}' has no effective sample size.");
        }

        var gain = Of(model, Problem.Whole).Count(Passed) - Of(model, Problem.Present).Count(Passed);
        return gain >= 0 && ratio >= LeastGain && low > 1 ? "Better"
            : gain <= 0 && ratio <= 1 / LeastGain && high < 1 ? "Worse"
            : "No clear difference";
    }

    /// <summary>Applies the rule for the guide. Returns null if a planned fit is missing or repeated, or if there are others.</summary>
    internal string? Recommendation()
    {
        var planned = Problem.Names.SelectMany(name => Problem.Forms.SelectMany(form =>
            Enumerable.Range(1, (int)Problem.MainSeeds(name)).Select(seed => (name, form, (ulong)seed)))).Order();
        if (!planned.SequenceEqual(rows.Select(row => (row.Model, row.Form, row.Seed)).Order()))
        {
            return null;
        }

        var verdicts = _models.ToDictionary(model => model, Verdict);
        var better = verdicts.Count(entry => entry.Value == "Better");
        var worse = verdicts.Where(entry => entry.Value == "Worse").Select(entry => entry.Key).ToArray();
        if (better * 2 >= _models.Length && worse.Length == 0)
        {
            return "The guide can recommend the whole-curve form for all such models.";
        }

        // The form should help if the level and the slope of the whole curve are both at most half as uncertain as the original ones.
        bool Close(string model) => Middle(Of(model, Problem.Whole), row => row.LevelSpread) <= LargestSpread
            && (!Problem.HasSlope(model) || Middle(Of(model, Problem.Whole), row => row.SlopeSpread) <= LargestSpread);
        var close = _models.Where(Close).ToArray();
        return close.Count(model => verdicts[model] == "Better") * 2 >= close.Length && close.Length > 0 && !worse.Any(Close)
            ? "The guide can recommend the whole-curve form if the whole level and slope are much less uncertain than the original ones."
            : "The guide can describe the whole-curve form as something to try, without a rule for when.";
    }

    /// <summary>Checks the decisions on made-up results.</summary>
    internal static bool DecidesCorrectly()
    {
        // A full study in which the whole-curve form is better everywhere, then the same study with one fault at a time.
        Row[] study = [.. Problem.Names.SelectMany(name => Enumerable.Range(1, (int)Problem.MainSeeds(name)).SelectMany(seed => new[]
        {
            Made(Problem.Present, seed, 1000, false) with { Model = name },
            Made(Problem.Whole, seed, 2000 + (10 * (seed % 3)), false) with { Model = name },
        }))];
        var last = study[^1];
        var full = new Report(study);
        if (full.Recommendation() is null || !full.ChecksPass()
            || new Report(study[..^2]).Recommendation() is not null || new Report([.. study, .. study[^2..]]).Recommendation() is not null
            || new[]
            {
                last with { DensityDifference = double.NaN }, last with { DensityDifference = 1e-9 }, last with { Level = double.NaN },
                last with { Slope = double.NaN }, last with { Slope = 8 }, last with { SlopeError = double.NaN },
            }.Any(faulty => new Report([.. study[..^1], faulty]).ChecksPass())
            || new Report([study[^2] with { LevelError = 0 }, last with { Level = 1, LevelError = 0 }]).ChecksPass())
        {
            return false;
        }

        return Case(2, 0, 0) == "Better" && Case(1.2, 0, 0) == "No clear difference" && Case(0.5, 0, 0) == "Worse"
            && Case(2, 0, 1) == "No clear difference" && Case(0.5, 1, 0) == "No clear difference" && Case(2, 1, 0) == "Better";

        static string Case(double ratio, int presentFailures, int wholeFailures)
        {
            var fits = Enumerable.Range(1, 10).SelectMany(seed => new[]
            {
                Made(Problem.Present, seed, 1000, seed <= presentFailures),
                Made(Problem.Whole, seed, ratio * (1000 + (10 * (seed % 3))), seed <= wholeFailures),
            });
            return new Report([.. fits]).Verdict("guide");
        }

        static Row Made(string form, int seed, double ess, bool failed) => new("guide", form, (ulong)seed, 1, 1000, 1000, 0, 0, failed ? "D" : "", "",
            1, ess, ess, 1, "level", 0, 1, 0, 1, 1, 1, 0, 0, 0);
    }

    // Both forms fitted the same data with the same seed, so compare them seed by seed. The interval is a t interval for the mean
    // logarithm of the ratio.
    private (double Mean, double Low, double High) Ratio(string model, Func<Row, double> measure)
    {
        double[] logs = [.. Of(model, Problem.Present).Zip(Of(model, Problem.Whole), (present, whole) => Math.Log(measure(whole) / measure(present)))];
        var mean = logs.Average();
        if (logs.Length < 2)
        {
            return (Math.Exp(mean), 0, double.PositiveInfinity);
        }

        var error = Math.Sqrt(logs.Sum(value => (value - mean) * (value - mean)) / (logs.Length - 1) / logs.Length);
        var margin = new StudentTDistribution(logs.Length - 1).Quantile(0.975) * error;
        return (Math.Exp(mean), Math.Exp(mean - margin), Math.Exp(mean + margin));
    }

    // How far apart the two forms put the level and the slope, in Monte Carlo standard errors, where both fits passed. Only a
    // model without a slope leaves the slope out.
    private IEnumerable<double> Distances(string model) => Of(model, Problem.Present).Zip(Of(model, Problem.Whole))
        .Where(pair => Passed(pair.First) && Passed(pair.Second))
        .SelectMany(pair => new[]
        {
            Distance(pair.First.Level, pair.First.LevelError, pair.Second.Level, pair.Second.LevelError),
            Distance(pair.First.Slope, pair.First.SlopeError, pair.Second.Slope, pair.Second.SlopeError),
        }.Take(Problem.HasSlope(model) ? 2 : 1));

    private static double Distance(double first, double firstError, double second, double secondError) =>
        Math.Abs(first - second) / Math.Sqrt((firstError * firstError) + (secondError * secondError));

    private Row[] Of(string model, string form)
    {
        Row[] fits = [.. rows.Where(row => row.Model == model && row.Form == form).OrderBy(row => row.Seed)];
        var other = rows.Where(row => row.Model == model && row.Form != form).Select(row => row.Seed).Order();
        return fits.Select(row => row.Seed).SequenceEqual(other) ? fits
            : throw new InvalidOperationException($"The two forms of '{model}' do not have the same seeds.");
    }

    private static bool Passed(Row row) => row.Failed.Length == 0;
    private static double PerGradient(Row row) => 1000 * row.Ess / row.DrawSteps;

    // The geometric mean, because the values of different data sets can differ many times over.
    private static double Mean(Row[] fits, Func<Row, double> measure) => Math.Exp(fits.Average(row => Math.Log(measure(row))));

    private static double Middle(Row[] fits, Func<Row, double> measure)
    {
        double[] values = [.. fits.Select(measure).Order()];
        return (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2;
    }

    private static string Median(Row[] fits, Func<Row, double> measure) =>
        Middle(fits, measure) is var value && double.IsNaN(value) ? "" : value.ToString("F2", CultureInfo.InvariantCulture);

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
