// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.Bayesian.Warnings;

internal sealed record Cost(int? FirstPass, bool Reversed, bool Error)
{
    internal static Cost Check(Fit second, Fit fourth) => !second.Warning
        ? new(2000, fourth.Warning, second.Miss)
        : !fourth.Warning ? new(4000, false, fourth.Miss) : new(null, false, false);
}

// Regenerate small, reviewable tables from the unrounded records. Each table has a single unit of analysis.
internal static class Report
{
    // The archive uses a comma to separate fields and a decimal point within each number.
    private static string Csv(params object?[] fields) =>
        string.Join(",", fields.Select(field => FormattableString.Invariant($"{field}")));

    internal static void Write(IEnumerable<Fit> rows, IEnumerable<string> table, string directory, bool confirm = false)
    {
        var limits = new Dictionary<Cell, double>();
        foreach (var line in table.Skip(1))
        {
            var a = line.Split(',');
            int I(int i) => int.Parse(a[i], CultureInfo.InvariantCulture);
            limits.Add(new(I(0), I(1), I(2)), double.Parse(a[6], CultureInfo.InvariantCulture));
        }

        Directory.CreateDirectory(directory);
        var fits = rows.ToArray();
        if (confirm)
        {
            using var decisions = Open("decision");
            Confirmation.Compare(fits, limits, decisions);
        }

        using var cells = Open("cells");
        using var bands = Open("bands");
        const string Findings = "n,unknown,failed,rhat,bulk,tail,rhatBulk,rhatTail,bulkTail,allThree,divergence,depth,energy," +
            "warning,only,meanMiss,q95Miss,tailMiss,miss,missOnly,missPass,accurate,accurateWarn,accurateOnly";
        cells.WriteLine("group,name,chains,draws,width,rho,factor,size,affected,warmup,unit," + Findings +
            ",finiteEss,meanEss,bulkEss,tailEss,medianRHat,projection,lowerMiss");
        bands.WriteLine("group,band,unit," + Findings + ",meanAbsolute,q95Absolute,tailAbsolute");
        foreach (var cell in fits.GroupBy(f => f.Trial with { Seed = 0 }))
        {
            var t = cell.Key;
            var values = cell.SelectMany(f => f.Values).ToArray();
            var key = Csv(t.Group, t.Name, t.Chains, t.Draws, t.Width, t.Rho, t.Factor, t.Size, t.Affected, t.Warmup);
            var p = (double)values.Count(q => q.Warning) / values.Length;
            var projection = 1 - Math.Pow(1 - p, t.Width);
            var finite = values.Select(q => q.RHat).Where(double.IsFinite).Order().ToArray();
            var median = finite.Length == 0 ? double.NaN : Design.Quantile(finite, 0.5);
            var ess = Csv(cell.First().FiniteMeanEss, Average(q => q.MeanEss), Average(q => q.Bulk), Average(q => q.Tail));
            cells.WriteLine(Csv(key, "fit", Counts(cell), ess, median, projection, cell.Count(f => f.Nuts?.LowerMiss == true)));
            cells.WriteLine(Csv(key, "quantity", Counts(Quantities(cell)), ess, median, "", ""));

            double Average(Func<Quantity, double> get) => values.Select(get).Where(double.IsFinite).DefaultIfEmpty(double.NaN).Average();
        }

        foreach (var group in fits.GroupBy(f => f.Trial.Group))
        {
            foreach (var band in group.GroupBy(f => Decision.Band(f.Maximum)))
            {
                bands.WriteLine($"{group.Key},{band.Key},fit,{Counts(band)},{Errors(band)}");
            }

            foreach (var band in Quantities(group).GroupBy(f => Decision.Band(f.Maximum)))
            {
                bands.WriteLine($"{group.Key},{band.Key},quantity,{Counts(band)},{Errors(band)}");
            }
        }

        using var policies = Open("policies");
        using var safety = Open("safety");
        Policies(fits, limits, policies, safety);
        using var cost = Open("cost");
        Costs(fits, cost);
        using var coordinates = Open("coordinates");
        coordinates.WriteLine("group,name,warmup,quantity," + Findings);
        foreach (var group in fits.Where(f => f.Trial.Nuts).GroupBy(f => (f.Trial.Group, f.Trial.Name, f.Trial.Warmup)))
        {
            var (part, model, warmup) = group.Key;
            foreach (var axis in Quantities(group).GroupBy(f => f.Values[0].Name))
            {
                coordinates.WriteLine($"{part},{model},{warmup},{axis.Key},{Counts(axis)}");
            }
        }

        StreamWriter Open(string name) => new(Path.Combine(directory, name + ".csv"));
    }

    private static IEnumerable<Fit> Quantities(IEnumerable<Fit> fits)
    {
        foreach (var fit in fits)
        {
            var trial = fit.Trial with { Width = 1, Warmup = -1 };
            foreach (var q in fit.Values)
            {
                yield return new Fit(trial, [q]);
            }
        }
    }

    private static string Errors(IEnumerable<Fit> band)
    {
        // At fit level average the worst absolute error on each measure, even on warned fits.
        double Average(Func<Quantity, double> get) => band.Where(f => f.Complete)
            .Select(f => f.Values.Max(get)).Where(double.IsFinite).DefaultIfEmpty(double.NaN).Average();
        return Csv(Average(q => q.Mean.Absolute), Average(q => q.Q95.Absolute), Average(q => q.Probability.Absolute));
    }

    private static string Counts(IEnumerable<Fit> source)
    {
        var fits = source.ToArray();
        int N(Func<Fit, bool> test) => fits.Count(test);
        return Csv(fits.Length, N(f => !f.Accurate && !f.Miss), N(f => f.Failure is not null),
            N(f => f.RHatWarning), N(f => f.BulkWarning), N(f => f.TailWarning),
            N(f => f.RHatWarning && f.BulkWarning), N(f => f.RHatWarning && f.TailWarning),
            N(f => f.BulkWarning && f.TailWarning), N(f => f.RHatWarning && f.BulkWarning && f.TailWarning),
            N(f => f.Nuts?.Divergences > 0), N(f => f.Nuts?.Depth > 0), N(f => f.Nuts?.Energy.Any(e => !(e >= 0.3)) == true),
            N(f => f.Warning), N(f => f.Only), N(f => f.Values.Any(q => q.MeanMiss)), N(f => f.Values.Any(q => q.QuantileMiss)),
            N(f => f.Values.Any(q => q.TailMiss)), N(f => f.Miss), N(f => f.Only && f.Miss), N(f => !f.Warning && f.Miss),
            N(f => f.Accurate), N(f => f.Accurate && f.Warning), N(f => f.Accurate && f.Only));
    }

    private static void Policies(Fit[] fits, Dictionary<Cell, double> limits, TextWriter policies, TextWriter safety)
    {
        policies.WriteLine("group,rule,n,unsupported,blocked,notes,noteOnlyMiss,miss,missPass,accurate,baseline,newBlocked," +
            "removed,added,pairedSe,benefit");
        safety.WriteLine("rule,family,errors,baselinePass,losses,gains,unsupported,upper,safe");
        var primary = fits.Where(f => f.Trial.Group is "safety" or "short")
            .GroupBy(f => f.Trial.Nuts ? "warmup" : f.Trial.Name).ToArray();
        foreach (var rule in Enum.GetValues<Rule>())
        {
            bool? Blocks(Fit f) => f.Blocks(rule, limits);
            foreach (var group in fits.GroupBy(f => (f.Trial.Group, f.Trial.Draws)))
            {
                var name = $"{group.Key.Group}-{group.Key.Draws}";
                var supported = group.Where(f => Blocks(f).HasValue).ToArray();
                var accurate = supported.Where(f => f.Accurate).ToArray();
                var n = accurate.Length;
                var baseline = accurate.Count(f => f.Warning);
                var blocked = accurate.Count(f => Blocks(f) == true);
                var removed = accurate.Count(f => f.Warning && Blocks(f) == false);
                var added = accurate.Count(f => !f.Warning && Blocks(f) == true);
                // Standard error of the paired difference in proportions for independent control fits.
                var delta = (double)(removed - added) / n;
                var se = n < 2 ? double.NaN : Math.Sqrt(((double)(removed + added) / n - delta * delta) / (n - 1));
                policies.WriteLine(Csv(name, rule, group.Count(), group.Count() - supported.Length,
                    supported.Count(f => Blocks(f) == true), supported.Count(f => rule == Rule.Advisory && f.Note),
                    supported.Count(f => rule == Rule.Advisory && f.Miss && f.Note && Blocks(f) == false),
                    supported.Count(f => f.Miss), supported.Count(f => f.Miss && Blocks(f) == false),
                    n, baseline, blocked, removed, added, se, Decision.Benefit(baseline, blocked)));
            }

            foreach (var family in primary)
            {
                var errors = family.Where(f => f.Miss).ToArray();
                var losses = errors.Count(f => f.Warning && Blocks(f) == false);
                var gains = errors.Count(f => !f.Warning && Blocks(f) == true);
                var unknown = family.Count(f => Blocks(f) is null);
                var upper = Decision.Upper(losses, errors.Length);
                safety.WriteLine(Csv(rule, family.Key, errors.Length, errors.Count(f => !f.Warning),
                    losses, gains, unknown, upper, unknown == 0 && upper <= 0.01));
            }
        }
    }

    private static void Costs(Fit[] fits, TextWriter output)
    {
        output.WriteLine("group,subset,n,first2000,first4000,unresolved,reversed,errorAtPass,extraToPass");
        foreach (var group in fits.Where(f => f.Trial.Group is "scalar" or "benefit").GroupBy(f => f.Trial.Group))
        {
            foreach (var only in new[] { false, true })
            {
                var costs = new List<Cost>();
                foreach (var path in group.GroupBy(f => f.Trial.Seed))
                {
                    var first = path.Single(f => f.Trial.Draws == 1000);
                    if (first.Accurate && (only ? first.Only : first.Warning))
                    {
                        costs.Add(Cost.Check(path.Single(f => f.Trial.Draws == 2000), path.Single(f => f.Trial.Draws == 4000)));
                    }
                }

                var extra = costs.Where(c => c.FirstPass.HasValue).Select(c => (double)c.FirstPass!.Value - 1000);
                output.WriteLine(Csv(group.Key, only ? "only" : "any", costs.Count,
                    costs.Count(c => c.FirstPass == 2000), costs.Count(c => c.FirstPass == 4000),
                    costs.Count(c => c.FirstPass is null), costs.Count(c => c.Reversed), costs.Count(c => c.Error),
                    extra.DefaultIfEmpty(double.NaN).Average()));
            }
        }
    }
}
