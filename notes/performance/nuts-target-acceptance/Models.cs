// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace NutsAcceptance;

internal static class Models
{
    internal static CompiledModel Create(string name) => name switch
    {
        "groups" => Groups(),
        "schools" => Schools(),
        "saturation" => Saturation(),
        "sigmoid" => Sigmoid(),
        "growth" => Growth(),
        "banana" => Banana(),
        _ => throw new ArgumentException("Unknown model.", nameof(name)),
    };

    // Same model and counts as the C# QuickStart sample.
    private static CompiledModel Groups()
    {
        int[] trials = [12, 45, 8, 110, 30, 22, 64, 5];
        int[] successes = [3, 21, 1, 62, 9, 14, 25, 4];
        var m = new Model();
        var mu = m.Parameter("average", new Normal(0, 1.5));
        var sd = m.Parameter("spread", new HalfNormal(1));
        var z = m.Parameter("deviation", new Normal(0, 1), new Dimension("group", trials.Length));
        var rate = m.Deterministic("rate", Functions.Logistic(mu + sd * z));
        m.Observe("successes", new Binomial(rate), Response.Binomial(successes, trials));
        return m.Compile();
    }

    // Expand the correlated intercept/slope model to 12 schools.
    private static CompiledModel Schools()
    {
        var rng = new Philox(910);
        var keys = Enumerable.Range(1, 12).Select(i => $"s{i}").ToArray();
        var groups = new List<string>();
        var ages = new List<double>();
        var counts = new List<int>();
        foreach (string key in keys)
        {
            var a = NormalDistribution.Standard.Sample(rng);
            var b = NormalDistribution.Standard.Sample(rng);
            foreach (var x in new[] { -1.5, -0.75, 0, 0.75, 1.5 })
            {
                var eta = -0.4 + 0.7 * a + (0.65 + 0.35 * (0.6 * a + 0.8 * b)) * x;
                groups.Add(key);
                ages.Add(x);
                counts.Add(Enumerable.Range(0, 12).Count(_ => rng.NextDouble() < 1 / (1 + Math.Exp(-eta))));
            }
        }
        var school = Series.Create(groups.ToArray(), name: "school", categories: new CategorySet<string>(keys));
        var line = Intercept + Series.Create(ages.ToArray(), name: "x");
        var spec = Binomial(Series.Create(counts.ToArray(), name: "y"), 12).On(line + (line | school));
        var m = new Model();
        var beta = m.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var prior = GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(0.5)], CorrelationPrior.Lkj(2));
        var u = m.GroupEffects("school", spec.Varying[0], prior);
        m.Observe("y", spec, beta, varying: [u]);
        return m.Compile();
    }

    // Weakly identified plateau and half-saturation, with positive noise scale.
    private static CompiledModel Saturation()
    {
        var rng = new Philox(911);
        var dose = Enumerable.Range(1, 36).Select(i => i / 30.0).ToArray();
        var y = dose.Select(x => 3.0 * x / (1.1 + x) + 0.15 * NormalDistribution.Standard.Sample(rng)).ToArray();
        var m = new Model();
        var vmax = m.Parameter("maximum", new LogNormal(Math.Log(2), 0.8));
        var half = m.Parameter("half", new LogNormal(0, 0.9));
        var sigma = m.Parameter("noise", new HalfNormal(0.5));
        var x = Expr.Constant(dose);
        m.Observe("response", new Normal(vmax * x / (half + x), sigma), y);
        return m.Compile();
    }

    // Four-parameter sigmoid with unknown residual SD and only sparse tail observations.
    private static CompiledModel Sigmoid()
    {
        var rng = new Philox(912);
        var time = Enumerable.Range(0, 45).Select(i => (i - 22) / 14.0).ToArray();
        var y = time.Select(t => -0.3 + 2.8 / (1 + Math.Exp(-2.2 * (t - 0.35))) +
            0.20 * NormalDistribution.Standard.Sample(rng)).ToArray();
        var m = new Model();
        var lower = m.Parameter("lower", new Normal(0, 1));
        var height = m.Parameter("height", new LogNormal(Math.Log(2), 0.65));
        var midpoint = m.Parameter("midpoint", new Normal(0, 1));
        var slope = m.Parameter("slope", new LogNormal(Math.Log(2), 0.6));
        var sigma = m.Parameter("noise", new HalfNormal(0.5));
        var mu = lower + height * Functions.Logistic(slope * (Expr.Constant(time) - midpoint));
        m.Observe("response", new Normal(mu, sigma), y);
        return m.Compile();
    }

    // Analytic stress control. E[x]=E[y]=0, E[x^2]=1 and E[y^2]=2.25.
    private static CompiledModel Banana()
    {
        var m = new Model();
        var x = m.Parameter("x", new Normal(0, 1));
        m.Parameter("y", new Normal(x * x - 1, 0.5));
        return m.Compile();
    }

    // Same synthetic data, process and likelihood as the GrowthCurve sample.
    private static CompiledModel Growth()
    {
        var random = new Random(1);
#pragma warning disable CA5394 // Replay the seeded synthetic observations used by the GrowthCurve sample.
        double[] ages = [.. Enumerable.Range(0, 300).Select(_ => (double)random.Next(24, 97))];
        var scores = ages.Select(age =>
        {
            var share = 1 / (1 + Math.Exp(3 - (0.065 * (age - 24)) - (0.6 * Math.Sin((age - 24) / 14))));
            int hits = 0;
            for (var n = 0; n < 60; n++)
            {
                if (random.NextDouble() < ((share * 12) + hits) / (12 + n))
                {
                    hits++;
                }
            }

            return hits;
        }).ToArray();
#pragma warning restore CA5394
        var m = new Model();
        var early = m.Parameter("early", new Beta(2, 10));
        var late = m.Parameter("late", new Beta(5, 2));
        static Expr Logit(Expr p) => Functions.Log(p) - Functions.Log(1 - p);
        var start = Logit(early);
        var slope = (Logit(late) - start) / 72;
        var position = m.Parameter("position", new Beta(3, 3));
        var amplitude = m.Parameter("amplitude", new HalfNormal(0.5));
        var process = m.ApproximateGaussianProcess("departure", ages, new HilbertSpaceBasis(60, 128, 28),
            8 + 32 * position, amplitude * amplitude);
        var size = m.Parameter("concentration", new LogNormal(Math.Log(10), 1));
        var eta = start + slope * (Expr.Constant(ages) - 24) + process.Values;
        m.Observe("score", new BetaBinomial(Functions.Logistic(eta) * size, Functions.Logistic(-eta) * size),
            Response.Binomial(scores, 60));
        return m.Compile();
    }
}
