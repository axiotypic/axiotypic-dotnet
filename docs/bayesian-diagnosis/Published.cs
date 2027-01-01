// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace DiagnosisTrial;

/// <summary>Models that Gelman and colleagues describe in "Bayesian workflow" (arXiv 2011.01808), with the faults they report.</summary>
/// <remarks>The rules were set before these models were written. Section numbers refer to the article.</remarks>
internal static class Published
{
    private static readonly double[] s_upperTop =
        [3.52624965998911e-2, 0.700383064443688, 6.37396220353165, 33.912866078383, 112.079291497871, 221.213596169931, 220.206867912376];
    private static readonly double[] s_upperBottom =
        [8.83883476483184e-2, 1.75566716318264, 16.064177579207, 86.7807322029461, 296.564248779674, 637.333633378831, 793.826512519948, 440.413735824752];

    static Philox Rng(int seed) => new((ulong)(9_000_000 + seed));
    static double Z(Philox r) => NormalDistribution.Standard.Sample(r);
    static double[] Fill(int n, Func<int, double> f) => [.. Enumerable.Range(0, n).Select(f)];
    static NutsOptions Same(NutsOptions o) => o;
    static NutsOptions Careful(NutsOptions o) => o with { TargetAcceptance = 0.99 };
    static NutsOptions Longer(NutsOptions o) => o with { Warmup = o.Warmup * 4, Draws = o.Draws * 4 };
    static NutsOptions EightChains(NutsOptions o) => o with { Chains = 8, Warmup = 500, Draws = 500 };

    // The chance that a standard normal value exceeds x, for x of at least zero. Hart's approximation, as given by West (2005).
    static Expr Upper(Expr x)
    {
        static Expr Horner(double[] c, Expr x) => c.Skip(2).Aggregate(c[0] * x + c[1], (sum, next) => sum * x + next);
        return Exp(-0.5 * x * x) * Horner(s_upperTop, x) / Horner(s_upperBottom, x);
    }

    static double[] ThresholdAngles(double[] feet) => [.. feet.Select(x => Math.Asin(Putts.Gap / x))];

    // Section 10.1. The article uses flat priors. These are wide enough to have no effect on thousands of putts.
    static Model Logit(Putts d)
    {
        var m = new Model();
        m.Observe("y", new Binomial(Logistic(m.Parameter("a", new Normal(0, 10)) + m.Parameter("b", new Normal(0, 10)) * Expr.Constant(d.Feet))),
            Response.Binomial(Twin.Or(d.Holed), d.Tries));
        return m;
    }

    // Section 10.2. The golfer controls the angle alone.
    static Model Angle(Putts d)
    {
        var m = new Model();
        var p = 1 - 2 * Upper(Expr.Constant(ThresholdAngles(d.Feet)) / m.Parameter("sigmaAngle", new HalfNormal(1)));
        m.Observe("y", new Binomial(p), Response.Binomial(Twin.Or(d.Holed), d.Tries));
        return m;
    }

    // Sections 10.4 and 10.5. The golfer controls the angle and the distance, with or without an extra error for each distance.
    internal static Model Distance(Putts d, bool extraError)
    {
        var m = new Model();
        var angle = m.Parameter("sigmaAngle", new HalfNormal(1));
        var distance = m.Parameter("sigmaDistance", new HalfNormal(1));
        var beyond = Expr.Constant([.. d.Feet.Select(x => 1 / (x + 1))]);
        var p = (1 - 2 * Upper(Expr.Constant(ThresholdAngles(d.Feet)) / angle)) * (1 - Upper(2 * beyond / distance) - Upper(beyond / distance));
        if (extraError)
        {
            var extra = m.Parameter("sigmaY", new HalfNormal(1));
            m.Observe("y", new Normal(p, Sqrt(p * (1 - p) * Expr.Constant([.. d.Tries.Select(n => 1.0 / n)]) + extra * extra)), d.Shares);
        }
        else
        {
            m.Observe("y", new Binomial(p), Response.Binomial(Twin.Or(d.Holed), d.Tries));
        }

        return m;
    }

    // Section 11.2. One planet around a fixed star, with only the strength of gravity unknown. The true orbit is a circle.
    static Model Planet(int seed) => Planet(seed, 1);

    // Another unit of time multiplies the strength of gravity by a number. The orbit and what the data say stay the same.
    internal static Model Planet(int seed, double strength)
    {
        var r = Rng(seed);
        var data = Twin.Or([.. Enumerable.Range(1, 40).SelectMany(i => new[] { Math.Cos(i / 10.0), Math.Sin(i / 10.0) }).Select(q => q + 0.01 * Z(r))]);
        var m = new Model();
        var k = m.Parameter("k", new HalfNormal(strength));

        // Ten steps between observations. Each one kicks, drifts and kicks again. At the true k the error is below 0.0002.
        const int Steps = 10;
        var h = 0.1 / Steps / Math.Sqrt(strength);
        Expr x = Expr.Constant([1.0]), y = 0 * x, u = 0 * x, v = Expr.Constant([Math.Sqrt(strength)]);
        var seen = new List<Expr>();
        Expr Pull() => k / ((x * x + y * y) * Sqrt(x * x + y * y));
        var pull = Pull();
        void Kick()
        {
            u -= h / 2 * pull * x;
            v -= h / 2 * pull * y;
        }

        for (var i = 1; i <= 40 * Steps; i++)
        {
            Kick();
            x += h * u;
            y += h * v;
            pull = Pull();
            Kick();
            if (i % Steps == 0)
            {
                seen.AddRange([x, y]);
            }
        }

        m.Observe("y", new Normal(Concat([.. seen]), 0.01), data);
        return m;
    }

    // The book puts the same half-normal prior on both rates and orders them. So the lower rate and the gap get the densities of the two
    // rates. Neither is a normalized prior alone. Together they are, up to a factor of two, and the draw functions sample that pair.
    static (Expr Slow, Expr Fast) OrderedRates(Model m, double width)
    {
        double Rate(IRandomSource rng) => width * Math.Abs(NormalDistribution.Standard.Sample(rng));
        double Above(double least, IRandomSource rng)
        {
            var rate = Rate(rng);
            while (rate <= least)
            {
                rate = Rate(rng);
            }

            return rate - least;
        }

        Expr LogDensity(Expr rate) => 0.5 * Math.Log(2 / Math.PI) - Math.Log(width) - 0.5 / (width * width) * rate * rate;
        var slow = m.Parameter("b1", new CustomDistribution("Lower rate", DistributionSupport.Positive, [],
            (x, _) => LogDensity(x), (_, rng) => Math.Min(Rate(rng), Rate(rng))));
        var gap = m.Parameter("gap", new CustomDistribution("Gap to the higher rate", DistributionSupport.Positive, [slow],
            (x, inputs) => LogDensity(inputs[0] + x), (inputs, rng) => Above(inputs[0], rng)));
        return (slow, m.Deterministic("b2", slow + gap));
    }

    // Section 5.9. A sum of two declining exponentials whose rates differ by a factor of 20 or of 2.
    static Model Exponentials(int seed, double fastRate, double priorWidth)
    {
        var r = Rng(seed);
        var x = Fill(1000, i => 10 * i / 999.0);
        var y = Twin.Or(Fill(1000, i => Math.Log(Math.Exp(-0.1 * x[i]) + 0.8 * Math.Exp(-fastRate * x[i])) + 0.2 * Z(r)));
        var m = new Model();
        var minusX = Expr.Constant(Fill(1000, i => -x[i]));
        var (slow, fast) = OrderedRates(m, priorWidth);
        var curve = m.Parameter("a1", new HalfNormal(priorWidth)) * Exp(slow * minusX) + m.Parameter("a2", new HalfNormal(priorWidth)) * Exp(fast * minusX);
        m.Observe("y", new Normal(Log(curve), m.Parameter("s", new HalfNormal(priorWidth))), y);
        return m;
    }

    // Section 5.10, Figure 13A. A mean and a standard deviation from a few values, with almost no prior information.
    static Model Few(int seed, int n)
    {
        var r = Rng(seed);
        var y = Twin.Or(Fill(n, _ => Z(r)));
        var m = new Model();
        m.Observe("y", new Normal(m.Parameter("mu", new Normal(0, 1000)), m.Parameter("s", new HalfNormal(1000))), y);
        return m;
    }

    // Section 5.1. An effect for each row, which the data cannot separate from the error.
    static Model RowEffects(int seed, bool effects)
    {
        var r = Rng(seed);
        var y = Twin.Or(Fill(50, _ => 1 + Z(r)));
        var m = new Model();
        var mean = m.Parameter("mu", new Normal(0, 5));
        var s = m.Parameter("s", new HalfNormal(2));
        m.Observe("y", new Normal(effects ? mean + m.Parameter("u", new Normal(0, m.Parameter("tau", new HalfNormal(2))), new Dimension("row", 50)) : mean, s), y);
        return m;
    }

    // Section 6.1, Figure 14A. Skewed values fitted as normal.
    static Model Skewed(int seed, bool logNormal)
    {
        var r = Rng(seed);
        var y = Fill(100, _ => Math.Exp(1 + Z(r)));
        var m = new Model();
        var a = m.Parameter("a", new Normal(0, 10));
        var s = m.Parameter("s", new HalfNormal(10));
        m.Observe("y", logNormal ? new LogNormal(a, s) : new Normal(a, s), y);
        return m;
    }

    // Section 6.1, Figure 14B. Success rates that vary from row to row, fitted with one rate.
    static Model VaryingRates(int seed, bool betaBinomial)
    {
        var r = Rng(seed);
        int[] n = [.. Enumerable.Repeat(10, 60)], y = [.. n.Select(t => { var q = new BetaDistribution(2, 2).Sample(r); return Enumerable.Range(0, t).Count(_ => r.NextDouble() < q); })];
        var m = new Model();
        var p = m.Parameter("p", new Beta(2, 2));
        if (betaBinomial)
        {
            var size = m.Parameter("size", new LogNormal(1, 1));
            m.Observe("y", new BetaBinomial(p * size, (1 - p) * size), Response.Binomial(y, n));
        }
        else
        {
            m.Observe("y", new Binomial(p), Response.Binomial(y, n));
        }

        return m;
    }

    // Section 6.1, Figure 14D. Two groups with different means, and a model that does not know the groups.
    static Model TwoGroups(int seed, bool grouped)
    {
        var r = Rng(seed);
        int[] group = [.. Enumerable.Range(0, 100).Select(i => i % 2)], y = [.. group.Select(g => new PoissonDistribution(g == 0 ? 2.0 : 3.5).Sample(r))];
        var m = new Model();
        Expr rate = grouped ? m.Parameter("rate", new Gamma(2, 0.5), new Dimension("group", 2))[group] : m.Parameter("rate", new Gamma(2, 0.5));
        m.Observe("y", new Poisson(grouped ? rate : rate * Expr.Constant(Fill(100, _ => 1))), Response.Poisson(y));
        return m;
    }

    // Not in the article. The book's page of problems, section 6: two sets of values and a curve with one peak and thick tails.
    static Model TwoAnswers(int seed)
    {
        var r = Rng(seed);
        var y = Twin.Or(Fill(20, i => (i < 10 ? -5 : 5) + Z(r)));
        var m = new Model();
        m.Observe("y", new StudentT(4, m.Parameter("mu", new StudentT(4, 0, 100)), 1), y);
        return m;
    }

    // The article's trouble with golf needs its data, which this folder does not copy. The seed changes only the sampler.
    internal static Case[] Golf => Putts.Published is not { } d ? [] :
    [
        new("golf-distance", [new("original", _ => Distance(d, false), Same, "y"), new("target-0.99", _ => Distance(d, false), Careful, "y"),
            new("longer", _ => Distance(d, false), Longer, "y"), new("starts", _ => Distance(d, false), Same, "y", Starts.FromPrior),
            new("near", _ => Distance(d, false), Same, "y", (_, c, o) => Starts.NearGolf(c, o)), new("fix", _ => Distance(d, true), Same, "y")]),
    ];

    internal static readonly Case[] All =
    [
        new("golf-logistic", [new("original", s => Logit(Putts.Few(s)), Same, "y"), new("fix", s => Angle(Putts.Few(s)), Same, "y")]),
        new("golf-angle", [new("original", s => Angle(Putts.Many(s)), Same, "y"), new("fix", s => Distance(Putts.Many(s), false), Same, "y")]),
        new("planet", [new("original", Planet, EightChains, "y"), new("starts", Planet, EightChains, "y", Starts.FromPrior),
            new("fix", Planet, EightChains, "y", (_, c, o) => Starts.Within(0.5, c, o))]),
        new("exponentials-apart", [new("original", s => Exponentials(s, 2, 10), Same, "y")]),
        new("exponentials-close", [new("original", s => Exponentials(s, 0.2, 10), Same, "y"), new("target-0.99", s => Exponentials(s, 0.2, 10), Careful, "y"),
            new("fix", s => Exponentials(s, 0.2, 1), Same, "y")]),
        new("two-values", [new("original", s => Few(s, 2), Same, "y"), new("target-0.99", s => Few(s, 2), Careful, "y"), new("fix", s => Few(s, 8), Same, "y")]),
        new("row-effects", [new("original", s => RowEffects(s, true), Same, "y"), new("target-0.99", s => RowEffects(s, true), Careful, "y"),
            new("fix", s => RowEffects(s, false), Same, "y")]),
        new("skewed", [new("original", s => Skewed(s, false), Same, "y"), new("fix", s => Skewed(s, true), Same, "y")]),
        new("varying-rates", [new("original", s => VaryingRates(s, false), Same, "y"), new("fix", s => VaryingRates(s, true), Same, "y")]),
        new("omitted-group", [new("original", s => TwoGroups(s, false), Same, "y"), new("fix", s => TwoGroups(s, true), Same, "y")]),
        new("two-answers", [new("original", TwoAnswers, Same, "y")]),
    ];
}

/// <summary>Starting points for the chains, in the coordinates that the sampler moves.</summary>
internal static class Starts
{
    // Draws each coordinate between minus and plus the width. The default width is 2. The article uses 0.5 for the planet.
    internal static double[][] Within(double width, CompiledModel compiled, NutsOptions options)
    {
        var r = new Philox(options.Seed + 78);
        return Valid(compiled, options, _ => [.. Enumerable.Range(0, compiled.CoordinateCount).Select(_ => width * (2 * r.NextDouble() - 1))]);
    }

    // Within a factor of 1.6 of a rough guess: an angle of about 0.9 degrees, and a distance error of about a tenth.
    internal static double[][] NearGolf(CompiledModel compiled, NutsOptions options)
    {
        var r = new Philox(options.Seed + 79);
        return Valid(compiled, options, _ => [Math.Log(0.015) + r.NextDouble() - 0.5, Math.Log(0.1) + r.NextDouble() - 0.5]);
    }

    internal static double[][] FromPrior(Model model, CompiledModel compiled, NutsOptions options)
    {
        var prior = model.SamplePrior(options.Chains * 100, options.Seed + 77);
        return Valid(compiled, options, draw => [.. compiled.Parameters.SelectMany(block =>
            Enumerable.Range(0, block.Length).Select(e => (Value: prior[block.Name].Draws(e)[draw], block.Transform))).Select(p => p.Transform switch
            {
                ParameterTransform.Identity => p.Value,
                ParameterTransform.Log => Math.Log(p.Value),
                _ => throw new NotSupportedException($"No start for {p.Transform}."),
            })]);
    }

    // A start that the model cannot evaluate gives way to the next one.
    internal static double[][] Valid(CompiledModel compiled, NutsOptions options, Func<int, double[]> candidate)
    {
        var gradient = new double[compiled.CoordinateCount];
        return [.. Enumerable.Range(0, options.Chains * 100).Select(candidate)
            .Where(start => double.IsFinite(compiled.Evaluate(start, gradient)) && gradient.All(double.IsFinite)).Take(options.Chains)];
    }
}
