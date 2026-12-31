// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Distributions;

namespace LogDensityStudy;

/// <summary>Turns the file of fits into the tables of the README and applies the rule of the protocol.</summary>
internal static class Report
{
    private sealed record Fit(Group Group, string Case, string Variant, bool Passed, string LogDensity, double ShareWrong)
    {
        internal bool OnlyLogDensity => Passed && LogDensity.Length > 0;

        // More than 1 value in 20 is outside a tolerance.
        internal bool IsWrong => ShareWrong > 0.05;
    }

    internal static void Write(string[] lines, TextWriter output)
    {
        var names = lines[0].Split(',');
        Fit[] fits = [.. lines.Skip(1).Select(line =>
        {
            var row = names.Zip(line.Split(',')).ToDictionary(pair => pair.First, pair => pair.Second);
            return new Fit(Enum.Parse<Group>(row["group"]), row["case"], row["variant"], row["passed"] == "1", row["logDensityFindings"],
                double.Parse(row["shareWrong"], CultureInfo.InvariantCulture));
        })];

        foreach (var group in fits.GroupBy(f => f.Group))
        {
            output.WriteLine($"\n| {group.Key}: case | Variant | Fits | Passed today | Log density warns | Only the log density warns | Passed today with wrong values |");
            output.WriteLine("| --- | --- | ---: | ---: | ---: | ---: | ---: |");
            foreach (var g in group.GroupBy(f => (f.Case, f.Variant)))
            {
                output.WriteLine($"| {g.Key.Case} | {g.Key.Variant} | {Counts(g)} |");
            }

            output.WriteLine($"| Total | | {Counts(group)} |");
        }

        Fit[] hard = [.. fits.Where(f => f.Group == Group.Hard && f.Passed)];
        Fit[] sound = [.. fits.Where(f => f.Group == Group.Sound && f.Passed)];
        Fit[] missed = [.. fits.Where(f => f.Group == Group.Built && f.Passed && f.IsWrong)];
        int found = hard.Count(f => f.OnlyLogDensity), alarms = sound.Count(f => f.OnlyLogDensity), caught = missed.Count(f => f.OnlyLogDensity);
        var (least, most) = (Lower(found, hard.Length), Upper(alarms, sound.Length));
        var finds = least >= 0.05 || (missed.Length >= 10 && 2 * caught > missed.Length);
        var cheap = most <= 0.02;
        output.WriteLine(FormattableString.Invariant($"\nHard fits that pass today: {hard.Length}. Only the log density warns: {found}. Lower 95% limit: {least:P2}."));
        output.WriteLine($"Built fits that pass today with wrong values: {missed.Length}. The log density warns: {caught}.");
        output.WriteLine(FormattableString.Invariant($"Sound fits that pass today: {sound.Length}. Only the log density warns: {alarms}. Upper 95% limit: {most:P2}."));
        output.WriteLine($"Finds trouble: {finds}. Few false alarms: {cheap}. Rule: {(finds && cheap ? "check the log density" : "keep the present check")}.");
    }

    private static string Counts(IEnumerable<Fit> fits)
    {
        var all = fits.ToArray();
        var wrong = all.All(f => double.IsNaN(f.ShareWrong)) ? "" : $"{all.Count(f => f.Passed && f.IsWrong)}";
        return $"{all.Length} | {all.Count(f => f.Passed)} | {all.Count(f => f.LogDensity.Length > 0)} | {all.Count(f => f.OnlyLogDensity)} | {wrong}";
    }

    // One-sided exact binomial limits (Clopper and Pearson).
    private static double Lower(int count, int of) => count == 0 ? 0 : new BetaDistribution(count, of - count + 1).Quantile(0.05);

    private static double Upper(int count, int of) => count == of ? 1 : new BetaDistribution(count + 1, of - count).Quantile(0.95);
}
