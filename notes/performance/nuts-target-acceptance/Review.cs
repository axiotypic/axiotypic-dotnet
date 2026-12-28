// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Row = NutsAcceptance.Results.Row;

namespace NutsAcceptance;

internal static class Review
{
    private const string Header =
        "model,warmup,target,datasets,fits,divFits,depthFits,energyFails,essFails,rhatFails,pass,pass102,pass105," +
        "passWithoutRhat,accuracyFails,tailFails,missedByChecks,onlyRhatCaught,meanAbsErrorSd,meanAbsTailError," +
        "meanAccept,meanGradients,meanMs,costChange,costDatasetSd,costSeedSd,passChange,passDatasetSd,passSeedSd," +
        "passingPairs,bulkEfficiency,tailEfficiency";

    internal sealed record Accuracy(double MeanErrorSd, double MeanZ, double SecondZ, double Lower, double Upper)
    {
        internal bool Tails => Lower is >= 0.01 and <= 0.04 && Upper is >= 0.01 and <= 0.04;
        internal bool Pass => Tails && MeanZ <= 5 && SecondZ <= 5;
    }

    private sealed record Fit(int Id, Row Row, Accuracy? Check)
    {
        internal bool OtherChecks => Row.Div == 0 && Row.Depth == 0 && Row.Bfmi >= 0.3 && Row.Enough;
        internal bool Pass => OtherChecks && Row.Rhat <= 1.01;
    }

    internal static IEnumerable<string> Summarize(IEnumerable<string> datasets, IEnumerable<string> growth)
    {
        var fits = Read(datasets, false).Concat(Read(growth, true))
            .ToLookup(f => (f.Row.Name, f.Row.Warm, f.Row.Target, f.Id));
        yield return Header;
        foreach (var name in Dataset.Names.Append("growth"))
        {
            foreach (var budget in new[] { 500, 1000 })
            {
                Fit[] Arm(double target)
                {
                    var repeat = name == "growth";
                    var records = new List<Fit>();
                    foreach (var id in Enumerable.Range(1, repeat ? 1 : Dataset.Count))
                    {
                        var rows = fits[(name, budget, target, id)].OrderBy(f => f.Row.Seed).ToArray();
                        var expected = repeat ? Enumerable.Range(7, 12) : Enumerable.Range(Dataset.FirstSeed(id), Dataset.Seeds);
                        if (!rows.Select(f => f.Row.Seed).SequenceEqual(expected))
                        {
                            throw new InvalidDataException($"Missing or duplicate fit for {name} {id} at {budget}, {target}.");
                        }

                        records.AddRange(rows);
                    }

                    return records.ToArray();
                }

                var baseline = Arm(0.9);
                yield return Compare(Arm(0.8), baseline);
                yield return Compare(baseline, baseline);
                yield return Compare(Arm(0.95), baseline);
            }
        }
    }

    private static IEnumerable<Fit> Read(IEnumerable<string> lines, bool growth)
    {
        using var file = lines.GetEnumerator();
        if (!file.MoveNext() || file.Current != Experiment.Header + (growth ? "" : Dataset.Columns))
        {
            throw new InvalidDataException("Unexpected fit columns.");
        }

        var references = new Dictionary<(string, int), MarginalReference>();
        while (file.MoveNext())
        {
            var a = file.Current.Split(',');
            if (a.Length != (growth ? 25 : 34))
            {
                throw new InvalidDataException("Unexpected fit width.");
            }

            var row = Results.Parse(a[..25], growth ? 18 : Dataset.FirstSeed(Dataset.Count) + Dataset.Seeds - 1);
            if (growth)
            {
                if (row.Name != "growth")
                {
                    throw new InvalidDataException("Expected GrowthCurve.");
                }

                yield return new(1, row, null);
                continue;
            }

            var id = int.Parse(a[25], CultureInfo.InvariantCulture);
            if (id is < 1 or > Dataset.Count || !Dataset.Names.Contains(row.Name, StringComparer.Ordinal))
            {
                throw new InvalidDataException("Unknown dataset.");
            }

            double F(int i) => double.Parse(a[i], CultureInfo.InvariantCulture);
            var reference = new MarginalReference(F(26), F(27), F(28), F(29));
            if (!references.TryAdd((row.Name, id), reference) && references[(row.Name, id)] != reference)
            {
                throw new InvalidDataException("Reference changed between matched fits.");
            }

            var sd = Math.Sqrt(reference.Second - reference.Mean * reference.Mean);
            double mean = Math.Abs(row.Mean0 - reference.Mean), second = Math.Abs(row.Second0 - reference.Second);
            double meanError = F(30), secondError = F(31), lower = F(32), upper = F(33);
            if (!double.IsFinite(sd + mean + second + meanError + secondError + lower + upper + reference.Lower + reference.Upper) ||
                sd <= 0 || meanError <= 0 || secondError <= 0 || lower < 0 || upper < 0 || lower + upper > 1 ||
                reference.Lower >= reference.Upper)
            {
                throw new InvalidDataException("Invalid reference or estimate.");
            }

            yield return new(id, row, new(mean / sd, mean / meanError, second / secondError, lower, upper));
        }
    }

    // The spread of dataset means includes the noise from a finite number of seeds.
    // Pool variance around each dataset's own mean to describe within-dataset variation separately.
    internal static (double Mean, double? Between, double Within) Variation(double[][] differences)
    {
        var means = differences.Select(group => group.Average()).ToArray();
        static double SumSquares(double[] values, double mean) => values.Sum(x => (x - mean) * (x - mean));
        var within = differences.Select((group, i) => SumSquares(group, means[i])).Sum();
        var average = means.Average();
        return (average, means.Length == 1 ? null : Math.Sqrt(SumSquares(means, average) / (means.Length - 1)),
            Math.Sqrt(within / (differences.Sum(group => group.Length) - means.Length)));
    }

    private static string Compare(Fit[] rows, Fit[] baseline)
    {
        var pairs = rows.Zip(baseline).GroupBy(pair => pair.First.Id).ToArray();
        double[][] Differences(Func<Fit, Fit, double> difference) => pairs
            .Select(group => group.Select(p => difference(p.First, p.Second)).ToArray()).ToArray();
        var cost = Variation(Differences((a, b) => a.Row.Cost / b.Row.Cost - 1));
        var pass = Variation(Differences((a, b) => (a.Pass ? 1 : 0) - (b.Pass ? 1 : 0)));
        var clean = rows.Zip(baseline).Where(p => p.First.Pass && p.Second.Pass &&
            p.First.Check?.Pass != false && p.Second.Check?.Pass != false).ToArray();
        double? Efficiency(Func<Row, double> ess) => clean.Length == 0 ? null : clean.Average(p =>
            (ess(p.First.Row) / p.First.Row.Cost) / (ess(p.Second.Row) / p.Second.Row.Cost));
        var first = rows[0].Row;
        var known = first.Name != "growth";
        int? Failures(Func<Fit, bool> condition) => known ? rows.Count(condition) : null;
        double? Average(Func<Accuracy, double> measure) => known ? rows.Average(f => measure(f.Check!)) : null;
        object?[] fields =
        [
            first.Name, first.Warm, first.Target, pairs.Length, rows.Length,
            rows.Count(f => f.Row.Div > 0), rows.Count(f => f.Row.Depth > 0), rows.Count(f => f.Row.Bfmi < 0.3),
            rows.Count(f => !f.Row.Enough), rows.Count(f => f.Row.Rhat > 1.01), rows.Count(f => f.Pass),
            rows.Count(f => f.OtherChecks && f.Row.Rhat <= 1.02), rows.Count(f => f.OtherChecks && f.Row.Rhat <= 1.05),
            rows.Count(f => f.OtherChecks), Failures(f => !f.Check!.Pass), Failures(f => !f.Check!.Tails),
            Failures(f => f.Pass && !f.Check!.Pass), Failures(f => f.OtherChecks && !f.Pass && !f.Check!.Pass),
            Average(a => a.MeanErrorSd), Average(a => (Math.Abs(a.Lower - 0.025) + Math.Abs(a.Upper - 0.025)) / 2),
            rows.Average(f => f.Row.Accept), rows.Average(f => f.Row.Cost), rows.Average(f => f.Row.Ms),
            cost.Mean, cost.Between, cost.Within, pass.Mean, pass.Between, pass.Within,
            clean.Length, Efficiency(r => r.Bulk), Efficiency(r => r.Tail)
        ];
        return string.Join(",", fields.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)));
    }
}
