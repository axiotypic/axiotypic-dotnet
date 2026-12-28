// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace NutsAcceptance;

internal static class Results
{
    private const string Header =
        "model,warmup,target,n,divDraws,divFits,depthDraws,depthFits,rhatFails,bfmiFails,essBelow400," +
        "cleanFits,strictFits,medianMaxRhat,worstRhat,medianMinBulk,medianMinTail,meanAcceptance," +
        "meanStep,meanWarmEval,meanDrawEval,medianMs,mean0,mean1,second0,second1,spread,evalRatio," +
        "evalLo,evalHi,wallRatio,bulkEff,bulkLo,bulkHi,tailEff,tailLo,tailHi,bulkPerSec,tailPerSec," +
        "bulkRetained,tailRetained,cleanPairs,cleanBulkEff,cleanTailEff,cleanGain,cleanLoss," +
        "passDelta,passLo,passHi,evalPerPass,bulkVs90,tailVs90,evalVs90,warmDiv,warmHits";

    internal static IEnumerable<string> Summarize(IEnumerable<string> lines)
    {
        using var file = lines.GetEnumerator();
        if (!file.MoveNext() || file.Current != Experiment.Header)
        {
            throw new InvalidDataException("Unexpected columns.");
        }

        var records = new List<Row>();
        while (file.MoveNext())
        {
            records.Add(Parse(file.Current.Split(',')));
        }

        var smoke = records.Count == 36;
        if (records.Count != 1044 && !smoke)
        {
            throw new InvalidDataException("Expected a complete run or one seed for every model and budget.");
        }

        yield return Header;
        var groups = records.GroupBy(r => (r.Name, r.Warm)).ToArray();
        if (groups.Length != 12)
        {
            throw new InvalidDataException("Expected six models at each of two warm-up budgets.");
        }

        foreach (var group in groups)
        {
            var count = group.Key.Name switch
            {
                "groups" => 72,
                "growth" => 6,
                "schools" or "sigmoid" or "saturation" or "banana" => 24,
                _ => throw new InvalidDataException("Unknown model.")
            };
            Row[] Arm(double target)
            {
                var rows = group.Where(r => r.Target == target).OrderBy(r => r.Seed).ToArray();
                if (!rows.Select(r => r.Seed).SequenceEqual(Enumerable.Range(1, smoke ? 1 : count)))
                {
                    throw new InvalidDataException($"Missing or duplicate seed for {group.Key} at {target}.");
                }

                return rows;
            }

            var baseline = Arm(0.8);
            var middle = Arm(0.9);
            yield return Compare(baseline, baseline, middle);
            yield return Compare(middle, baseline, middle);
            yield return Compare(Arm(0.95), baseline, middle);
        }
    }

    private static string Compare(Row[] rows, Row[] baseline, Row[] middle)
    {
        var pairs = rows.Zip(baseline).ToArray();
        var clean = pairs.Where(p => p.First.Clean && p.Second.Clean).ToArray();
        double[] Deltas(Func<Row, double> f) => pairs.Select(p => Math.Log(f(p.First) / f(p.Second))).ToArray();
        double Ratio(Func<Row, double> f) => Math.Exp(Deltas(f).Average());
        double Vs90(Func<Row, double> f) => Math.Exp(rows.Zip(middle).Average(p => Math.Log(f(p.First) / f(p.Second))));
        double CleanRatio(Func<Row, double> f) => clean.Length == 0 ? double.NaN :
            Math.Exp(clean.Average(p => Math.Log(f(p.First) / f(p.Second))));
        double Median(Func<Row, double> f) => Quantile(rows.Select(f).Order().ToArray(), 0.5);

        var bulk = Interval(Deltas(r => r.Bulk / r.Cost), ratio: true);
        var tail = Interval(Deltas(r => r.Tail / r.Cost), ratio: true);
        var cost = Interval(Deltas(r => r.Cost), ratio: true);
        var screen = Interval(pairs.Select(p => (p.First.Clean ? 1.0 : 0.0) - (p.Second.Clean ? 1.0 : 0.0)).ToArray(),
            ratio: false);
        var row = rows[0];
        var passes = rows.Count(r => r.Clean);
        object[] fields =
        [
            row.Name, row.Warm, row.Target, rows.Length, rows.Sum(r => r.Div), rows.Count(r => r.Div > 0),
            rows.Sum(r => r.Depth), rows.Count(r => r.Depth > 0), rows.Count(r => r.Rhat > 1.01),
            rows.Count(r => r.Bfmi < 0.3), rows.Count(r => !r.Enough), passes, rows.Count(r => r.Clean && r.Enough),
            Median(r => r.Rhat), rows.Max(r => r.Rhat), Median(r => r.Bulk), Median(r => r.Tail),
            rows.Average(r => r.Accept), rows.Average(r => r.Step), rows.Average(r => r.WarmEval),
            rows.Average(r => r.DrawEval), Median(r => r.Ms), rows.Average(r => r.Mean0), rows.Average(r => r.Mean1),
            rows.Average(r => r.Second0), rows.Average(r => r.Second1),
            row.Name == "groups" ? rows.Average(r => r.Spread) : "",
            cost.Est, cost.Lo, cost.Hi, Ratio(r => r.Ms), bulk.Est, bulk.Lo, bulk.Hi, tail.Est, tail.Lo, tail.Hi,
            Ratio(r => r.Bulk / r.Ms), Ratio(r => r.Tail / r.Ms),
            Ratio(r => r.Bulk / r.DrawEval), Ratio(r => r.Tail / r.DrawEval), clean.Length,
            CleanRatio(r => r.Bulk / r.Cost), CleanRatio(r => r.Tail / r.Cost),
            pairs.Count(p => p.First.Clean && !p.Second.Clean), pairs.Count(p => !p.First.Clean && p.Second.Clean),
            screen.Est, screen.Lo, screen.Hi, passes > 0 ? rows.Sum(r => r.Cost) / passes : double.NaN,
            Vs90(r => r.Bulk / r.Cost), Vs90(r => r.Tail / r.Cost), Vs90(r => r.Cost),
            rows.Sum(r => r.WarmDiv), rows.Sum(r => r.WarmHits)
        ];
        return string.Join(",", fields.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)));
    }

    internal static Row Parse(string[] a, int maxSeed = 72)
    {
        double F(int i) => double.Parse(a[i], CultureInfo.InvariantCulture);
        int I(int i) => int.Parse(a[i], CultureInfo.InvariantCulture);
        if (a.Length != 25 || I(6) != Experiment.FinalWindow || I(2) is not (500 or 1000) || I(5) is < 0 or > 2 ||
            I(4) < 1 || I(4) > maxSeed || Experiment.Target(I(4), I(5)) != F(3))
        {
            throw new InvalidDataException("Unexpected warm-up schedule, seed or target order.");
        }

        var row = new Row(a[0], I(2), F(3), I(4), F(7), F(8), F(9), I(10), I(11), I(12), I(13),
            F(14), F(15), F(16), F(17), F(18), F(19), F(20), F(21), F(22), F(23), a[0] == "groups" ? F(24) : 0);
        if (!double.IsFinite(row.Bulk + row.Tail + row.Rhat + row.Bfmi + row.Ms + row.Cost + row.Accept + row.Step) ||
            row.Div < 0 || row.Depth < 0 || row.Accept is < 0 or > 1 || row.Step <= 0 ||
            row.Bulk <= 0 || row.Tail <= 0 || row.Ms <= 0 || row.WarmEval <= 0 || row.DrawEval <= 0)
        {
            throw new InvalidDataException("Invalid diagnostic or cost.");
        }

        return row;
    }

    private static double Quantile(double[] sorted, double probability)
    {
        var p = probability * (sorted.Length - 1);
        var i = (int)p;
        return sorted[i] + (p - i) * (sorted[Math.Min(i + 1, sorted.Length - 1)] - sorted[i]);
    }

    // Resample whole matched seeds. Ratios use log differences and the pass rate uses differences in indicators.
    private static (double Est, double Lo, double Hi) Interval(double[] differences, bool ratio)
    {
        double Transform(double x) => ratio ? Math.Exp(x) : x;
        var rng = new Random(2427);
        var estimates = new double[10000];
        for (var b = 0; b < estimates.Length; b++)
        {
            double sum = 0;
            for (var j = 0; j < differences.Length; j++)
            {
#pragma warning disable CA5394 // The published bootstrap intervals use a reproducible sample of seed indices.
                sum += differences[rng.Next(differences.Length)];
#pragma warning restore CA5394
            }

            estimates[b] = Transform(sum / differences.Length);
        }

        Array.Sort(estimates);
        return (Transform(differences.Average()), Quantile(estimates, 0.025), Quantile(estimates, 0.975));
    }

    internal sealed record Row(string Name, int Warm, double Target, int Seed, double Ms,
        double WarmEval, double DrawEval, int WarmDiv, int WarmHits, int Div, int Depth, double Accept, double Step,
        double Bfmi, double Rhat, double Bulk, double Tail, double Mean0, double Mean1, double Second0, double Second1, double Spread)
    {
        internal double Cost => WarmEval + DrawEval;
        internal bool Clean => Div == 0 && Depth == 0 && Rhat <= 1.01 && Bfmi >= 0.3;
        internal bool Enough => Math.Min(Bulk, Tail) >= 400;
    }
}
