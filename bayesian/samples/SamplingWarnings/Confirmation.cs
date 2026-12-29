// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Warnings;

// These cases are independent of both the original study and the lookup calibration.
internal static class Confirmation
{
    internal const int FixedSize = 3;

    internal static IEnumerable<Trial> Plan(bool development)
    {
        var seed = development ? 74000000 : 75000000;
        var assignment = new Philox((ulong)seed);
        var count = development ? 2 : Design.SafetySeeds;
        foreach (var name in Design.Faults)
        {
            for (var i = 0; i < count; i++)
            {
                var control = new Trial("control", name, ++seed, 4, 1000, Size: FixedSize);
                yield return control;
                yield return control with { Group = "safety", Affected = assignment.NextDouble() < 0.5 ? 1 : 4 };
            }
        }

        foreach (var model in Design.Models)
        {
            for (var i = 0; i < (development ? 1 : 64); i++)
            {
                seed++;
                foreach (var draws in new[] { 1000, 2000, 4000 })
                {
                    yield return new("benefit", model, seed, 4, draws, Design.Width(model), Warmup: 500);
                }
            }
        }

        for (var i = 0; i < count; i++)
        {
            var model = Design.Models[(int)(assignment.NextDouble() * Design.Models.Length)];
            var control = new Trial("matched", model, ++seed, 4, 1000, Design.Width(model), Warmup: 500);
            yield return control;
            yield return control with { Group = "short", Warmup = 10 };
        }
    }

    // Use the unrounded signed errors, including the exact difference in tail counts.
    internal static Fit Score(Fit fit)
    {
        var values = Array.ConvertAll(fit.Values, q => q with
        {
            Mean = Estimate.Score(q.Mean.Value, q.Mean.Signed, 0.05),
            Q95 = Estimate.Score(q.Q95.Value, q.Q95.Signed, 0.15),
            Probability = Estimate.Score(q.Probability.Value, q.Probability.Signed, 0.01)
        });
        return fit with { Values = values };
    }

    internal static bool Qualifies(int baseline, int alternative, int losses, int unknown) =>
        alternative < baseline && losses == 0 && unknown == 0;

    internal static void Compare(Fit[] fits, IReadOnlyDictionary<Cell, double> limits, TextWriter output)
    {
        var controls = fits.Where(f => f.Trial is { Group: "benefit", Draws: 1000 } && f.Accurate).ToArray();
        var baseline = controls.Count(f => f.Warning);
        output.WriteLine("rule,accurate,baseline,blocked,removed,added,faultLosses,shortLosses,controlLosses,totalLosses,gains,unknown,qualifies");
        foreach (var rule in Enum.GetValues<Rule>())
        {
            bool? Blocks(Fit f) => f.Blocks(rule, limits);
            var blocked = controls.Count(f => Blocks(f) == true);
            var removed = controls.Count(f => f.Warning && Blocks(f) == false);
            var added = controls.Count(f => !f.Warning && Blocks(f) == true);
            var losses = fits.Where(f => f.Miss && f.Warning && Blocks(f) == false).ToArray();
            var faults = losses.Count(f => f.Trial.Group == "safety");
            var shorts = losses.Count(f => f.Trial.Group == "short");
            var gains = fits.Count(f => f.Miss && !f.Warning && Blocks(f) == true);
            var unknown = fits.Count(f => f.Unavailable || (!f.Miss && !f.Accurate) || Blocks(f) is null);
            output.WriteLine(string.Join(",", rule, controls.Length, baseline, blocked, removed, added, faults, shorts,
                losses.Length - faults - shorts, losses.Length, gains, unknown, Qualifies(baseline, blocked, losses.Length, unknown)));
        }
    }
}
