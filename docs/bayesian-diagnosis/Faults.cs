// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace DiagnosisTrial;

/// <summary>One model for one fresh dataset, with the sampler settings to use. An empty response skips the predictive checks.</summary>
/// <remarks>Without starts, each chain starts at its own random point, as by default.</remarks>
internal sealed record Variant(string Name, Func<int, Model> Build, Func<NutsOptions, NutsOptions> Options, string Response,
    Func<Model, CompiledModel, NutsOptions, double[][]>? Starts = null);

/// <summary>A model with one known fault, and the changes to try.</summary>
internal sealed record Case(string Name, Variant[] Variants)
{
    static Philox Rng(int seed) => new((ulong)(7_000_000 + seed));
    static double Z(Philox r) => NormalDistribution.Standard.Sample(r);
    static double[] Fill(int n, Func<int, double> f) => [.. Enumerable.Range(0, n).Select(f)];
    static NutsOptions Same(NutsOptions o) => o;
    static NutsOptions Careful(NutsOptions o) => o with { TargetAcceptance = 0.99 };
    static NutsOptions Longer(NutsOptions o) => o with { Warmup = o.Warmup * 4, Draws = o.Draws * 4 };
    static NutsOptions Short(NutsOptions o) => o with { Warmup = 100, Draws = 100 };

    // Groups with one summary each, as in eight schools. Weak data when error is large against the spread.
    static Model Groups(int seed, int groups, double spread, double error, bool centered)
    {
        var r = Rng(seed);
        var y = Twin.Or(Fill(groups, _ => 2 + spread * Z(r) + error * Z(r)));
        var m = new Model();
        var mu = m.Parameter("mu", new Normal(0, 5));
        var tau = m.Parameter("tau", new HalfNormal(5));
        var g = new Dimension("group", groups);
        var theta = centered ? m.Parameter("theta", new Normal(mu, tau), g)
            : m.Deterministic("theta", mu + tau * m.Parameter("z", new Normal(0, 1), g));
        m.Observe("y", new Normal(theta, error), y);
        return m;
    }

    static Model Line(int seed, bool center)
    {
        var r = Rng(seed);
        var x = Fill(21, i => 2000 + i - (center ? 2010 : 0));
        var y = Twin.Or(Fill(21, i => 3 + 0.1 * (i - 10) + 0.5 * Z(r)));
        var m = new Model();
        var a = m.Parameter("a", new Normal(0, center ? 10 : 1000));
        var b = m.Parameter("b", new Normal(0, 1));
        var s = m.Parameter("s", new HalfNormal(1));
        m.Observe("y", new Normal(a + b * Expr.Constant(x), s), y);
        return m;
    }

    static Model Sum(int seed, bool split)
    {
        var r = Rng(seed);
        var y = Twin.Or(Fill(30, _ => 1 + Z(r)));
        var m = new Model();
        var a = m.Parameter("a", new Normal(0, 100));
        var mean = split ? a + m.Parameter("b", new Normal(0, 100)) : a;
        m.Observe("y", new Normal(mean, 1), y);
        return m;
    }

    static Model Separated(int seed, double width)
    {
        var r = Rng(seed);
        var x = Fill(20, i => (i < 10 ? -1 : 1) * (0.2 + Math.Abs(Z(r))));
        int[] y = Twin.Or([.. x.Select(v => v > 0 ? 1 : 0)]);
        var m = new Model();
        var a = m.Parameter("a", width > 10 ? new StudentT(1, 0, width) : new Normal(0, width));
        var b = m.Parameter("b", width > 10 ? new StudentT(1, 0, width) : new Normal(0, width));
        m.Observe("y", new Binomial(Logistic(a + b * Expr.Constant(x))), Response.Bernoulli(y));
        return m;
    }

    static Model Mixture(int seed, bool ordered)
    {
        var r = Rng(seed);
        var y = Fill(60, i => (i % 2 == 0 ? -2.5 : 2.5) + Z(r));
        var m = new Model();
        var low = m.Parameter("m1", new Normal(0, 5));
        var high = ordered ? m.Deterministic("m2", low + m.Parameter("gap", new HalfNormal(5))) : m.Parameter("m2", new Normal(0, 5));
        var rows = LogAddExp(Math.Log(0.5) + new Normal(low, 1).LogDensities(y), Math.Log(0.5) + new Normal(high, 1).LogDensities(y));
        m.ObserveLogLikelihoods("y", rows, LikelihoodKind.Density, y);
        return m;
    }

    static Model Tails(int seed, bool heavy)
    {
        var r = Rng(seed);
        var y = Fill(5, _ => Z(r));
        var m = new Model();
        var a = m.Parameter("a", new Normal(0, 1));
        // The group with no data has only its prior. A Cauchy prior leaves its tails to the sampler.
        var g = m.Parameter("g", heavy ? new StudentT(1, 0, 1) : new Normal(0, 2.5), new Dimension("item", 5));
        m.Observe("y", new Normal(a + 0.05 * g, 1), y);
        return m;
    }

    static Model Counts(int seed, bool negative)
    {
        var r = Rng(seed);
        int[] y = [.. Enumerable.Range(0, 60).Select(_ => new PoissonDistribution(Math.Exp(1.5 + 0.8 * Z(r))).Sample(r))];
        var m = new Model();
        var a = m.Parameter("a", new Normal(0, 2));
        if (negative)
        {
            m.Observe("y", new NegativeBinomial(Exp(a), m.Parameter("k", new HalfNormal(5))), Response.Poisson(y));
        }
        else
        {
            m.Observe("y", new Poisson(Exp(a)), Response.Poisson(y));
        }

        return m;
    }

    static Model Outliers(int seed, bool robust)
    {
        var r = Rng(seed);
        var y = Fill(50, i => 1 + (i < 4 ? 8 : 1) * Z(r) + (i < 4 ? 8 : 0));
        var m = new Model();
        var a = m.Parameter("a", new Normal(0, 5));
        var s = m.Parameter("s", new HalfNormal(5));
        m.Observe("y", robust ? new StudentT(m.Parameter("nu", new Gamma(2, 0.1)), a, s) : new Normal(a, s), y);
        return m;
    }

    static Model Conflict(int seed, double priorMean)
    {
        var r = Rng(seed);
        var y = Fill(5, _ => 10 + Z(r));
        var m = new Model();
        m.Observe("y", new Normal(m.Parameter("a", new Normal(priorMean, 1)), 1), y);
        return m;
    }

    static Model Regression(int seed)
    {
        var r = Rng(seed);
        var x = Fill(50, _ => Z(r));
        var y = Fill(50, i => 1 + 0.5 * x[i] + Z(r));
        var m = new Model();
        var a = m.Parameter("a", new Normal(0, 5));
        var b = m.Parameter("b", new Normal(0, 5));
        m.Observe("y", new Normal(a + b * Expr.Constant(x), m.Parameter("s", new HalfNormal(2))), y);
        return m;
    }

    internal static readonly Case[] All =
    [
        new("healthy", [new("original", Regression, Same, "y")]),
        new("centered-weak", [new("original", s => Groups(s, 8, 2, 10, true), Same, "y"),
            new("target-0.99", s => Groups(s, 8, 2, 10, true), Careful, "y"),
            new("fix", s => Groups(s, 8, 2, 10, false), Same, "y")]),
        new("noncentered-strong", [new("original", s => Groups(s, 30, 5, 0.1, false), Same, "y"),
            new("longer", s => Groups(s, 30, 5, 0.1, false), Longer, "y"),
            new("fix", s => Groups(s, 30, 5, 0.1, true), Same, "y")]),
        new("off-center", [new("original", s => Line(s, false), Same, "y"), new("target-0.99", s => Line(s, false), Careful, "y"),
            new("fix", s => Line(s, true), Same, "y")]),
        new("unidentified", [new("original", s => Sum(s, true), Same, "y"), new("target-0.99", s => Sum(s, true), Careful, "y"),
            new("fix", s => Sum(s, false), Same, "y")]),
        new("separation", [new("original", s => Separated(s, 25), Same, "y"), new("target-0.99", s => Separated(s, 25), Careful, "y"),
            new("fix", s => Separated(s, 2.5), Same, "y")]),
        new("two-modes", [new("original", s => Mixture(s, false), Same, ""), new("longer", s => Mixture(s, false), Longer, ""),
            new("fix", s => Mixture(s, true), Same, "")]),
        new("heavy-tail", [new("original", s => Tails(s, true), Same, "y"), new("target-0.99", s => Tails(s, true), Careful, "y"),
            new("fix", s => Tails(s, false), Same, "y")]),
        new("too-short", [new("original", s => Groups(s, 8, 5, 5, false), Short, "y"), new("fix", s => Groups(s, 8, 5, 5, false), Same, "y")]),
        new("overdispersed", [new("original", s => Counts(s, false), Same, "y"), new("fix", s => Counts(s, true), Same, "y")]),
        new("outliers", [new("original", s => Outliers(s, false), Same, "y"), new("fix", s => Outliers(s, true), Same, "y")]),
        new("prior-conflict", [new("original", s => Conflict(s, 0), Same, "y"), new("fix", s => Conflict(s, 9), Same, "y")]),
    ];
}
