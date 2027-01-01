// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Distributions;

namespace LogDensityStudy;

/// <summary>What the report reads from one line of the file of fits. A fit passes by the rule of version 0.27.</summary>
internal sealed record Fit(Group Group, string Case, string Variant, int Dataset, bool Passed, bool Warned, double ShareWrong)
{
    /// <summary>Whether more than 1 value in 20 is outside a tolerance. False if the exact answers are not known.</summary>
    internal bool IsWrong => ShareWrong > 0.05;
}

/// <summary>The counts that the rule of the protocol uses, among the fits that pass by the rule of version 0.27.</summary>
internal sealed record Decision(int Hard, int HardWarned, int Sound, int SoundWarned, int Wrong, int WrongWarned, int Accurate, int AccurateWarned,
    double ChanceOfAsMany)
{
    internal double LeastHard => HardWarned == 0 ? 0 : new BetaDistribution(HardWarned, Hard - HardWarned + 1).Quantile(0.05);

    internal double MostSound => SoundWarned == Sound ? 1 : new BetaDistribution(SoundWarned + 1, Sound - SoundWarned).Quantile(0.95);

    internal bool FindsHardFits => LeastHard >= 0.05;

    internal bool FindsWrongFits => Wrong >= 10 && 2 * WrongWarned > Wrong && ChanceOfAsMany <= 0.05;

    internal bool RaisesFewFalseAlarms => MostSound <= 0.02;

    internal bool AddTheCheck => (FindsHardFits || FindsWrongFits) && RaisesFewFalseAlarms;

    internal static Decision From(IEnumerable<Fit> fits)
    {
        var passed = fits.Where(f => f.Passed).ToArray();
        Fit[] hard = [.. passed.Where(f => f.Group == Group.Hard)], sound = [.. passed.Where(f => f.Group == Group.Sound)];

        // Only a variant with wrong fits and accurate ones can show whether the warning tells them apart.
        var built = passed.Where(f => f.Group == Group.Built).ToArray();
        Fit[] wrong = [.. built.Where(f => f.IsWrong)];
        Fit[] accurate = [.. built.Where(f => !f.IsWrong && wrong.Any(w => (w.Case, w.Variant) == (f.Case, f.Variant)))];
        return new(hard.Length, hard.Count(f => f.Warned), sound.Length, sound.Count(f => f.Warned), wrong.Length, wrong.Count(f => f.Warned),
            accurate.Length, accurate.Count(f => f.Warned), Chance([.. wrong, .. accurate]));
    }

    // The chance of at least this many warnings on wrong fits if each variant spread its warnings over its passing fits at random. This is
    // the exact one-sided test of Mantel and Haenszel for several two-by-two tables.
    private static double Chance(Fit[] fits)
    {
        double[] chances = [1];
        foreach (var variant in fits.GroupBy(f => (f.Case, f.Variant)))
        {
            int all = variant.Count(), wrong = variant.Count(f => f.IsWrong), warned = variant.Count(f => f.Warned);
            var next = new double[chances.Length + wrong];
            for (var both = Math.Max(0, warned - (all - wrong)); both <= Math.Min(wrong, warned); both++)
            {
                var chance = Choose(wrong, both) * Choose(all - wrong, warned - both) / Choose(all, warned);
                for (var i = 0; i < chances.Length; i++)
                {
                    next[i + both] += chances[i] * chance;
                }
            }

            chances = next;
        }

        return Math.Min(1, chances.Skip(fits.Count(f => f.IsWrong && f.Warned)).Sum());
    }

    private static double Choose(int of, int count) => Enumerable.Range(1, count).Aggregate(1.0, (product, i) => product * (of - count + i) / i);
}

/// <summary>Turns the file of fits into the tables of the README and applies the rule of the protocol.</summary>
internal static class Report
{
    internal static Fit[] Read(string[] lines)
    {
        var names = lines[0].Split(',');
        return [.. lines.Skip(1).Select(line =>
        {
            var row = names.Zip(line.Split(',')).ToDictionary(pair => pair.First, pair => pair.Second);
            return new Fit(Enum.Parse<Group>(row["group"]), row["case"], row["variant"], int.Parse(row["dataset"], CultureInfo.InvariantCulture),
                row["passedBy027"] == "1", row["logDensityFindings"].Length > 0, double.Parse(row["shareWrong"], CultureInfo.InvariantCulture));
        })];
    }

    /// <summary>Whether the fits are the planned ones, each of them once.</summary>
    internal static bool IsPlanned(IReadOnlyCollection<Fit> fits)
    {
        var planned = Fits.Plan(Fits.First, Fits.Count).Select(job => (job.Case.Group, job.Case.Case, job.Case.Variant.Name, job.Dataset)).ToHashSet();
        return fits.Count == planned.Count && planned.SetEquals(fits.Select(f => (f.Group, f.Case, f.Variant, f.Dataset)));
    }

    internal static void Write(Fit[] fits, TextWriter output)
    {
        foreach (var group in fits.GroupBy(f => f.Group))
        {
            var exact = group.Any(f => !double.IsNaN(f.ShareWrong));
            output.WriteLine($"\n| {group.Key}: case | Variant | Fits | Log density warns | Passed by the 0.27 rule | Passed, and the log density warns |"
                + (exact ? " Passed with wrong values | Wrong, and the log density warns |" : ""));
            output.WriteLine("| --- | --- | ---: | ---: | ---: | ---: |" + (exact ? " ---: | ---: |" : ""));
            foreach (var g in group.GroupBy(f => (f.Case, f.Variant)))
            {
                output.WriteLine($"| {g.Key.Case} | {g.Key.Variant} | {Counts([.. g], exact)}");
            }

            output.WriteLine($"| Total | | {Counts([.. group], exact)}");
        }

        var d = Decision.From(fits);
        output.WriteLine("\nAmong the fits that pass by the rule of version 0.27, the log density warns on:");
        output.WriteLine(FormattableString.Invariant($"- {d.HardWarned} of {d.Hard} hard fits. The lower 95% limit is {100 * d.LeastHard:F2}%."));
        output.WriteLine($"- {d.WrongWarned} of {d.Wrong} built fits with wrong values, and {d.AccurateWarned} of {d.Accurate} accurate fits of the same variants. "
            + FormattableString.Invariant($"The chance of as many by luck is {d.ChanceOfAsMany:G3}."));
        output.WriteLine(FormattableString.Invariant($"- {d.SoundWarned} of {d.Sound} sound fits. The upper 95% limit is {100 * d.MostSound:F2}%."));
        output.WriteLine(!IsPlanned(fits) ? "\nExploratory. These are not the planned fits, each of them once, so the rule does not apply."
            : d.AddTheCheck ? "\nThe rule says to check the log density by default." : "\nThe rule says to keep the present check.");
    }

    private static string Counts(Fit[] fits, bool exact)
    {
        var passed = fits.Where(f => f.Passed).ToArray();
        return $"{fits.Length} | {fits.Count(f => f.Warned)} | {passed.Length} | {passed.Count(f => f.Warned)} |"
            + (exact ? $" {passed.Count(f => f.IsWrong)} | {passed.Count(f => f.IsWrong && f.Warned)} |" : "");
    }
}
