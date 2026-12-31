// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.Statistics.Bayesian.CalibrationFixture;

namespace Axiotypic.Statistics.Bayesian;

// See CalibrationFixture for the rank test. Draw data from the definition, independently of CategoricalRow.
internal static class CategoricalCalibrationFixture
{
    internal static readonly string[] Quantities = ["school", "clinic", "school minus clinic"];

    internal static (int[] Ranks, int Divergences) Rank(Settings settings, uint seed, int index, bool swapped,
        CancellationToken token)
    {
        const int Draws = 19;
        var rng = new Philox(((UInt128)33 << 64) | seed, (uint)index);
        var (a, b) = (NextNormal(rng), NextNormal(rng));
        var x = new double[24];
        var answers = new string[x.Length];
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = (i % 4) - 1.5;
            var first = Math.Exp(a * x[i]);
            var second = Math.Exp(b * x[i]);
            var pick = rng.NextDouble() * (1 + first + second);
            answers[i] = pick < 1 ? "home" : pick < 1 + first ? "school" : "clinic";
        }

        var model = new Model();
        var school = model.Parameter("school", new Normal(0, 1)) * x;
        var clinic = model.Parameter("clinic", new Normal(0, 1)) * x;
        var law = swapped ? new Categorical(clinic, school) : new Categorical(school, clinic);
        model.Observe("place", law, new UnorderedAnswers(["home", "school", "clinic"], answers));
        var fit = model.Sample(new NutsOptions(((ulong)seed << 32) | (uint)index)
        {
            Chains = 1,
            Warmup = settings.Warmup,
            Draws = Draws * settings.Thinning,
            MaxDegreeOfParallelism = 1,
        }, cancellationToken: token);

        var ranks = new int[Quantities.Length];
        for (var draw = settings.Thinning - 1; draw < fit.Draws; draw += settings.Thinning)
        {
            var values = fit.GetDraw(0, draw);
            ranks[0] += values["school"] < a ? 1 : 0;
            ranks[1] += values["clinic"] < b ? 1 : 0;
            ranks[2] += values["school"] - values["clinic"] < a - b ? 1 : 0;
        }

        return (ranks, fit.Divergences);
    }
}
