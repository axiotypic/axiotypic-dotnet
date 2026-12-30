#!/usr/bin/env -S dotnet --
#:property PublishAot=false
#:project ../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;
using static Axiotypic.Statistics.Bayesian.Functions;

// Arguments: "check" or "test", a folder with kilpisjarvi_mod.json and radon_mn.json from posteriordb, the first fit, the number of
// fits, and optionally names of cases with commas between them. "check" shows the right names and never calls CompareChains.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is not [var mode and ("check" or "test"), var folder, var first, var count, ..])
{
    throw new ArgumentException("Give check or test, a folder of data, the first fit and the number of fits.");
}

var chosen = args.Length > 4 ? args[4].Split(',') : null;
var cases = Fresh.Cases(folder).Where(c => chosen?.Contains(c.Name) ?? true).ToArray();
var fits = Enumerable.Range(int.Parse(first, CultureInfo.InvariantCulture), int.Parse(count, CultureInfo.InvariantCulture));
var jobs = (from i in fits from c in cases where i > 100 || i <= c.Fits select (Case: c, Fit: i)).ToArray();
var lines = new string[jobs.Length];
Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, jobs.Length), EnumerablePartitionerOptions.NoBuffering), index =>
{
    var (c, i) = jobs[index];
    var clock = Stopwatch.StartNew();
    var (model, right) = c.Build(i);
    var compiled = model.Compile();
    var fit = NutsSampler.Sample(compiled, new((ulong)(5000 + i)) { Warmup = c.Warmup, Draws = c.Draws, MaxDegreeOfParallelism = 1 }).ToPosterior();
    var largest = fit.Quantities.Max(q => Fresh.RHat(q.Draws(), fit));
    var answer = right(fit);
    answer = largest > 1.1 ? answer : answer with { Name = "None" };
    lines[index] = $"{c.Name},{i},{compiled.CoordinateCount},{fit.CheckSampling().Passed},{largest:G4},{answer.Name},{answer.Detail}";
    if (mode == "test")
    {
        var found = compiled.CompareChains(fit);
        lines[index] += $",{found.Disagreement},{string.Join(' ', found.LogProbabilities.Select(v => $"{v:F1}"))},{found.RowRHat:G4},{found.ExpectedRHat:G4},"
            + $"{found.SeparatedQuantity is not null},{found.ChainsSettled},{fit.Divergences}";
    }

    Console.Error.WriteLine(lines[index] + (mode == "check" ? $",{clock.Elapsed.TotalSeconds:F0}s" : ""));
});
var output = Console.Out;
output.WriteLine("case,fit,parameters,passed,rhat,right,detail" + (mode == "test" ? ",name,logProbabilities,rowRhat,expectedRhat,separate,settled,divergences" : ""));
Array.ForEach(lines, output.WriteLine);

/// <summary>The right name for a fit, and what it rests on.</summary>
internal sealed record Answer(string Name, string Detail);

internal sealed record TestCase(string Name, Func<int, (Model Model, Func<Posterior, Answer> Right)> Build, int Fits = 20, int Warmup = 500, int Draws = 1000);

internal static class Fresh
{
    internal static IEnumerable<TestCase> Cases(string folder)
    {
        var year = JsonElement.Parse(File.ReadAllText(Path.Combine(folder, "kilpisjarvi_mod.json")));
        var radon = JsonElement.Parse(File.ReadAllText(Path.Combine(folder, "radon_mn.json")));
        return
        [
            new("orbit", i => Orbit(i, 0), 30),
            new("orbit-groups", i => Orbit(i, 60), 30),
            new("change", i => Change(i, 0), 40),
            new("change-groups", i => Change(i, 60), 40),
            new("two-spreads", TwoSpreads, 30),
            new("signed-scale", SignedScale),
            new("classes", Classes),
            new("network", Network),
            new("year", _ => (Year(Doubles(year, "x"), Doubles(year, "y")), OneRegion), 20, 200, 200),
            new("radon", _ => (Radon(radon), OneRegion), 20, 200, 200),
            new("volatility", i => (Volatility(i, true), OneRegion), 20, 200, 200),
            new("volatility-repaired", i => (Volatility(i, false), OneRegion), 0),
        ];
    }

    private static double[] Doubles(JsonElement data, string name) => [.. data.GetProperty(name).EnumerateArray().Select(v => v.GetDouble())];

    private static double Z(Philox r) => NormalDistribution.Standard.Sample(r);

    private static double[] Fill(int n, Func<int, double> f) => [.. Enumerable.Range(0, n).Select(f)];

    internal static double RHat(double[] v, Posterior fit) =>
        ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(v, [fit.Chains, fit.Draws])).RankNormalizedRHat;

    private static Answer OneRegion(Posterior fit) => new("Unknown", "one region");

    // ---- Models that are linear once one or two parameters are fixed ----

    // One planet on a circular orbit, seen at uneven times over thirty days. With groups, each instrument has its own offset.
    private static (Model, Func<Posterior, Answer>) Orbit(int i, int groups)
    {
        const double Low = 0.1, High = 0.7;
        var r = new Philox((ulong)((groups == 0 ? 51_000_000 : 52_000_000) + i));
        var n = groups == 0 ? 14 : groups * 4;
        var noise = groups == 0 ? Pick(i, 0.3, 0.6, 0.9, 1.2) : Pick(i, 0.8, 1.2, 1.8, 2.5);
        double[] times = Fill(n, _ => 30 * r.NextDouble());
        double speed = Low + (High - Low) * r.NextDouble(), start = 2 * Math.PI * r.NextDouble();
        double[] offsets = Fill(Math.Max(groups, 1), _ => Z(r));
        var y = Fill(n, k => (groups > 0 ? offsets[k % groups] : 0) + Math.Cos(2 * Math.PI * speed * times[k] + start) + noise * Z(r));
        var m = new Model();
        var f = m.Parameter("frequency", new Uniform(Low, High));
        // The library has no cosine, so each wave is a table of values at close frequencies, joined by the angle-sum rule.
        var (c, s) = Waves(f, times, Low);
        var mean = m.Parameter("level", new Normal(0, 2)) + m.Parameter("a", new Normal(0, 1)) * c + m.Parameter("b", new Normal(0, 1)) * s;
        return Linear(m, mean, groups, y, noise, "frequency", Low, High, 6001, (v, k) =>
            [1, Math.Cos(2 * Math.PI * v * times[k]), Math.Sin(2 * Math.PI * v * times[k])], [4, 1, 1]);
    }

    private static double Pick(int i, params double[] values) => values[i % values.Length];

    // Cosine and sine of 2 pi f t from a Taylor series around the middle, halved and doubled again to stay accurate.
    private static (Expr, Expr) Waves(Expr f, double[] times, double low)
    {
        const int Halvings = 7;
        Expr angle = (f - 0.4) * Expr.Constant([.. times.Select(t => 2 * Math.PI * t / (1 << Halvings))]);
        var square = angle * angle;
        Expr sin = angle * (1 - square / 6 * (1 - square / 20 * (1 - square / 42)));
        Expr cos = 1 - square / 2 * (1 - square / 12 * (1 - square / 30 * (1 - square / 56)));
        for (var k = 0; k < Halvings; k++)
        {
            (sin, cos) = (2 * sin * cos, 1 - 2 * sin * sin);
        }

        Expr c0 = Expr.Constant([.. times.Select(t => Math.Cos(2 * Math.PI * 0.4 * t))]), s0 = Expr.Constant([.. times.Select(t => Math.Sin(2 * Math.PI * 0.4 * t))]);
        return (c0 * cos - s0 * sin, s0 * cos + c0 * sin);
    }

    // One change in level, for data that have two. The sizes vary from fit to fit.
    private static (Model, Func<Posterior, Answer>) Change(int i, int groups)
    {
        const double Width = 0.15;
        var r = new Philox((ulong)((groups == 0 ? 53_000_000 : 54_000_000) + i));
        var n = groups == 0 ? 80 : groups * 5;
        var noise = groups == 0 ? Pick(i, 0.3, 0.5, 0.7) : Pick(i, 0.4, 0.6, 0.8);
        double second = Pick(i, 0.6, 0.8, 1.0, 1.2, 1.4);
        double[] times = Fill(n, _ => 10 * r.NextDouble()), offsets = Fill(Math.Max(groups, 1), _ => Z(r));
        static double Rise(double t) => 1 / (1 + Math.Exp(-t / Width));
        // Up and then down again, so that one change can explain either one.
        var y = Fill(n, k => (groups > 0 ? offsets[k % groups] : 0) + Rise(times[k] - 3) - second * Rise(times[k] - 7) + noise * Z(r));
        var m = new Model();
        var when = m.Parameter("when", new Uniform(0, 10));
        var mean = m.Parameter("level", new Normal(0, 2)) + m.Parameter("size", new Normal(0, 2)) * Logistic((Expr.Constant(times) - when) / Width);
        return Linear(m, mean, groups, y, noise, "when", 0, 10, 4001, (v, k) => [1, Rise(times[k] - v)], [4, 4]);
    }

    // Adds the offsets and the rows, and integrates everything except one parameter and the spread of the offsets exactly.
    private static (Model, Func<Posterior, Answer>) Linear(Model m, Expr mean, int groups, double[] y, double noise, string name,
        double low, double high, int points, Func<double, int, double[]> row, double[] variances)
    {
        if (groups > 0)
        {
            int[] group = [.. Enumerable.Range(0, y.Length).Select(k => k % groups)];
            mean += m.Parameter("offset", new Normal(0, m.Parameter("spread", new HalfNormal(1))), new Dimension("group", groups))[group];
        }

        m.Observe("y", new Normal(mean, noise), y);
        return (m, fit =>
        {
            double[] grid = Fill(points, k => low + (high - low) * (k + 0.5) / points), spreads = groups > 0 ? Fill(40, k => 0.05 + 0.1 * k) : [0];
            var log = grid.Select(v =>
            {
                var rows = Enumerable.Range(0, y.Length).Select(k => row(v, k)).ToArray();
                return LogSum([.. spreads.Select(s => -s * s / 2 + LogMarginal(y, rows, groups, noise * noise, s * s, variances))]);
            }).ToArray();
            return Regions.From(grid, log).Judge(fit, fit[name].Draws());
        }
        );
    }

    // The log density of y when the coefficients of the rows and the offsets of the groups are integrated out, without constants.
    private static double LogMarginal(double[] y, double[][] rows, int groups, double noise, double spread, double[] variances)
    {
        int p = variances.Length, size = groups > 0 ? y.Length / groups : 1;
        var shrink = groups > 0 ? spread / (noise + size * spread) : 0;
        var a = Enumerable.Range(0, p).Select(_ => new double[p]).ToArray();
        var b = new double[p];
        double total = 0, sumOfGroups = groups;
        for (var k = 0; k < y.Length; k++)
        {
            total += y[k] * y[k];
            for (var u = 0; u < p; u++)
            {
                b[u] += rows[k][u] * y[k];
                for (var w = 0; w <= u; w++)
                {
                    a[u][w] += rows[k][u] * rows[k][w];
                }
            }
        }

        for (var g = 0; g < groups; g++)
        {
            double yg = 0;
            var xg = new double[p];
            for (var k = g; k < y.Length; k += groups)
            {
                yg += y[k];
                for (var u = 0; u < p; u++)
                {
                    xg[u] += rows[k][u];
                }
            }

            total -= shrink * yg * yg;
            for (var u = 0; u < p; u++)
            {
                b[u] -= shrink * xg[u] * yg;
                for (var w = 0; w <= u; w++)
                {
                    a[u][w] -= shrink * xg[u] * xg[w];
                }
            }
        }

        var log = -total / (2 * noise) - sumOfGroups / 2 * Math.Log(1 + size * spread / noise);
        return log + Gaussian(a, b, noise, variances);
    }

    // Integrates coefficients with prior variances out, given the lower half of X'X and X'y after weighting.
    private static double Gaussian(double[][] a, double[] b, double noise, double[] variances)
    {
        var p = b.Length;
        double log = 0;
        var solved = new double[p];
        var l = Enumerable.Range(0, p).Select(_ => new double[p]).ToArray();
        for (var u = 0; u < p; u++)
        {
            for (var w = 0; w <= u; w++)
            {
                var sum = a[u][w] / noise * Math.Sqrt(variances[u] * variances[w]) + (u == w ? 1 : 0);
                for (var k = 0; k < w; k++)
                {
                    sum -= l[u][k] * l[w][k];
                }

                l[u][w] = u == w ? Math.Sqrt(sum) : sum / l[w][w];
            }

            var rest = b[u] / noise * Math.Sqrt(variances[u]);
            for (var k = 0; k < u; k++)
            {
                rest -= l[u][k] * solved[k];
            }

            solved[u] = rest / l[u][u];
            log += solved[u] * solved[u] / 2 - Math.Log(l[u][u]);
        }

        return log;
    }

    // Groups of two measurements, with a prior that expects almost no difference between groups. Either the groups differ after all,
    // or the measurements are noisier than they look.
    private static (Model, Func<Posterior, Answer>) TwoSpreads(int i)
    {
        const int Groups = 40, Size = 2;
        const double Middle = 0.05;
        double width = Pick(i, 0.3, 0.35, 0.4, 0.45), noise = Pick(i, 0.3, 0.45, 0.6);
        var r = new Philox((ulong)(60_000_000 + i));
        double[] centers = Fill(Groups, _ => Z(r)), y = Fill(Groups * Size, k => centers[k / Size] + noise * Z(r));
        int[] group = [.. Enumerable.Range(0, y.Length).Select(k => k / Size)];
        var m = new Model();
        var between = m.Parameter("between", new LogNormal(Math.Log(Middle), width));
        var within = m.Parameter("within", new LogNormal(0, 1));
        m.Observe("y", new Normal(m.Parameter("center", new Normal(m.Parameter("level", new Normal(0, 2)), between), new Dimension("group", Groups))[group], within), y);
        return (m, fit =>
        {
            double[] means = Fill(Groups, g => (y[2 * g] + y[2 * g + 1]) / 2), logBetween = Fill(800, k => -6 + 8 * (k + 0.5) / 800), logWithin = Fill(200, k => -3 + 5 * (k + 0.5) / 200);
            double inside = Enumerable.Range(0, y.Length).Sum(k => Math.Pow(y[k] - means[k / Size], 2)), mean = means.Average(), spread = means.Sum(v => (v - mean) * (v - mean));
            var log = logBetween.Select(b => LogSum([.. logWithin.Select(w =>
            {
                double square = Math.Exp(2 * w), variance = Math.Exp(2 * b) + square / Size, prior = (b - Math.Log(Middle)) / width;
                return -prior * prior / 2 - w * w / 2 - Groups * (Size - 1) * w - inside / (2 * square) - (Groups - 1) * Math.Log(variance) / 2 - spread / (2 * variance)
                    - Math.Log(variance + 4 * Groups) / 2 - Groups * mean * mean / (2 * (variance + 4 * Groups));
            })])).ToArray();
            return Regions.From(logBetween, log).Judge(fit, [.. fit["between"].Draws().Select(v => Math.Log(v))]);
        }
        );
    }

    private static double LogSum(double[] v)
    {
        var top = v.Max();
        return top + Math.Log(v.Sum(x => Math.Exp(x - top)));
    }

    // ---- Models with an exact symmetry ----

    // A level that drifts at random. The size of its steps can take either sign, because the steps can too.
    private static (Model, Func<Posterior, Answer>) SignedScale(int i)
    {
        const int Times = 80;
        var r = new Philox((ulong)(56_000_000 + i));
        double level = 0;
        var y = Fill(Times, _ => (level += Z(r)) + Z(r));
        var m = new Model();
        var scale = m.Parameter("scale", new Normal(0, 1));
        var steps = m.Parameter("step", new Normal(0, 1), new Dimension("time", Times));
        m.Observe("y", new Normal(m.Parameter("level", new Normal(0, 2)) + scale * CumulativeSum(steps), m.Parameter("noise", new HalfNormal(1))), y);
        return (m, fit =>
        {
            var signs = fit["scale"].Draws().Select(v => (double)Math.Sign(v)).ToArray();
            return AfterAlignment(fit, Enumerable.Range(0, signs.Length).Select(d => signs[d] > 0).ToArray(), ["level", "noise"],
                [("scale", 0, "scale", 0, -1), .. Enumerable.Range(0, Times).Select(t => ("step", t, "step", t, -1.0))]);
        }
        );
    }

    // Two hidden groups of people who answer ten questions. Nothing says which group comes first.
    private static (Model, Func<Posterior, Answer>) Classes(int i)
    {
        const int People = 150, Questions = 10;
        var r = new Philox((ulong)(57_000_000 + i));
        double[] low = Fill(Questions, _ => 0.1 + 0.3 * r.NextDouble()), high = Fill(Questions, _ => 0.6 + 0.3 * r.NextDouble());
        List<double> yes = [];
        for (var j = 0; j < People; j++)
        {
            var chances = r.NextDouble() < 0.4 ? high : low;
            yes.AddRange(chances.Select(p => r.NextDouble() < p ? 1.0 : 0));
        }

        double[] all = [.. yes], no = [.. yes.Select(v => 1 - v)], rows = Fill(People, j => j);
        var m = new Model();
        var share = m.Parameter("share", new Beta(1, 1));
        Expr[] each = [.. Enumerable.Range(0, 2).Select(k =>
        {
            var p = m.Parameter("p" + (k + 1), new Beta(1, 1), new Dimension("question", Questions));
            return Dot(new ReadOnlyTensorSpan<double>(all, [People, Questions]), Log(p)) + Dot(new ReadOnlyTensorSpan<double>(no, [People, Questions]), Log(1 - p));
        })];
        m.ObserveLogLikelihoods("y", LogAddExp(Log(share) + each[0], Log(1 - share) + each[1]), LikelihoodKind.Probability, rows);
        return (m, fit =>
        {
            // The first group is the one that says yes less often.
            double[][] p1 = [.. Enumerable.Range(0, Questions).Select(q => fit["p1"].Draws(q))], p2 = [.. Enumerable.Range(0, Questions).Select(q => fit["p2"].Draws(q))];
            var keep = Enumerable.Range(0, p1[0].Length).Select(d => p1.Sum(v => v[d]) < p2.Sum(v => v[d])).ToArray();
            return AfterAlignment(fit, keep, [], [("share", 0, "share", 0, double.NaN), .. Enumerable.Range(0, Questions).SelectMany(q =>
                new[] { ("p1", q, "p2", q, 1.0), ("p2", q, "p1", q, 1.0) })]);
        }
        );
    }

    // A small neural network with one input and two hidden units. Swapping the units, or flipping the signs of one, changes nothing.
    private static (Model, Func<Posterior, Answer>) Network(int i)
    {
        var r = new Philox((ulong)(58_000_000 + i));
        double[] x = Fill(60, k => -3 + k / 10.0), y = [.. x.Select(v => 1.5 * Math.Tanh(3 * (v + 1.2)) - 1.0 * Math.Tanh(2 * (v - 1.2)) + 0.2 * Z(r))];
        var m = new Model();
        var units = new Dimension("unit", 2);
        Expr slope = m.Parameter("slope", new Normal(0, 3), units), start = m.Parameter("start", new Normal(0, 3), units), size = m.Parameter("size", new Normal(0, 1.5), units);
        Expr Unit(int k) => size[k] * (2 * Logistic(2 * (start[k] + slope[k] * Expr.Constant(x))) - 1);
        m.Observe("y", new Normal(m.Parameter("level", new Normal(0, 1)) + Unit(0) + Unit(1), m.Parameter("noise", new HalfNormal(1))), y);
        return (m, fit =>
        {
            double[][] w = [fit["slope"].Draws(0), fit["slope"].Draws(1)], b = [fit["start"].Draws(0), fit["start"].Draws(1)], v = [fit["size"].Draws(0), fit["size"].Draws(1)];
            // Give each slope a positive sign, and put the unit that rises further to the left first.
            var n = w[0].Length;
            var out6 = Enumerable.Range(0, 6).Select(_ => new double[n]).ToArray();
            for (var d = 0; d < n; d++)
            {
                var two = Enumerable.Range(0, 2).Select(k => (Sign: Math.Sign(w[k][d]), k)).Select(t => (W: t.Sign * w[t.k][d], B: t.Sign * b[t.k][d], V: t.Sign * v[t.k][d])).OrderBy(t => -t.B / t.W).ToArray();
                (out6[0][d], out6[1][d], out6[2][d], out6[3][d], out6[4][d], out6[5][d]) = (two[0].W, two[0].B, two[0].V, two[1].W, two[1].B, two[1].V);
            }

            return Named(Math.Max(out6.Max(u => RHat(u, fit)), Math.Max(RHat(fit["level"].Draws(), fit), RHat(fit["noise"].Draws(), fit))));
        }
        );
    }

    // Replaces each draw that is not to be kept by its mirror image, and asks whether the chains then agree.
    private static Answer AfterAlignment(Posterior fit, bool[] keep, string[] same, IEnumerable<(string Name, int Element, string Other, int OtherElement, double Factor)> map)
    {
        var moved = map.ToArray();
        var aligned = moved.Select(t =>
        {
            double[] a = fit[t.Name].Draws(t.Element), b = fit[t.Other].Draws(t.OtherElement);
            return RHat(Fill(a.Length, d => keep[d] ? a[d] : double.IsNaN(t.Factor) ? 1 - b[d] : t.Factor * b[d]), fit);
        });
        // These have no mirror image, so they stay as they are.
        var rest = same.Select(name => RHat(fit[name].Draws(), fit));
        return Named(aligned.Concat(rest).Max());
    }

    private static Answer Named(double rhat) => new(rhat <= 1.1 ? "RowsAgree" : "Unknown", $"R-hat after alignment {rhat:F3}");

    // ---- Models with one region that the chains cross slowly ----

    // The mean summer temperature in Kilpisjarvi, with a year that is not centered. posteriordb, kilpisjarvi_mod, with wider priors.
    private static Model Year(double[] x, double[] y)
    {
        var m = new Model();
        m.Observe("y", new Normal(m.Parameter("alpha", new Normal(0, 100)) + m.Parameter("beta", new Normal(0, 100)) * Expr.Constant(x), m.Parameter("sigma", new HalfNormal(1))), y);
        return m;
    }

    // posteriordb, radon_hierarchical_intercept_centered.
    private static Model Radon(JsonElement d)
    {
        int[] county = [.. Doubles(d, "county_idx").Select(c => (int)c - 1)];
        var m = new Model();
        var alpha = m.Parameter("alpha", new Normal(m.Parameter("mu_alpha", new Normal(0, 10)), m.Parameter("sigma_alpha", new HalfNormal(1))), new Dimension("county", d.GetProperty("J").GetInt32()));
        var mean = alpha[county] + Expr.Constant(Doubles(d, "log_uppm")) * m.Parameter("beta1", new Normal(0, 10)) + Expr.Constant(Doubles(d, "floor_measure")) * m.Parameter("beta2", new Normal(0, 10));
        m.Observe("y", new Normal(mean, m.Parameter("sigma_y", new HalfNormal(1))), Doubles(d, "log_radon"));
        return m;
    }

    // Stan User's Guide, stochastic volatility. The repaired form samples the steps of the log volatility.
    private static Model Volatility(int i, bool centered)
    {
        const int Times = 100;
        var r = new Philox((ulong)(59_000_000 + i));
        double h = -1 + 0.2 / Math.Sqrt(1 - 0.95 * 0.95) * Z(r);
        var y = Fill(Times, t => { h = t == 0 ? h : -1 + 0.95 * (h + 1) + 0.2 * Z(r); return Math.Exp(h / 2) * Z(r); });
        var m = new Model();
        Expr mu = m.Parameter("mu", new StudentT(1, 0, 10)), phi = m.Parameter("phi", new Uniform(-1, 1)), sigma = m.Parameter("sigma", new HalfStudentT(1, 5));
        var times = new Dimension("time", Times);
        Expr log;
        if (centered)
        {
            log = m.FreeParameter("h", times);
            var start = (log[0] - mu) * Sqrt(1 - phi * phi) / sigma;
            var step = (log[Enumerable.Range(1, Times - 1).ToArray()] - mu - phi * (log[Enumerable.Range(0, Times - 1).ToArray()] - mu)) / sigma;
            m.AddLogDensity(-start * start / 2 + Log(1 - phi * phi) / 2 - Sum(step * step) / 2 - Times * Log(sigma));
        }
        else
        {
            var z = m.Parameter("z", new Normal(0, 1), times);
            var each = new Expr[Times];
            each[0] = z[0] / Sqrt(1 - phi * phi);
            for (var t = 1; t < Times; t++)
            {
                each[t] = phi * each[t - 1] + z[t];
            }

            log = mu + sigma * Concat(each);
        }

        m.Observe("y", new Normal(0, Exp(log / 2)), y);
        return m;
    }
}

/// <summary>The separate peaks of the exact distribution of one parameter, and the probability of each.</summary>
internal sealed class Regions
{
    private readonly double[] _cuts;
    private readonly double[] _logShares;
    private readonly double[] _grid;
    private readonly double[] _log;

    private Regions(double[] cuts, double[] logShares, double[] grid, double[] log) => (_cuts, _logShares, _grid, _log) = (cuts, logShares, grid, log);

    // Two peaks are separate if the density between them falls to a tenth of the lower one or less.
    internal static Regions From(double[] grid, double[] log)
    {
        List<int> peaks = [.. Enumerable.Range(0, log.Length).Where(k => (k == 0 || log[k] > log[k - 1]) && (k == log.Length - 1 || log[k] >= log[k + 1]))];
        int Valley(int a, int b) => Enumerable.Range(peaks[a], peaks[b] - peaks[a] + 1).MinBy(k => log[k]);
        while (peaks.Count > 1)
        {
            var (depth, a) = Enumerable.Range(0, peaks.Count - 1).Select(k => (Math.Min(log[peaks[k]], log[peaks[k + 1]]) - log[Valley(k, k + 1)], k)).Min();
            if (depth >= Math.Log(10))
            {
                break;
            }

            peaks.RemoveAt(log[peaks[a]] < log[peaks[a + 1]] ? a : a + 1);
        }

        int[] cuts = [0, .. Enumerable.Range(0, peaks.Count - 1).Select(k => Valley(k, k + 1)), log.Length];
        var top = log.Max();
        var total = log.Sum(v => Math.Exp(v - top));
        return new([.. cuts[1..^1].Select(k => grid[k])], [.. Enumerable.Range(0, peaks.Count).Select(k =>
        {
            var part = log.AsSpan(cuts[k]..cuts[k + 1]).ToArray();
            var best = part.Max();
            return best - top + Math.Log(part.Sum(v => Math.Exp(v - best)) / total);
        })], grid, [.. log.Select(v => v - top - Math.Log(total))]);
    }

    // The share of a chain is the exact probability of the places where it spends nine tenths of its draws. A chain in equilibrium has
    // nine tenths of its draws at or below the density that nine tenths of the probability lies at or below. A chain that only passes
    // over a peak stays far below that density, and its share is then small too.
    internal Answer Judge(Posterior fit, double[] draws)
    {
        int count = _logShares.Length, chains = fit.Chains, most = (int)(0.9 * fit.Draws);
        int[][] path = [.. Enumerable.Range(0, chains).Select(c => draws.AsSpan(c * fit.Draws, fit.Draws).ToArray().Select(v => _cuts.Count(cut => v >= cut)).ToArray())];
        var homes = new int[chains];
        var shares = new double[chains];
        for (var c = 0; c < chains; c++)
        {
            HashSet<int> used = [];
            var held = 0;
            foreach (var (peak, draw) in path[c].CountBy(p => p).OrderByDescending(t => t.Value))
            {
                if (held >= most)
                {
                    break;
                }

                used.Add(peak);
                held += draw;
            }

            homes[c] = used.Count == 1 ? used.Single() : -1;
            var level = draws.AsSpan(c * fit.Draws, fit.Draws).ToArray().Select(v => _log[Math.Clamp((int)((v - _grid[0]) / (_grid[1] - _grid[0]) + 0.5), 0, _grid.Length - 1)]).Order().ElementAt(most - 1);
            var inside = Enumerable.Range(0, _grid.Length).Where(k => _log[k] <= level && used.Contains(_cuts.Count(cut => _grid[k] >= cut))).Sum(k => Math.Exp(_log[k]));
            shares[c] = Math.Log10(Math.Max(inside / 0.9, 1e-300));
        }

        // Two homes are one region if some chain goes back and forth between them twice.
        var linked = path.SelectMany(chain => Enumerable.Range(1, chain.Length - 1).Where(d => chain[d] != chain[d - 1])
            .CountBy(d => (Math.Min(chain[d], chain[d - 1]), Math.Max(chain[d], chain[d - 1]))).Where(m => m.Value >= 4).Select(m => m.Key)).ToHashSet();
        var settled = homes.Where(h => h >= 0).Distinct().Order().ToArray();
        var apart = settled.Length > 1 && !settled.Any(a => settled.Any(b => a < b && linked.Contains((a, b))));
        var worst = shares.Min() - shares.Max();
        // The difference between the mean of the draws and the exact mean, in standard deviations. It checks the exact calculation.
        double center = _grid.Zip(_log, (g, l) => g * Math.Exp(l)).Sum(), sd = Math.Sqrt(_grid.Zip(_log, (g, l) => (g - center) * (g - center) * Math.Exp(l)).Sum());
        return new(worst <= -5 ? "Stuck" : worst < -3 ? "Stuck or RowsDiffer" : !apart ? "Unknown" : homes.Contains(-1) ? "RowsDiffer or Unknown" : "RowsDiffer",
            $"homes {string.Join(' ', homes)} of {count}; log10 share {worst:F1}; best chain {shares.Max():F1}; mean off by {(draws.Average() - center) / sd:F2} sd");
    }
}
