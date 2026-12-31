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

// Arguments: "check" or "test", a folder with kidiq.json, seeds_data.json and pilots.json from posteriordb, the first fit, the number of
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
        JsonElement Read(string name) => JsonElement.Parse(File.ReadAllText(Path.Combine(folder, name)));
        JsonElement children = Read("kidiq.json"), seeds = Read("seeds_data.json"), pilots = Read("pilots.json");
        return
        [
            new("delay", i => Delay(i, 0), 30),
            new("delay-groups", i => Delay(i, 60), 40),
            new("line", i => Line(i, 0), 30),
            new("line-groups", i => Line(i, 60), 40),
            new("two-widths", TwoWidths, 40),
            new("two-lines", TwoLines),
            new("states", States),
            new("matrix", Matrix),
            new("children", _ => (Children(children), OneRegion), 20, 200, 200),
            new("seeds", _ => (Seeds(seeds), OneRegion), 20, 100, 100),
            new("pilots", _ => (Pilots(pilots), OneRegion), 20, 200, 200),
        ];
    }

    private static double[] Doubles(JsonElement data, string name) => [.. data.GetProperty(name).EnumerateArray().Select(v => v.GetDouble())];

    private static double Z(Philox r) => NormalDistribution.Standard.Sample(r);

    private static double[] Fill(int n, Func<int, double> f) => [.. Enumerable.Range(0, n).Select(f)];

    internal static double RHat(double[] v, Posterior fit) =>
        ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(v, [fit.Chains, fit.Draws])).RankNormalizedRHat;

    private static Answer OneRegion(Posterior fit) => new("Unknown", "one region");

    // ---- Models that are linear once one or two parameters are fixed ----

    // A signal of short pulses reaches a sensor after an unknown delay. The pulses are close to regular, so several delays fit.
    private static (Model, Func<Posterior, Answer>) Delay(int i, int groups)
    {
        const double Longest = 6, Width = 0.25;
        var r = new Philox((ulong)((groups == 0 ? 71_000_000 : 72_000_000) + i));
        var n = groups == 0 ? 60 : groups * 4;
        var noise = groups == 0 ? Pick(i, 0.4, 0.7, 1.0) : Pick(i, 0.9, 1.3, 1.8, 2.4);
        double[] pulses = Fill(18, k => -7 + 1.5 * k + 0.35 * Z(r)), times = Fill(n, _ => 18 * r.NextDouble()), offsets = Fill(Math.Max(groups, 1), _ => Z(r));
        double Signal(double t) => pulses.Sum(c => Math.Exp(-(t - c) * (t - c) / (2 * Width * Width)));
        var truth = 1 + 4 * r.NextDouble();
        var y = Fill(n, k => (groups > 0 ? offsets[k % groups] : 0) + 1.5 * Signal(times[k] - truth) + noise * Z(r));
        var m = new Model();
        var delay = m.Parameter("delay", new Uniform(0, Longest));
        Expr shape = pulses.Select(c => Bump(Expr.Constant([.. times.Select(t => (t - c) / Width)]) - delay / Width)).Aggregate((a, b) => a + b);
        var mean = m.Parameter("level", new Normal(0, 2)) + m.Parameter("gain", new Normal(0, 2)) * shape;
        return Linear(m, mean, groups, y, noise, "delay", 0, Longest, 4001, (v, k) => [1, Signal(times[k] - v)], [4, 4]);
    }

    private static Expr Bump(Expr distance) => Exp(-distance * distance / 2);

    // A spectrum with three lines, and a model that has one.
    private static (Model, Func<Posterior, Answer>) Line(int i, int groups)
    {
        const double Width = 0.3;
        var r = new Philox((ulong)((groups == 0 ? 73_000_000 : 74_000_000) + i));
        var n = groups == 0 ? 90 : groups * 5;
        var noise = groups == 0 ? Pick(i, 0.4, 0.6, 0.8) : Pick(i, 0.5, 0.8, 1.1);
        double second = Pick(i, 0.7, 0.85, 1.0, 1.15, 1.3), third = Pick(i, 0.6, 0.9);
        double[] places = Fill(n, _ => 10 * r.NextDouble()), offsets = Fill(Math.Max(groups, 1), _ => Z(r));
        double Shape(double d) => Math.Exp(-d * d / (2 * Width * Width));
        var y = Fill(n, k => (groups > 0 ? offsets[k % groups] : 0) + 1.5 * (Shape(places[k] - 2) + second * Shape(places[k] - 5) + third * Shape(places[k] - 8)) + noise * Z(r));
        var m = new Model();
        var place = m.Parameter("place", new Uniform(0, 10));
        var mean = m.Parameter("level", new Normal(0, 2)) + m.Parameter("size", new Normal(0, 2)) * Bump((Expr.Constant(places) - place) / Width);
        return Linear(m, mean, groups, y, noise, "place", 0, 10, 4001, (v, k) => [1, Shape(places[k] - v)], [4, 4]);
    }

    // A regression with 50 predictors, whose coefficients are either all close to zero or all free. The two answers have very
    // different widths, so the height of the density says little about their probability.
    private static (Model, Func<Posterior, Answer>) TwoWidths(int i)
    {
        const int Rows = 90, Predictors = 50;
        const double Small = 0.03, Large = 0.8, Spread = 0.15;
        var r = new Philox((ulong)(75_000_000 + i));
        double size = Pick(i, 0.15, 0.25, 0.35, 0.45, 0.55);
        double[] x = Fill(Rows * Predictors, _ => 0.25 * Z(r)), effects = Fill(Predictors, _ => size * Z(r));
        var y = Fill(Rows, k => Enumerable.Range(0, Predictors).Sum(p => x[k * Predictors + p] * effects[p]) + Z(r));
        var m = new Model();
        static double Prior(double v) => Math.Log(Math.Exp(-Math.Pow((v - Math.Log(Small)) / Spread, 2) / 2) + Math.Exp(-Math.Pow((v - Math.Log(Large)) / Spread, 2) / 2));
        // The middle between the two answers is at zero, so that chains start on both sides.
        var middle = (Math.Log(Small) + Math.Log(Large)) / 2;
        var log = middle + m.FreeParameter("place");
        Expr low = (log - Math.Log(Small)) / Spread, high = (log - Math.Log(Large)) / Spread;
        m.AddLogDensity(LogAddExp(-low * low / 2, -high * high / 2));
        var b = Exp(log) * m.Parameter("z", new Normal(0, 1), new Dimension("predictor", Predictors));
        m.Observe("y", new Normal(Dot(new ReadOnlyTensorSpan<double>(x, [Rows, Predictors]), b), 1), y);
        return (m, fit =>
        {
            var squares = Enumerable.Range(0, Predictors).Select(u => Fill(u + 1, w => Enumerable.Range(0, Rows).Sum(k => x[k * Predictors + u] * x[k * Predictors + w]))).ToArray();
            var products = Fill(Predictors, u => Enumerable.Range(0, Rows).Sum(k => x[k * Predictors + u] * y[k]));
            double[] grid = Fill(1200, k => -5.5 + 7 * (k + 0.5) / 1200);
            return Regions.From(grid, [.. grid.Select(v => Prior(v) + Gaussian(squares, products, 1, Fill(Predictors, _ => Math.Exp(2 * v))))]).Judge(fit, [.. fit["place"].Draws().Select(v => v + middle)]);
        }
        );
    }

    private static double Pick(int i, params double[] values) => values[i % values.Length];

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

    private static double LogSum(double[] v)
    {
        var top = v.Max();
        return top + Math.Log(v.Sum(x => Math.Exp(x - top)));
    }

    // ---- Models with an exact symmetry ----

    // Two groups of rows, each with its own line in five predictors. Nothing says which group comes first.
    private static (Model, Func<Posterior, Answer>) TwoLines(int i)
    {
        const int Rows = 150, Predictors = 5;
        var r = new Philox((ulong)(76_000_000 + i));
        double[] x = Fill(Rows * Predictors, k => k % Predictors == 0 ? 1 : Z(r)), one = Fill(Predictors, k => k == 0 ? -1.5 : Z(r)), two = Fill(Predictors, k => k == 0 ? 1.5 : Z(r));
        var y = Fill(Rows, k =>
        {
            var b = r.NextDouble() < 0.4 ? one : two;
            return Enumerable.Range(0, Predictors).Sum(p => x[k * Predictors + p] * b[p]) + 0.5 * Z(r);
        });
        var m = new Model();
        Expr share = m.Parameter("share", new Beta(2, 2)), noise = m.Parameter("noise", new HalfNormal(1));
        Expr[] lines = [.. Enumerable.Range(1, 2).Select(k => new Normal(Dot(new ReadOnlyTensorSpan<double>(x, [Rows, Predictors]),
            m.Parameter("b" + k, new Normal(0, 2), new Dimension("predictor", Predictors))), noise).LogDensities(y))];
        m.ObserveLogLikelihoods("y", LogAddExp(Log(share) + lines[0], Log(1 - share) + lines[1]), LikelihoodKind.Density, y);
        return (m, fit =>
        {
            // The first line is the one with the lower intercept.
            double[] a = fit["b1"].Draws(0), b = fit["b2"].Draws(0);
            return AfterAlignment(fit, [.. a.Select((v, d) => v < b[d])], ["noise"], [("share", 0, "share", 0, double.NaN), .. Enumerable.Range(0, Predictors).SelectMany(p =>
                new[] { ("b1", p, "b2", p, 1.0), ("b2", p, "b1", p, 1.0) })]);
        }
        );
    }

    // A series that switches between two hidden states, each with its own mean. Nothing says which state comes first.
    private static (Model, Func<Posterior, Answer>) States(int i)
    {
        const int Times = 120;
        var r = new Philox((ulong)(77_000_000 + i));
        var state = 0;
        var y = Fill(Times, _ => { state = r.NextDouble() < 0.1 ? 1 - state : state; return (state == 0 ? -1 : 1) + 0.7 * Z(r); });
        var m = new Model();
        Expr noise = m.Parameter("noise", new HalfNormal(1)), start = -Math.Log(2);
        Expr[] stay = [m.Parameter("stay1", new Beta(4, 1)), m.Parameter("stay2", new Beta(4, 1))];
        Expr[] rows = [.. Enumerable.Range(1, 2).Select(k => new Normal(m.Parameter("mean" + k, new Normal(0, 2)), noise).LogDensities(y))];
        // The log probability of each state given the past, and the log density of each value given the past.
        Expr p1 = start, p2 = start;
        var terms = new Expr[Times];
        for (var t = 0; t < Times; t++)
        {
            Expr j1 = p1 + rows[0][t], j2 = p2 + rows[1][t];
            terms[t] = LogAddExp(j1, j2);
            (j1, j2) = (j1 - terms[t], j2 - terms[t]);
            p1 = LogAddExp(j1 + Log(stay[0]), j2 + Log(1 - stay[1]));
            p2 = LogAddExp(j1 + Log(1 - stay[0]), j2 + Log(stay[1]));
        }

        m.ObserveLogLikelihoods("y", Concat(terms), LikelihoodKind.Density, y);
        return (m, fit =>
        {
            double[] a = fit["mean1"].Draws(), b = fit["mean2"].Draws();
            return AfterAlignment(fit, [.. a.Select((v, d) => v < b[d])], ["noise"],
                [("mean1", 0, "mean2", 0, 1), ("mean2", 0, "mean1", 0, 1), ("stay1", 0, "stay2", 0, 1), ("stay2", 0, "stay1", 0, 1)]);
        }
        );
    }

    // A table of 40 rows and 8 columns in which each cell is the product of a row effect and a column effect. The signs of all
    // effects can flip together.
    private static (Model, Func<Posterior, Answer>) Matrix(int i)
    {
        const int Rows = 40, Columns = 8;
        var r = new Philox((ulong)(78_000_000 + i));
        double[] u = Fill(Rows, _ => Z(r)), v = Fill(Columns, _ => Z(r)), y = Fill(Rows * Columns, k => u[k / Columns] * v[k % Columns] + 0.8 * Z(r));
        int[] row = [.. Enumerable.Range(0, y.Length).Select(k => k / Columns)], column = [.. Enumerable.Range(0, y.Length).Select(k => k % Columns)];
        var m = new Model();
        Expr a = m.Parameter("a", new Normal(0, 1), new Dimension("row", Rows)), b = m.Parameter("b", new Normal(0, 1), new Dimension("column", Columns));
        m.Observe("y", new Normal(a[row] * b[column], m.Parameter("noise", new HalfNormal(1))), y);
        return (m, fit =>
        {
            // Give the largest true column effect a positive sign.
            var largest = Enumerable.Range(0, Columns).MaxBy(k => Math.Abs(v[k]));
            return AfterAlignment(fit, [.. fit["b"].Draws(largest).Select(e => e > 0)], ["noise"],
                [.. Enumerable.Range(0, Rows).Select(k => ("a", k, "a", k, -1.0)), .. Enumerable.Range(0, Columns).Select(k => ("b", k, "b", k, -1.0))]);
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

    // The data of kidiq in posteriordb, with a square curve in place of the published line. The powers are not centered.
    private static Model Children(JsonElement d)
    {
        double[] score = Doubles(d, "mom_iq");
        var m = new Model();
        var b = m.Parameter("beta", new Normal(0, 100), new Dimension("power", 3));
        var mean = b[0] + b[1] * Expr.Constant(score) + b[2] * Expr.Constant([.. score.Select(v => v * v)]);
        m.Observe("y", new Normal(mean, m.Parameter("sigma", new HalfStudentT(1, 2.5))), Doubles(d, "kid_score"));
        return m;
    }

    // posteriordb, seeds_centered_model. The spread of the plates can come close to zero.
    private static Model Seeds(JsonElement d)
    {
        double[] x1 = Doubles(d, "x1"), x2 = Doubles(d, "x2"), n = Doubles(d, "n"), total = Doubles(d, "N");
        var m = new Model();
        var plate = m.Parameter("b", new Normal(0, m.Parameter("sigma", new HalfStudentT(1, 1))), new Dimension("plate", n.Length));
        var logit = m.Parameter("alpha0", new Normal(0, 1)) + m.Parameter("alpha1", new Normal(0, 1)) * Expr.Constant(x1) + m.Parameter("alpha2", new Normal(0, 1)) * Expr.Constant(x2)
            + m.Parameter("alpha12", new Normal(0, 1)) * Expr.Constant([.. x1.Zip(x2, (a, b) => a * b)]) + plate;
        m.ObserveLogLikelihoods("n", Expr.Constant(n) * logit - Expr.Constant(total) * LogAddExp(Expr.Constant(new double[n.Length]), logit), LikelihoodKind.Probability, n);
        return m;
    }

    // posteriordb, pilots. The data settle only the sum of the two overall means.
    private static Model Pilots(JsonElement d)
    {
        int[] group = [.. Doubles(d, "group_id").Select(v => (int)v - 1)], scenario = [.. Doubles(d, "scenario_id").Select(v => (int)v - 1)];
        var m = new Model();
        Expr Effects(string name, int count) => m.Parameter(name, new Normal(10 * m.Parameter("mu_" + name, new Normal(0, 1)), m.Parameter("sigma_" + name, new Uniform(0, 100))), new Dimension(name, count));
        Expr a = Effects("group", d.GetProperty("n_groups").GetInt32()), b = Effects("scenario", d.GetProperty("n_scenarios").GetInt32());
        m.Observe("y", new Normal(a[group] + b[scenario], m.Parameter("sigma_y", new Uniform(0, 100))), Doubles(d, "y"));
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
