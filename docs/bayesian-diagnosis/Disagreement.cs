#!/usr/bin/env -S dotnet --
#:property PublishAot=false
#:project ../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

// Give a folder with radon_mn.json, low_dim_gauss_mix.json, rats_data.json and eight_schools.json from posteriordb to fit the
// test models. Names of cases can follow, with commas between them. Give "peaks" to look for separate peaks in the item-response fits.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["peaks"])
{
    Peaks.Write(Console.Out);
    return;
}

if (args is not [var folder, ..])
{
    throw new ArgumentException("Give a folder of data, or peaks.");
}

var chosen = args.Length > 1 ? args[1].Split(',') : null;
var cases = Names.Cases(folder).Where(c => chosen?.Contains(c.Name) ?? true).ToArray();
var jobs = (from c in cases from i in Enumerable.Range(1, c.Fits) select (Case: c, Fit: i)).ToArray();
var lines = new string[jobs.Length];
Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, jobs.Length), EnumerablePartitionerOptions.NoBuffering), index =>
{
    var (c, i) = jobs[index];
    var (model, right, starts) = c.Build(i);
    var compiled = model.Compile();
    var fit = NutsSampler.Sample(compiled, Names.Options(i), starts?.Invoke(new Philox((ulong)(77_000_000 + i)))).ToPosterior();
    var found = compiled.CompareChains(fit);
    var name = found.RHat > ChainComparison.MaxRHat ? right(fit) : ChainDisagreement.None;
    var order = found.Advice.Contains("fix a sign", StringComparison.Ordinal);
    lines[index] = $"{c.Name},{i},{compiled.CoordinateCount},{fit.CheckSampling().Passed},{found.RHat:G4},{found.Disagreement},{name},"
        + $"{string.Join(' ', found.LogProbabilities.Select(v => $"{v:F1}"))},{found.RowRHat:G4},{found.ExpectedRHat:G4},"
        + $"{found.SeparatedQuantity is not null},{found.ChainsSettled},{order},{fit.Divergences}";
    Console.Error.WriteLine(lines[index]);
});
var output = Console.Out;
output.WriteLine("case,fit,parameters,passed,rhat,name,right,logProbabilities,rowRhat,expectedRhat,separate,settled,suggestsOrder,divergences");
Array.ForEach(lines, output.WriteLine);

internal sealed record TestCase(string Name, int Fits, Func<int, (Model Model, Func<Posterior, ChainDisagreement> Right, Func<Philox, double[][]>? Starts)> Build);

internal static class Names
{
    internal const int People = 40, Questions = 20;
    private const double LeastShare = 1e-4;

    internal static NutsOptions Options(int fit) => new((ulong)(1000 + fit)) { Warmup = 500, Draws = 1000, MaxDegreeOfParallelism = 1 };

    internal static IEnumerable<TestCase> Cases(string folder)
    {
        var mixture = Read(folder, "low_dim_gauss_mix");
        var radon = Read(folder, "radon_mn");
        var rats = Read(folder, "rats_data");
        var schools = Read(folder, "eight_schools");
        double[] y = Doubles(mixture, "y"), radonY = Doubles(radon, "log_radon"), floor = Doubles(radon, "floor_measure");
        int[] county = [.. Doubles(radon, "county_idx").Select(v => (int)v - 1)];
        return
        [
            new("free-labels", 20, _ => (Mixture(y), OrderedMeansAgree, null)),
            new("item-response", 20, Items),
            new("prior-conflict", 20, _ => (Conflict(), _ => ChainDisagreement.RowsDiffer, r => [.. Enumerable.Range(0, 4).Select(_ => new[] { -5 + 20 * r.NextDouble() })])),
            new("known-shares", 20, KnownShares),
            new("equal-clusters", 20, i => Clusters(i, 0.5)),
            new("unequal-clusters", 20, i => Clusters(i, 2.0 / 3)),
            new("nerve-cell", 10, i => (NerveCell(i), CFarFromTruth, null)),
            new("schools", 20, _ => (Schools(Doubles(schools, "y"), Doubles(schools, "sigma")), _ => ChainDisagreement.Unknown, null)),
            new("radon-slopes", 10, _ => (Radon(radonY, floor, county, false), _ => ChainDisagreement.Unknown, null)),
            new("radon-both", 10, _ => (Radon(radonY, floor, county, true), _ => ChainDisagreement.Unknown, null)),
            new("rats", 10, _ => (Rats(rats), _ => ChainDisagreement.Unknown, null)),
            new("two-prior-peaks", 20, _ => (OppositePeaks(), _ => ChainDisagreement.RowsAgree, null)),
        ];
    }

    private static JsonElement Read(string folder, string name) => JsonElement.Parse(File.ReadAllText(Path.Combine(folder, name + ".json")));

    private static double[] Doubles(JsonElement data, string name) => [.. data.GetProperty(name).EnumerateArray().Select(v => v.GetDouble())];

    private static double Z(Philox r) => NormalDistribution.Standard.Sample(r);

    private static double[] Fill(int n, Func<int, double> f) => [.. Enumerable.Range(0, n).Select(f)];

    private static double RHat(double[] v, Posterior fit) =>
        ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(v, [fit.Chains, fit.Draws])).RankNormalizedRHat;

    internal static double[] Means(double[] v, Posterior fit) => Fill(fit.Chains, c => v.AsSpan(c * fit.Draws, fit.Draws).ToArray().Average());

    // posteriordb, low_dim_gauss_mix_collapse.
    private static Model Mixture(double[] y)
    {
        var m = new Model();
        var mu = m.Parameter("mu", new Normal(0, 2), new Dimension("part", 2));
        var sigma = m.Parameter("sigma", new HalfNormal(2), new Dimension("part", 2));
        var theta = m.Parameter("theta", new Beta(5, 5));
        m.ObserveLogLikelihoods("y", LogAddExp(Log(theta) + new Normal(mu[0], sigma[0]).LogDensities(y), Log(1 - theta) + new Normal(mu[1], sigma[1]).LogDensities(y)),
            LikelihoodKind.Density, y);
        return m;
    }

    private static ChainDisagreement OrderedMeansAgree(Posterior fit)
    {
        double[] a = fit["mu"].Draws(0), b = fit["mu"].Draws(1), s = fit["sigma"].Draws(0), t = fit["sigma"].Draws(1), p = fit["theta"].Draws();
        var swap = Enumerable.Range(0, a.Length).Select(i => a[i] > b[i]).ToArray();
        double[][] all = [Fill(a.Length, i => Math.Min(a[i], b[i])), Fill(a.Length, i => Math.Max(a[i], b[i])), Fill(a.Length, i => swap[i] ? t[i] : s[i]),
            Fill(a.Length, i => swap[i] ? s[i] : t[i]), Fill(a.Length, i => swap[i] ? 1 - p[i] : p[i])];
        return all.All(v => RHat(v, fit) <= 1.1) ? ChainDisagreement.RowsAgree : ChainDisagreement.Unknown;
    }

    // Stan User's Guide, two-parameter item response, with discriminations that can take either sign.
    internal static (Model Model, double[] Ability, int[] Who, int[] What) ItemModel(int i)
    {
        var r = new Philox((ulong)(31_000_000 + i));
        double[] ability = Fill(People, _ => Z(r)), difficulty = Fill(Questions, _ => Z(r)), slope = Fill(Questions, _ => Math.Exp(0.5 * Z(r)));
        int[] who = [.. Enumerable.Range(0, People * Questions).Select(n => n / Questions)];
        int[] what = [.. Enumerable.Range(0, People * Questions).Select(n => n % Questions)];
        int[] y = [.. who.Zip(what, (j, k) => r.NextDouble() < Probability(slope[k], ability[j], difficulty[k]) ? 1 : 0)];
        var m = new Model();
        var alpha = m.Parameter("alpha", new Normal(0, 1), new Dimension("person", People));
        var beta = m.Parameter("beta", new Normal(0, 5), new Dimension("question", Questions));
        var delta = m.Parameter("delta", new Normal(0, 2), new Dimension("question", Questions));
        m.Observe("y", new Binomial(Logistic(delta[what] * (alpha[who] - beta[what]))), Response.Binomial(y, [.. y.Select(_ => 1)]));
        return (m, ability, who, what);
    }

    internal static double Probability(double slope, double ability, double difficulty) => 1 / (1 + Math.Exp(-slope * (ability - difficulty)));

    // The sign that makes the mean abilities of each chain match the simulated ones.
    internal static double[] Signs(Posterior fit, double[] ability)
    {
        var means = Enumerable.Range(0, People).Select(j => Means(fit["alpha"].Draws(j), fit)).ToArray();
        return Fill(fit.Chains, c => Math.Sign(means.Zip(ability, (v, truth) => v[c] * truth).Sum()));
    }

    private static (Model, Func<Posterior, ChainDisagreement>, Func<Philox, double[][]>?) Items(int i)
    {
        var (model, ability, _, _) = ItemModel(i);
        return (model, fit =>
        {
            var signs = Signs(fit, ability);
            var agree = from name in (string[])["alpha", "beta", "delta"]
                        from e in Enumerable.Range(0, fit[name].Length)
                        let v = fit[name].Draws(e)
                        select RHat(Fill(v.Length, d => v[d] * signs[d / fit.Draws]), fit) <= 1.1;
            return agree.All(a => a) ? ChainDisagreement.RowsAgree : ChainDisagreement.Unknown;
        }, null);
    }

    // McElreath, one observation of 0 against a prior around 10. By symmetry the two peaks have equal probability.
    private static Model Conflict()
    {
        var m = new Model();
        m.Observe("y", new StudentT(2, m.Parameter("mu", new StudentT(2, 10, 1)), 1), [0.0]);
        return m;
    }

    // Yao, Vehtari and Gelman, example ii.
    private static (Model, Func<Posterior, ChainDisagreement>, Func<Philox, double[][]>?) KnownShares(int i)
    {
        var r = new Philox((ulong)(32_000_000 + i));
        var y = Fill(30, _ => (r.NextDouble() < 2.0 / 3 ? 5 : -5) + Z(r));
        var m = new Model();
        var a = m.Parameter("mu1", new Normal(0, 100));
        var b = m.Parameter("mu2", new Normal(0, 100));
        m.ObserveLogLikelihoods("y", LogAddExp(Math.Log(2.0 / 3) + new Normal(a, 1).LogDensities(y), Math.Log(1.0 / 3) + new Normal(b, 1).LogDensities(y)), LikelihoodKind.Density, y);
        return (m, fit =>
        {
            // The probability of each side of the line mu1 = mu2, on a grid.
            const double Step = 0.04;
            var points = Fill(501, k => -10 + k * Step);
            var part = points.Select(p => y.Select(v => -0.5 * (v - p) * (v - p)).ToArray()).ToArray();
            var grid = Enumerable.Range(0, points.Length);
            double[] first = [.. grid.SelectMany(p => grid.Where(q => q < p).Select(q => Joint(p, q)))];
            double[] second = [.. grid.SelectMany(p => grid.Where(q => q > p).Select(q => Joint(p, q)))];
            return Share(LogSum(first) - LogSum(second), Means(fit["mu1"].Draws(), fit).Zip(Means(fit["mu2"].Draws(), fit), (p, q) => p > q));

            double Joint(int p, int q)
            {
                var sum = -(points[p] * points[p] + points[q] * points[q]) / 2e4;
                for (var n = 0; n < y.Length; n++)
                {
                    double u = Math.Log(2) + part[p][n], w = part[q][n];
                    sum += Math.Max(u, w) + Math.Log(1 + Math.Exp(-Math.Abs(u - w)));
                }

                return sum;
            }
        }, null);
    }

    // The same, examples iii and iv.
    private static (Model, Func<Posterior, ChainDisagreement>, Func<Philox, double[][]>?) Clusters(int i, double share)
    {
        var r = new Philox((ulong)((share == 0.5 ? 33_000_000 : 34_000_000) + i));
        var y = Fill(100, _ => (r.NextDouble() < share ? 10 : -10) + Math.Tan(Math.PI * (r.NextDouble() - 0.5)));
        var m = new Model();
        m.Observe("y", new StudentT(1, m.Parameter("mu", new Normal(0, 100)), 1), y);
        return (m, fit =>
        {
            var points = Fill(6001, k => -15 + k * 0.005);
            var log = points.Select(p => -p * p / 2e4 - y.Sum(v => Math.Log(1 + (v - p) * (v - p)))).ToArray();
            var cut = Enumerable.Range(0, points.Length).Where(k => Math.Abs(points[k]) < 8).MinBy(k => log[k]);
            return Share(LogSum(log[cut..]) - LogSum(log[..cut]), Means(fit["mu"].Draws(), fit).Select(v => v > points[cut]));
        }, null);
    }

    private static double LogSum(double[] v)
    {
        var top = v.Max();
        return top + Math.Log(v.Sum(x => Math.Exp(x - top)));
    }

    // The first argument is the log of the odds of the first region. A chain in a region with too small a share is stuck.
    private static ChainDisagreement Share(double logOdds, IEnumerable<bool> inFirst)
    {
        var used = inFirst.Distinct().ToArray();
        return used.Any(first => (first ? logOdds : -logOdds) < Math.Log(LeastShare)) ? ChainDisagreement.Stuck
            : used.Length == 2 ? ChainDisagreement.RowsDiffer : ChainDisagreement.Unknown;
    }

    // Yang, Wong and Kou: the FitzHugh-Nagumo equations with a = b = 0.2 and c = 3, seen at 0, 0.5, ..., 20 with a noise of 0.2.
    private static Model NerveCell(int i)
    {
        const double Between = 0.5;
        const int Steps = 4, Fine = 100;
        var r = new Philox((ulong)(35_000_000 + i));
        double x = -1, z = 1;
        List<double> y = [];
        for (var t = 0; t <= 40; t++)
        {
            for (var s = 0; t > 0 && s < Fine; s++)
            {
                (x, z) = Step(x, z, Between / Fine, (v, w) => 3 * (v - v * v * v / 3 + w), (v, w) => -(v - 0.2 + 0.2 * w) / 3, (p, h, q) => p + h * q);
            }

            y.AddRange([x + 0.2 * Z(r), z + 0.2 * Z(r)]);
        }

        var m = new Model();
        Expr a = m.Parameter("a", new Normal(0, 1)), b = m.Parameter("b", new Normal(0, 1)), c = m.Parameter("c", new HalfNormal(5));
        Expr voltage = Expr.Constant([-1.0]), recovery = Expr.Constant([1.0]);
        List<Expr> seen = [voltage, recovery];
        for (var t = 1; t <= 40; t++)
        {
            for (var s = 0; s < Steps; s++)
            {
                (voltage, recovery) = Step(voltage, recovery, Between / Steps, (v, w) => c * (v - v * v * v / 3 + w), (v, w) => -(v - a + b * w) / c, (p, h, q) => p + h * q);
            }

            seen.AddRange([voltage, recovery]);
        }

        m.Observe("y", new Normal(Concat([.. seen]), 0.2), [.. y]);
        return m;
    }

    private static ChainDisagreement CFarFromTruth(Posterior fit) =>
        Means(fit["c"].Draws(), fit).Any(c => Math.Abs(c - 3) > 0.5) ? ChainDisagreement.Stuck : ChainDisagreement.Unknown;

    // One step of the classical fourth-order Runge-Kutta method.
    private static (T, T) Step<T>(T v, T w, double h, Func<T, T, T> dv, Func<T, T, T> dw, Func<T, double, T, T> add)
    {
        var (a, b) = (dv(v, w), dw(v, w));
        var (c, d) = (dv(add(v, h / 2, a), add(w, h / 2, b)), dw(add(v, h / 2, a), add(w, h / 2, b)));
        var (e, f) = (dv(add(v, h / 2, c), add(w, h / 2, d)), dw(add(v, h / 2, c), add(w, h / 2, d)));
        var (k, l) = (dv(add(v, h, e), add(w, h, f)), dw(add(v, h, e), add(w, h, f)));
        return (add(add(add(add(v, h / 6, a), h / 3, c), h / 3, e), h / 6, k), add(add(add(add(w, h / 6, b), h / 3, d), h / 3, f), h / 6, l));
    }

    // posteriordb, eight_schools_centered.
    private static Model Schools(double[] y, double[] error)
    {
        var m = new Model();
        var mu = m.Parameter("mu", new Normal(0, 5));
        var theta = m.Parameter("theta", new Normal(mu, m.Parameter("tau", new HalfStudentT(1, 5))), new Dimension("school", y.Length));
        m.Observe("y", new Normal(theta, Expr.Constant(error)), y);
        return m;
    }

    // posteriordb, radon_variable_slope_centered and radon_variable_intercept_slope_centered.
    private static Model Radon(double[] y, double[] floor, int[] county, bool intercepts)
    {
        var m = new Model();
        var counties = new Dimension("county", county.Max() + 1);
        var noise = m.Parameter("sigma_y", new HalfNormal(1));
        var slopes = m.Parameter("beta", new Normal(m.Parameter("mu_beta", new Normal(0, 10)), m.Parameter("sigma_beta", new HalfNormal(1))), counties);
        Expr level = intercepts ? m.Parameter("alpha", new Normal(m.Parameter("mu_alpha", new Normal(0, 10)), m.Parameter("sigma_alpha", new HalfNormal(1))), counties)[county]
            : m.Parameter("alpha", new Normal(0, 10));
        m.Observe("y", new Normal(level + slopes[county] * Expr.Constant(floor), noise), y);
        return m;
    }

    // posteriordb, rats_model.
    private static Model Rats(JsonElement data)
    {
        int[] rat = [.. Doubles(data, "rat").Select(v => (int)v - 1)];
        var center = data.GetProperty("xbar").GetDouble();
        var m = new Model();
        var each = new Dimension("rat", rat.Max() + 1);
        var alpha = m.Parameter("alpha", new Normal(m.Parameter("mu_alpha", new Normal(0, 100)), m.Parameter("sigma_alpha", new HalfNormal(100))), each);
        var beta = m.Parameter("beta", new Normal(m.Parameter("mu_beta", new Normal(0, 100)), m.Parameter("sigma_beta", new HalfNormal(100))), each);
        m.Observe("y", new Normal(alpha[rat] + beta[rat] * Expr.Constant([.. Doubles(data, "x").Select(x => x - center)]), m.Parameter("sigma_y", new HalfNormal(100))), Doubles(data, "y"));
        return m;
    }

    // From the trial: one observation of zero, and a prior with a peak on each side of it.
    private static Model OppositePeaks()
    {
        var peaks = new CustomDistribution("Two peaks", DistributionSupport.Real, [],
            (x, _) => LogAddExp(-2 * (x + 4) * (x + 4), -2 * (x - 4) * (x - 4)) - 0.5 * Math.Log(2 * Math.PI),
            (_, rng) => (NormalDistribution.Standard.Sample(rng) < 0 ? -4 : 4) + 0.5 * NormalDistribution.Standard.Sample(rng));
        var m = new Model();
        m.Observe("y", new Normal(m.Parameter("mu", peaks), 2), [0.0]);
        return m;
    }
}

/// <summary>
/// Climbs from the mean of each chain to the nearest peak of the posterior density, after each chain takes the sign that matches
/// the simulated abilities. We wrote this after the test, to see why the item-response fits got another name than expected.
/// </summary>
internal static class Peaks
{
    private const int Length = Names.People + 2 * Names.Questions;

    internal static void Write(TextWriter output)
    {
        var lines = new string[20];
        Parallel.For(1, lines.Length + 1, i => lines[i - 1] = Describe(i));
        output.WriteLine("fit,peaks,probabilityDifference,logHeights,logShares,largestSlope");
        Array.ForEach(lines, output.WriteLine);
    }

    private static string Describe(int i)
    {
        var (model, ability, who, what) = Names.ItemModel(i);
        var compiled = model.Compile();
        var fit = NutsSampler.Sample(compiled, Names.Options(i)).ToPosterior();
        var signs = Names.Signs(fit, ability);
        double[][] means = [.. from name in (string[])["alpha", "beta", "delta"]
                               from e in Enumerable.Range(0, fit[name].Length)
                               select Names.Means(fit[name].Draws(e), fit)];
        var peaks = signs.Select((sign, chain) => Climb(compiled, [.. means.Select(v => v[chain] * sign)])).ToArray();
        List<double[]> distinct = [];
        foreach (var peak in peaks)
        {
            if (distinct.TrueForAll(other => Largest(other, peak.Position) > 0.01))
            {
                distinct.Add(peak.Position);
            }
        }

        // The chance of a right answer for each person and question at each peak.
        var chances = distinct.ConvertAll(x => who.Zip(what, (j, k) =>
            Names.Probability(x[Names.People + Names.Questions + k], x[j], x[Names.People + k])).ToArray());
        var difference = chances.Max(a => chances.Max(b => Largest(a, b)));
        double height = peaks.Max(p => p.LogDensity), share = peaks.Max(p => p.LogShare);
        return $"{i},{distinct.Count},{difference:F2},{string.Join(' ', peaks.Select(p => $"{p.LogDensity - height:F1}"))},"
            + $"{string.Join(' ', peaks.Select(p => $"{p.LogShare - share:F1}"))},{peaks.Max(p => p.Slope):E1}";
    }

    private static double Largest(double[] a, double[] b) => a.Zip(b, (p, q) => Math.Abs(p - q)).Max();

    // Newton's method, with a multiple of the identity that shrinks after each step uphill. The share comes from a normal
    // approximation at the peak, so it is not exact.
    private static (double[] Position, double LogDensity, double LogShare, double Slope) Climb(CompiledModel model, double[] x)
    {
        var slope = new double[Length];
        var height = model.Evaluate(x, slope);
        var curvature = Curvature(model, x);
        var damping = 1.0;
        for (var step = 0; step < 400 && Norm(slope) > 1e-7; step++)
        {
            if (Factor(curvature, damping) is { } factor)
            {
                var move = Solve(factor, slope);
                double[] next = [.. x.Zip(move, (p, q) => p + q)];
                var nextSlope = new double[Length];
                var nextHeight = model.Evaluate(next, nextSlope);
                if (nextHeight > height - 1e-11)
                {
                    (x, slope, height) = (next, nextSlope, nextHeight);
                    curvature = Curvature(model, x);
                    damping = damping < 1e-8 ? 0 : damping / 5;
                    continue;
                }
            }

            damping = Math.Max(damping * 4, 1e-6);
        }

        var root = Factor(curvature, 0) ?? throw new InvalidOperationException("The search did not reach a peak.");
        return (x, height, height - Enumerable.Range(0, Length).Sum(k => Math.Log(root[k][k])), Norm(slope));
    }

    private static double Norm(double[] v) => Math.Sqrt(v.Sum(x => x * x));

    // The negative second derivatives, from differences of the exact first ones.
    private static double[][] Curvature(CompiledModel model, double[] x)
    {
        const double Step = 1e-5;
        var result = CreateSquare();
        double[] above = new double[Length], below = new double[Length];
        for (var i = 0; i < Length; i++)
        {
            double[] moved = [.. x];
            moved[i] += Step;
            model.Evaluate(moved, above);
            moved[i] -= 2 * Step;
            model.Evaluate(moved, below);
            for (var j = 0; j < Length; j++)
            {
                var half = (below[j] - above[j]) / (4 * Step);
                result[i][j] += half;
                result[j][i] += half;
            }
        }

        return result;
    }

    private static double[][] CreateSquare() => [.. Enumerable.Range(0, Length).Select(_ => new double[Length])];

    // The Cholesky factor, or null if the matrix is not positive definite.
    private static double[][]? Factor(double[][] matrix, double damping)
    {
        var root = CreateSquare();
        for (var i = 0; i < Length; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var sum = matrix[i][j] + (i == j ? damping : 0);
                for (var k = 0; k < j; k++)
                {
                    sum -= root[i][k] * root[j][k];
                }

                if (i == j && sum <= 0)
                {
                    return null;
                }

                root[i][j] = i == j ? Math.Sqrt(sum) : sum / root[j][j];
            }
        }

        return root;
    }

    private static double[] Solve(double[][] root, double[] right)
    {
        double[] x = [.. right];
        for (var i = 0; i < Length; i++)
        {
            for (var k = 0; k < i; k++)
            {
                x[i] -= root[i][k] * x[k];
            }

            x[i] /= root[i][i];
        }

        for (var i = Length - 1; i >= 0; i--)
        {
            for (var k = i + 1; k < Length; k++)
            {
                x[i] -= root[k][i] * x[k];
            }

            x[i] /= root[i][i];
        }

        return x;
    }
}
