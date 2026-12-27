// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics.Tensors;
using Axiotypic.Bayesian;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

// The conditions in docs/statistical-modelling-plan.md for leaving NetMC, and the two functions for curves in
// bayesian/Move-from-NetMC.md. Two batches of counts update a beta prior, and arithmetic by hand gives the exact answers.
// NetMC wrote the files.

// bayesian/eng/README.md explains how these limits were chosen before the first run. If a check fails, look for the
// cause. Another seed would hide it.
const double StandardErrors = 4;
const double LeastEffectiveSampleSize = 8000;
const double LargestRHat = 1.01;
const ulong SamplingSeed = 20261227;
const ulong RefitSeed = 20261228;
const ulong SimulationSeed = 20261229;

// A log weight is a sum of two logarithms times at most 10, so this absolute tolerance allows for rounding only.
const double Tolerance = 1e-10;

// Print the seeds first, so that they also show if the library itself throws.
Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
    $"seeds: {SamplingSeed} for the prior, {RefitSeed} for the refit and {SimulationSeed} for the simulation"));

var updated = CheckUpdates();
CheckPredictions(updated);
CheckFiles();
CheckSavedCurve();
CheckImportedCurve();

// Three successes in ten turn Beta(2, 2) into Beta(5, 9). Seven more in ten give Beta(12, 12).
static UpdatedPosterior CheckUpdates()
{
    var options = new NutsOptions(SamplingSeed) { Chains = 4, Warmup = 1000, Draws = 20_000 };
    var prior = new Model();
    prior.Parameter("p", new Beta(2, 2));
    var original = Fit(prior, options);
    var first = Observe(original, 3);
    var second = Observe(first, 7);
    Moments("first update", first, new BetaMoments(5, 9));
    Moments("second update", second, new BetaMoments(12, 12));
    CheckRatios("first update", first["p"], first.RawLogWeights(), 3, 7);
    CheckRatios("second update", second["p"], second.RawLogWeights(), 10, 10);

    // Another program can make the second update from a file.
    var restarted = Observe(Reload(first), 7);
    Same("draws after a restart", second["p"].Draws(), restarted["p"].Draws());
    Same("weights after a restart", second.Weights(), restarted.Weights());

    var joint = new Model();
    var p = joint.Parameter("p", new Beta(2, 2));
    joint.Observe("first", new Binomial(p), Response.Binomial([3], 10));
    joint.Observe("second", new Binomial(p), Response.Binomial([7], 10));
    var refit = Fit(joint, options with { Seed = RefitSeed });
    Moments("refit", refit, new BetaMoments(12, 12));

    // Two independent estimates differ by √2 times the error of one.
    var bound = StandardErrors * 0.1 * Math.Sqrt(2 / LeastEffectiveSampleSize);
    Near("difference of the second update from the refit", bound, 0, second["p"].Summary().Mean - refit["p"].Summary().Mean);
    return second;
}

// In 20 trials the expected count is 20p. Its variance is 400 × 0.01 = 4. A simulated count also varies around it, by
// 20 (0.25 − 0.01) = 4.8 on average.
static void CheckPredictions(UpdatedPosterior posterior)
{
    var exact = new BetaMoments(12, 12);
    var next = posterior.BeginUpdate();
    next.Outcome("future", new Binomial(next.Fitted("p")), trials: [20]);
    var expected = next.PredictExpectedResponse(posterior)["future"].ByChain();
    var simulated = next.Simulate(posterior, SimulationSeed)["future"].ByChain();

    // The chance of k successes, from which the exact spread of each square follows.
    var chances = Enumerable.Range(0, 21).Select(k => Choose(20, k) * exact.Expect(k, 20 - k)).ToArray();
    double Power(int power) => chances.Select((chance, k) => chance * Math.Pow(k - 10, power)).Sum();
    Near("sum of the chances", Tolerance, 1, Power(0));
    Near("exact variance of a count", Tolerance, 8.8, Power(2));

    var weights = posterior.Weights();
    Average("mean of the simulated count", simulated, weights, 10, Math.Sqrt(8.8));
    Average("variance of the expected count", Squares(expected, 10), weights, 4, 400 * exact.DeviationOfSquare);
    Average("variance of the simulated count", Squares(simulated, 10), weights, 8.8, Math.Sqrt(Power(4) - (8.8 * 8.8)));

    // Each count must belong to the draw with the same indices. For n trials, the fourth central moment of a binomial
    // count is npq (1 + 3 (n − 2) pq), with q = 1 − p.
    var fourth = (20 * exact.Expect(1, 1)) + (20 * 3 * 18 * exact.Expect(2, 2));
    var noise = simulated.Zip(expected, (left, right) =>
        left.Zip(right, (count, mean) => (count - mean) * (count - mean)).ToArray()).ToArray();
    Average("variance of the count about the mean of its draw", noise, weights, 4.8, Math.Sqrt(fourth - (4.8 * 4.8)));
}

// What the files hold is known from the tests of NetMC. Its baseline describes each one.
static void CheckFiles()
{
    var original = Import("original");
    var weighted = Import("weighted");
    var trimmed = Import("trimmed");
    var few = Import("moved");
    var many = Import("moved-256");
    Same("updates and moves in the files", new (uint, int)[] { (0, 0), (1, 0), (1, 0), (1, 10), (1, 256) },
        [.. new[] { original, weighted, trimmed, few, many }.Select(draws => (draws.UpdateCount, draws.MoveCount))]);
    Same("first draw", [0.8254381805567452], [original["p"].Draws()[0]]);
    Same("variables after trimming", ["p"], [.. trimmed.Variables.Select(variable => variable.Name)]);
    foreach (var draws in new[] { weighted, trimmed })
    {
        Same("draws of p", original["p"].Draws(), draws["p"].Draws());
        CheckRatios("weights in a file", draws["p"], draws.RawLogWeights(), 3, 7);
        var next = Observe(draws, 7);
        CheckRatios("weights after the next update", next["p"], next.RawLogWeights(), 10, 10);
    }

    // Ten moves leave the two chains apart, and R-hat must say so.
    if (!(few["level"].Summary().RHat > 1.1) || !(many["level"].Summary().RHat < 1.01))
    {
        throw new InvalidOperationException("files: R-hat must warn after 10 moves and not after 256.");
    }

    Console.WriteLine("files: read all five");
}

// A file cannot hold the coefficients of a curve that this library fitted, because it has no place for their basis. It
// can hold a calculated copy, and the program that reads it must know the basis.
static void CheckSavedCurve()
{
    double[] inputs = [0, 2, 2, 4, 5, 7, 9, 10];
    double[] later = [1, 3, 6];
    var basis = new HilbertSpaceBasis(center: 5, halfWidth: 19, count: 16);
    var model = new Model();
    var trend = model.ApproximateGaussianProcess("trend", inputs, basis, lengthScale: 4, variance: 1);
    model.Observe("y", new Normal(trend.Values, 0.5), [0, 0.2, 0.1, 0.9, 1.4, 1.2, 0.3, -0.2]);
    model.Deterministic("waves", 1 * trend.Coefficients);
    model.Deterministic("expected", trend.At(later));
    var fit = model.Sample(new NutsOptions(SamplingSeed) { Draws = 100 });

    var next = Reload(fit.Keep("waves", "expected")).BeginUpdate();
    next.Retain("expected");
    next.Deterministic("curve", CurveAt(basis, later, next.Fitted("waves")));
    SameCurve("curve from a file", next.Update());
}

// The file has the values that NetMC calculated at three inputs. Its model had a length scale of 3.
static void CheckImportedCurve()
{
    var imported = Read("curve");
    var next = imported.BeginUpdate();
    next.Deterministic("expected", next.Fitted("at"));
    var basis = imported["curve weights"].CurveBasis!;
    next.Deterministic("curve", ImportedCurve(next, "curve", basis, 3, next.Fitted("amplitude"), [1, 5, 9]));
    SameCurve("curve from NetMC", next.Update());
}

static void SameCurve(string name, UpdatedPosterior draws)
{
    for (var i = 0; i < draws["expected"].Length; i++)
    {
        foreach (var (expected, actual) in draws["expected"].Draws(i).Zip(draws["curve"].Draws(i)))
        {
            Check($"{name}, value {i}", 1e-12, expected, actual);
        }
    }

    Console.WriteLine($"{name}: every value matches");
}

// Adds up the functions of the basis, each times its coefficient.
static Expr CurveAt(HilbertSpaceBasis basis, double[] inputs, Expr coefficients)
{
    nint[] shape = [inputs.Length, basis.Count];
    var values = new double[inputs.Length * basis.Count];
    basis.Evaluate(inputs, new TensorSpan<double>(values, shape));
    return Functions.Dot(new ReadOnlyTensorSpan<double>(values, shape), coefficients);
}

static Expr ImportedCurve(
    UpdateModel update, string name, HilbertSpaceBasis basis, Expr length, Expr height, double[] inputs)
{
    var frequencies = Enumerable.Range(1, basis.Count).Select(j => j * Math.PI / (2 * basis.HalfWidth)).ToArray();
    var scaled = length * Expr.Constant(frequencies);
    var spread = height * Functions.Exp(
        (0.25 * Math.Log(2 * Math.PI)) + (0.5 * Functions.Log(length)) - (0.25 * scaled * scaled));
    return CurveAt(basis, inputs, spread * update.Fitted(name + " weights"));
}

static Posterior Fit(Model model, NutsOptions options)
{
    var fit = model.Sample(options);
    var rHat = ChainDiagnostics.SplitRHat(fit["p"].ByChain());
    if (fit.Divergences != 0 || fit.MaximumDepthHits != 0 || !(rHat <= LargestRHat))
    {
        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
            $"sampler: found {fit.Divergences} divergences, {fit.MaximumDepthHits} depth limits and an R-hat of {rHat:R}."));
    }

    return fit;
}

static UpdatedPosterior Observe(ParameterDraws source, int successes)
{
    var batch = source.BeginUpdate();
    batch.Observe("hits", new Binomial(batch.Retain("p")), Response.Binomial([successes], 10));
    return batch.Update();
}

// Converts a file from NetMC. The next update of the converted file must be the same, bit for bit.
static ImportedPosterior Import(string name)
{
    var imported = Read(name);
    var converted = Reload(imported);
    if ((imported.Chains, imported.Draws, imported.Seed) != (2, 32, 1ul))
    {
        throw new InvalidOperationException($"files: '{name}' must hold 2 chains of 32 draws with seed 1.");
    }

    foreach (var variable in imported.Variables)
    {
        Same($"converted {name}", variable.Draws(), converted[variable.Name].Draws());
    }

    var (expected, actual) = (Observe(imported, 7), Observe(converted, 7));
    Same($"update of the converted {name}", expected["p"].Draws(), actual["p"].Draws());
    Same($"weights of the converted {name}", expected.Weights(), actual.Weights());
    return converted;
}

static ImportedPosterior Read(string name)
{
    using var file = typeof(Program).Assembly.GetManifestResourceStream(name + ".json")
        ?? throw new InvalidOperationException($"files: found no '{name}'.");
    return ImportedPosterior.FromNetMC(file, PhiloxStreams.Scheme);
}

static TDraws Reload<TDraws>(TDraws draws) where TDraws : ParameterDraws
{
    using var file = new MemoryStream();
    draws.Save(file);
    file.Position = 0;
    return ParameterDraws.Load<TDraws>(file);
}

// A constant added to every raw log weight has no effect, so compare differences from the first draw.
static void CheckRatios(string name, VariableDraws draws, ReadOnlyTensorSpan<double> raw, int successes, int failures)
{
    var actual = new double[checked((int)raw.FlattenedLength)];
    raw.FlattenTo(actual);
    var expected = draws.Draws().Select(p => (successes * Math.Log(p)) + (failures * Math.Log(1 - p))).ToArray();
    for (var i = 1; i < expected.Length; i++)
    {
        Check($"{name}, log weight {i}", Tolerance, expected[i] - expected[0], actual[i] - actual[0]);
    }

    Console.WriteLine($"{name}: every log weight matches the likelihood");
}

static void Moments(string name, DrawSet draws, BetaMoments exact)
{
    var values = draws["p"].ByChain();
    var weights = draws.Weights();
    Average($"mean, {name}", values, weights, exact.Mean, Math.Sqrt(exact.Variance));
    Average($"variance, {name}", Squares(values, exact.Mean), weights, exact.Variance, exact.DeviationOfSquare);
}

static double[][] Squares(IReadOnlyList<double[]> chains, double mean) =>
    [.. chains.Select(chain => chain.Select(value => (value - mean) * (value - mean)).ToArray())];

// Checks a weighted average over all draws. The bound uses the exact standard deviation and the least effective sample
// size, so it does not depend on the draws.
static void Average(string name, IReadOnlyList<double[]> chains, double[] weights, double expected, double deviation)
{
    var size = ChainDiagnostics.EffectiveSampleSize(chains, [.. weights.Chunk(chains[0].Length)]);
    if (!(size >= LeastEffectiveSampleSize))
    {
        throw new InvalidOperationException($"{name}: found {size:R} effective draws.");
    }

    var actual = chains.SelectMany(chain => chain).Zip(weights, (value, weight) => value * weight).Sum();
    Near(name, StandardErrors * deviation / Math.Sqrt(LeastEffectiveSampleSize), expected, actual);
}

static void Near(string name, double bound, double expected, double actual)
{
    Check(name, bound, expected, actual);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {actual:F5} is within {bound:G2} of {expected:F5}"));
}

static void Check(string name, double bound, double expected, double actual)
{
    // The comparison is false for NaN, so NaN fails too.
    if (!(Math.Abs(actual - expected) <= bound))
    {
        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
            $"{name}: expected a value within {bound:R} of {expected:R}, found {actual:R}."));
    }
}

static void Same<T>(string name, T[] expected, T[] actual)
{
    if (!expected.SequenceEqual(actual))
    {
        throw new InvalidOperationException($"{name}: the values differ.");
    }
}

static double Choose(int n, int k) => Enumerable.Range(1, k).Aggregate(1d, (ways, i) => ways * (n - k + i) / i);

/// <summary>The exact moments of Beta(a, b).</summary>
internal sealed record BetaMoments(double A, double B)
{
    public double Mean => Expect(1, 0);

    public double Variance => Expect(2, 0) - (Mean * Mean);

    /// <summary>Gets the standard deviation of the squared distance from the mean.</summary>
    public double DeviationOfSquare
    {
        get
        {
            var fourth = Expect(4, 0) - (4 * Mean * Expect(3, 0)) + (6 * Mean * Mean * Expect(2, 0)) - (3 * Math.Pow(Mean, 4));
            return Math.Sqrt(fourth - (Variance * Variance));
        }
    }

    /// <summary>The mean of p^i (1 − p)^j, which is a ratio of products.</summary>
    public double Expect(int i, int j)
    {
        var product = 1d;
        for (var k = 0; k < i + j; k++)
        {
            product *= (k < i ? A + k : B + k - i) / (A + B + k);
        }

        return product;
    }
}
