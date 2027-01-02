// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;

namespace DiagnosisTrial;

/// <summary>Runs the repair loop on fits with a known fault, and on hierarchies in both forms.</summary>
internal static class Loop
{
    internal const string Header = "case,seed,first,warnings,outcome,attempts,changes,lastWarnings,forms,relativeWork,ess,"
        + "compared,far,worst,reference,order,firstOrder,single,singleOrder";

    // The faults of this page, with the model that has the fault. Most need a change of the model.
    internal static string[] Faults(int first, int count) => Trial.Run(
        from c in (Case[])[.. Case.All, .. Unseen.All, .. Published.All]
        from seed in Enumerable.Range(first, count)
        select (c.Name, Variant: c.Variants.Single(v => v.Name == "original"), seed),
        j => Measure(j.Name, j.seed, _ => j.Variant.Build(j.seed), j.Variant.Options(new NutsOptions((ulong)(1000 + j.seed)))));

    // Hierarchies and slopes, in both forms. The other form repairs most of those that fail.
    internal static string[] Forms(int first, int count) => Trial.Run(
        (from data in (string[])["normal", "student", "successes", "unequal"]
         from groups in (int[])[8, 30]
         from rows in data == "unequal" ? (int[])[0] : [1, 4, 16, 64, 256]
         from seed in Enumerable.Range(first, count)
         from form in Enum.GetValues<ParameterCoordinates>()
         select (Name: $"{data}-{groups}-{rows}-{form}", seed, Build: (Func<ParameterCoordinates?, Model>)(other => Hierarchies.Declare(data, groups, rows, seed, other ?? form))))
        .Concat(
            from data in (string[])["independent", "correlated", "yes or no"]
            from slopes in (int[])[5, 50]
            from rows in (int[])[16, 256, 1024]
            from seed in Enumerable.Range(first, count)
            from form in Enum.GetValues<ParameterCoordinates>()
            select (Name: $"{data}-{slopes}-{rows}-{form}", seed, Build: (Func<ParameterCoordinates?, Model>)(other => Slopes.Declare(data, slopes, rows, seed, other ?? form)))),
        j => Measure(j.Name, j.seed, j.Build, new NutsOptions((ulong)(1000 + j.seed))));

    // Two faults in one model. "crossed" has two groupings that need opposite forms, and each starts in the wrong one. The
    // others add a separate peak to a hierarchy in its slower form, so a refit can pass if all its chains find one peak.
    internal static string[] Mixed(string[] names, int first, int count) => Trial.Run(
        from name in names
        from seed in Enumerable.Range(first, count)
        select (name, seed),
        j => Measure(j.name, j.seed, form => j.name.StartsWith("crossed", StringComparison.Ordinal) ? Crossed(j.seed, j.name == "crossed-effects")
            : Peaks(j.seed, form ?? ParameterCoordinates.Values, j.name == "groups-and-sign", j.name == "groups-and-near-peaks" ? 1.3 : 2.5, j.name == "groups-and-near-peaks" ? 20 : 60), new NutsOptions((ulong)(1000 + j.seed))));

    private static Model Crossed(int seed, bool contrasts)
    {
        const int People = 30, Items = 8, Rows = 600;
        var r = new Philox((ulong)(40_000_000 + seed));
        double Next() => NormalDistribution.Standard.Sample(r);
        double[] people = [.. Enumerable.Range(0, People).Select(_ => 2 * Next())], items = [.. Enumerable.Range(0, Items).Select(_ => 0.05 * Next())];
        int[] person = [.. Enumerable.Range(0, Rows).Select(i => i % People)], item = [.. Enumerable.Range(0, Rows).Select(i => i / 5 % Items)];
        double[] y = [.. person.Zip(item, (p, i) => 1 + people[p] + items[i] + Next())];
        var m = new Model();
        var mean = m.Parameter("mean", new Normal(0, 5));
        var between = m.Parameter("between", new HalfNormal(2));
        var spread = m.Parameter("spread", new HalfNormal(1));
        var person1 = m.Parameter("person", new Normal(mean, between), new Dimension("person", People), ParameterCoordinates.Standardized);
        var item1 = contrasts ? m.ZeroSumEffects("item", spread, new Dimension("item", Items), ZeroSumCoordinates.EffectScale)
            : m.Parameter("item", new Normal(0, spread), new Dimension("item", Items));
        m.Observe("y", new Normal(person1[person] + item1[item], 1), y);
        return m;
    }

    private static Model Peaks(int seed, ParameterCoordinates form, bool sign, double distance, int rows)
    {
        var r = new Philox((ulong)(41_000_000 + seed));
        double Next() => NormalDistribution.Standard.Sample(r);
        double[] groups = [.. Enumerable.Range(0, 8).Select(_ => 0.5 + Next() + (4 * Next()))];
        var m = new Model();
        var mu = m.Parameter("mu", new Normal(0, 2));
        var tau = m.Parameter("tau", new HalfNormal(2));
        m.Observe("groups", new Normal(m.Parameter("theta", new Normal(mu, tau), new Dimension("group", 8), form), 4), groups);
        if (sign)
        {
            double[] x = [.. Enumerable.Range(0, 40).Select(_ => Next())], y = [.. x.Select(value => (4 * value) + Next())];
            m.Observe("y", new Normal(m.Parameter("a", new Normal(0, 2)) * m.Parameter("b", new Normal(0, 2)) * Expr.Constant(x), 1), y);
        }
        else
        {
            double[] y = [.. Enumerable.Range(0, rows).Select(i => (i % 2 == 0 ? -distance : distance) + Next())];
            var (low, high) = (m.Parameter("m1", new Normal(0, 5)), m.Parameter("m2", new Normal(0, 5)));
            m.ObserveLogLikelihoods("y", Functions.LogAddExp(Math.Log(0.5) + new Normal(low, 1).LogDensities(y), Math.Log(0.5) + new Normal(high, 1).LogDensities(y)), LikelihoodKind.Density, y);
        }

        return m;
    }

    private static string Measure(string name, int seed, Func<ParameterCoordinates?, Model> build, NutsOptions options)
    {
        options = options with { MaxDegreeOfParallelism = 1 };
        var result = build(null).SampleWithRepairs(options);
        var (initial, kept) = (result.Attempts[0], result.Kept);
        var work = result.Attempts.Skip(1).Sum(a => (double)a.LeapfrogSteps) / initial.LeapfrogSteps;
        var changes = string.Join('>', result.Attempts.Skip(1).Select(a => a.Change == RepairChange.Coordinates
            ? string.Join('+', a.Coordinates.Where(c => result.Attempts[a.Parent!.Value].Coordinates[c.Key] != c.Value).Select(c => $"{c.Key}:{Letter(c.Value)}"))
            : a.Change.ToString()));
        return FormattableString.Invariant($"{name},{seed},{(initial.Passed ? 1 : 0)},{string.Join('+', initial.Warnings)},{result.Outcome},{result.Attempts.Count},")
            + FormattableString.Invariant($"{changes},{string.Join('+', kept.Warnings)},{string.Join('+', kept.Coordinates.Select(c => $"{c.Key}:{Letter(c.Value)}"))},")
            + FormattableString.Invariant($"{work:F2},{kept.LowestEffectiveSampleSize:F0},")
            + (result.Attempts.Count > 1 && kept.Passed ? Compare(result, build, kept) : ",,,")
            + (name.StartsWith("groups-", StringComparison.Ordinal) ? $",{Order(result.Fit)},{Order(build(null).Sample(options))},{Single(build(ParameterCoordinates.Standardized).Sample(options))}" : ",,,,");
    }

    // One ordinary fit of the same data in the form that suits them. It shows how often chains miss a peak without any loop.
    private static string Single(Posterior fit) => $"{(fit.CheckSampling().Passed ? 1 : 0)},{Order(fit)}";

    // The share of draws on one of two peaks. Swapping the peaks leaves the model as it was, so the share must be a half.
    private static string Order(Posterior fit)
    {
        var first = fit[fit.Variables.Any(v => v.Name == "m1") ? "m1" : "b"].Draws().ToArray();
        var second = fit.Variables.Any(v => v.Name == "m1") ? fit["m2"].Draws().ToArray() : new double[first.Length];
        return first.Zip(second, (a, b) => a < b ? 1.0 : 0).Average().ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static char Letter(ParameterCoordinates form) => form == ParameterCoordinates.Values ? 'V' : 'S';

    // Compares a repaired fit with a longer one that has another seed. Where a case can declare the final form itself, that fit
    // needs no conversion. If it fails its checks, the longer fit gets repairs too. Each difference is divided by its Monte
    // Carlo standard error.
    private static string Compare(RepairedFit result, Func<ParameterCoordinates?, Model> build, RepairAttempt kept)
    {
        var options = kept.Options with { Seed = kept.Options.Seed + 50_000, Draws = 4 * Math.Max(kept.Options.Draws, 1000) };
        var model = build(kept.Coordinates.Count == 1 ? kept.Coordinates.Values.Single() : null);
        var reference = model.Sample(options);
        if (!reference.CheckSampling().Passed)
        {
            reference = model.SampleWithRepairs(options).Fit;
        }

        double[] differences = [.. result.Fit.Quantities.Join(reference.Quantities, q => q.Name, q => q.Name, (a, b) => (First: a, Second: b)).SelectMany(pair =>
        {
            var (first, second) = (pair.First.Summary(), pair.Second.Summary());
            return (double[])[(first.Mean - second.Mean) / Math.Sqrt(Square(first.MonteCarloStandardError) + Square(second.MonteCarloStandardError)),
                Gap(pair.First.QuantilePrecision(0.05), pair.Second.QuantilePrecision(0.05)), Gap(pair.First.QuantilePrecision(0.95), pair.Second.QuantilePrecision(0.95))];
        }).Where(double.IsFinite).Select(Math.Abs)];
        return FormattableString.Invariant($"{differences.Length},{differences.Count(d => d > 3)},{differences.DefaultIfEmpty(0).Max():F1},{(reference.CheckSampling().Passed ? 1 : 0)}");

        static double Square(double value) => value * value;
        static double Gap(MonteCarloPrecision first, MonteCarloPrecision second) =>
            (first.Estimate - second.Estimate) / Math.Sqrt(Square(first.MonteCarloStandardError) + Square(second.MonteCarloStandardError));
    }
}
