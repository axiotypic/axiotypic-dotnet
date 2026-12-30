// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace DiagnosisTrial;

/// <summary>Models written after the rules were set and before the rules saw them.</summary>
internal static class Unseen
{
    static Philox Rng(int seed) => new((ulong)(8_000_000 + seed));
    static double Z(Philox r) => NormalDistribution.Standard.Sample(r);
    static double[] Fill(int n, Func<int, double> f) => [.. Enumerable.Range(0, n).Select(f)];
    static int[] Counts(int n, Func<int, int> f) => [.. Enumerable.Range(0, n).Select(f)];
    static NutsOptions Same(NutsOptions o) => o;

    // Success rates in 12 groups of 10 trials, with little true variation.
    static Model Rates(int seed, bool centered)
    {
        var r = Rng(seed);
        var y = Counts(12, _ => { var p = 1 / (1 + Math.Exp(-0.2 * Z(r))); return Enumerable.Range(0, 10).Count(_ => r.NextDouble() < p); });
        var m = new Model();
        var mu = m.Parameter("mu", new Normal(0, 1.5));
        var tau = m.Parameter("tau", new HalfNormal(1));
        var g = new Dimension("group", 12);
        var a = centered ? m.Parameter("a", new Normal(mu, tau), g) : m.Deterministic("a", mu + tau * m.Parameter("z", new Normal(0, 1), g));
        m.Observe("y", new Binomial(Logistic(a)), Response.Binomial(y, Counts(12, _ => 10)));
        return m;
    }

    // Many rows in each of 10 groups, with the effect reached through an index.
    static Model Rows(int seed, bool centered)
    {
        var r = Rng(seed);
        var truth = Fill(10, _ => 3 * Z(r));
        var group = Counts(1000, i => i % 10);
        var y = Fill(1000, i => truth[group[i]] + 0.5 * Z(r));
        var m = new Model();
        var mu = m.Parameter("mu", new Normal(0, 5));
        var tau = m.Parameter("tau", new HalfNormal(5));
        var g = new Dimension("group", 10);
        Expr mean = centered ? m.Parameter("a", new Normal(mu, tau), g)[group] : mu + (tau * m.Parameter("z", new Normal(0, 1), g))[group];
        m.Observe("y", new Normal(mean, m.Parameter("s", new HalfNormal(1))), y);
        return m;
    }

    // Two predictors that differ by one part in a thousand.
    static Model Twins(int seed, bool split)
    {
        var r = Rng(seed);
        var x = Fill(40, _ => Z(r));
        var d = Fill(40, _ => 0.001 * Z(r));
        var y = Fill(40, i => x[i] + Z(r));
        var m = new Model();
        var mean = m.Parameter("a", new Normal(0, 5)) + m.Parameter("b1", new Normal(0, 50)) * Expr.Constant(x);
        if (split)
        {
            mean += m.Parameter("b2", new Normal(0, 50)) * Expr.Constant(Fill(40, i => x[i] + d[i]));
        }

        m.Observe("y", new Normal(mean, m.Parameter("s", new HalfNormal(2))), y);
        return m;
    }

    // y depends on the product a * b, so the signs of a and b can both flip.
    static Model Signs(int seed, bool fixedSign)
    {
        var r = Rng(seed);
        var x = Fill(40, _ => Z(r));
        var y = Fill(40, i => 4 * x[i] + Z(r));
        var m = new Model();
        var a = m.Parameter("a", fixedSign ? new HalfNormal(2) : new Normal(0, 2));
        m.Observe("y", new Normal(a * m.Parameter("b", new Normal(0, 2)) * Expr.Constant(x), 1), y);
        return m;
    }

    // Two faults together: a centered hierarchy with weak data and a year that is not centered.
    static Model Two(int seed, bool centered, bool raw)
    {
        var r = Rng(seed);
        var truth = Fill(8, _ => 0.3 * Z(r));
        var group = Counts(24, i => i % 8);
        var year = Fill(24, i => 2000 + i / 3 - (raw ? 0 : 2003.5));
        var y = Fill(24, i => 1 + 0.1 * (i / 3 - 3.5) + truth[group[i]] + 1.5 * Z(r));
        var m = new Model();
        var a = m.Parameter("a", new Normal(0, raw ? 1000 : 10));
        var b = m.Parameter("b", new Normal(0, 1));
        var tau = m.Parameter("tau", new HalfNormal(1));
        var g = new Dimension("group", 8);
        var u = centered ? m.Parameter("u", new Normal(0, tau), g) : tau * m.Parameter("z", new Normal(0, 1), g);
        m.Observe("y", new Normal(a + b * Expr.Constant(year) + u[group], 1.5), y);
        return m;
    }

    // A straight line fitted to a curve. The checks on spread and extremes do not look for this.
    static Model Curve(int seed, bool squared)
    {
        var r = Rng(seed);
        var x = Fill(60, i => i / 30.0 - 1);
        var y = Fill(60, i => 2 * x[i] * x[i] + 0.5 * Z(r));
        var m = new Model();
        var mean = m.Parameter("a", new Normal(0, 5)) + m.Parameter("b", new Normal(0, 5)) * Expr.Constant(x);
        if (squared)
        {
            mean += m.Parameter("c", new Normal(0, 5)) * Expr.Constant(Fill(60, i => x[i] * x[i]));
        }

        m.Observe("y", new Normal(mean, m.Parameter("s", new HalfNormal(2))), y);
        return m;
    }

    static Model Zeros(int seed, bool negative)
    {
        var r = Rng(seed);
        var y = Counts(80, _ => r.NextDouble() < 0.4 ? 0 : new PoissonDistribution(4).Sample(r));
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

    static Model SoundCounts(int seed)
    {
        var r = Rng(seed);
        var x = Fill(60, _ => Z(r));
        var y = Counts(60, i => new PoissonDistribution(Math.Exp(1 + 0.4 * x[i])).Sample(r));
        var m = new Model();
        m.Observe("y", new Poisson(Exp(m.Parameter("a", new Normal(0, 2)) + m.Parameter("b", new Normal(0, 1)) * Expr.Constant(x))), Response.Poisson(y));
        return m;
    }

    internal static readonly Case[] All =
    [
        new("weak-rates", [new("original", s => Rates(s, true), Same, "y"), new("fix", s => Rates(s, false), Same, "y")]),
        new("many-rows", [new("original", s => Rows(s, false), Same, "y"), new("fix", s => Rows(s, true), Same, "y")]),
        new("twin-predictors", [new("original", s => Twins(s, true), Same, "y"), new("fix", s => Twins(s, false), Same, "y")]),
        new("sign-flip", [new("original", s => Signs(s, false), Same, "y"), new("fix", s => Signs(s, true), Same, "y")]),
        new("two-faults", [new("original", s => Two(s, true, true), Same, "y"), new("half-fix-year", s => Two(s, true, false), Same, "y"),
            new("half-fix-groups", s => Two(s, false, true), Same, "y"), new("fix", s => Two(s, false, false), Same, "y")]),
        new("missed-curve", [new("original", s => Curve(s, false), Same, "y"), new("fix", s => Curve(s, true), Same, "y")]),
        new("extra-zeros", [new("original", s => Zeros(s, false), Same, "y"), new("fix", s => Zeros(s, true), Same, "y")]),
        new("sound-counts", [new("original", SoundCounts, Same, "y")]),
    ];
}
