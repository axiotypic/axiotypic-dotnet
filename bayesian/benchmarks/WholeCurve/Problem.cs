// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian.WholeCurve;

/// <summary>One simulated data set, and a model of it in one of the two forms.</summary>
/// <param name="Model">The model. Both forms give the same names to the same quantities.</param>
/// <param name="Line">The level, and the slope if there is one.</param>
/// <param name="Rest">The scales and the other values that no group owns, and the weights of the curve.</param>
internal sealed record Problem(Model Model, string[] Line, string[] Rest)
{
    internal const string Present = "present";
    internal const string Whole = "whole";

    // The level and the slope of the whole curve: the values that the whole-curve form samples. The present form derives them.
    internal const string WholeLevel = "whole level";
    internal const string WholeSlope = "whole slope";

    internal static readonly string[] Forms = [Present, Whole];

    internal static readonly string[] Names =
        ["guide", "level", "narrow-10", "yes-10", "yes-100", "line-100", "line-1000", "short", "long", "counts", "sample", "growth"];

    internal static bool HasSlope(string name) => name is not ("guide" or "level");

    internal static ulong MainSeeds(string name) => name == "growth" ? 10UL : 20UL;

    /// <summary>Every quantity that the checks cover. It is the same list for both forms.</summary>
    internal string[] Checked => [.. Line, .. Rest];

    internal static Problem Create(string name, string form, ulong seed)
    {
        var random = new Philox((int)seed, (uint)Array.IndexOf(Names, name) + 1);
        return name switch
        {
            "guide" => LevelOnly(form, seed, [0, 2, 2, 4, 5, 7, 9, 10]),
            "level" => LevelOnly(form, seed, Inputs(200, () => 10 * random.NextDouble())),
            "narrow-10" => Answers(form, seed, Inputs(10, Between), 1, 0.2),
            "yes-10" => Answers(form, seed, Inputs(10, Between), 0.4, 1),
            "yes-100" => Answers(form, seed, Inputs(100, Between), 0.4, 1),
            "line-100" => Measurements(form, seed, Inputs(100, Between), 0.4),
            "line-1000" => Measurements(form, seed, Inputs(1000, Between), 0.4),
            "short" => Measurements(form, seed, Inputs(300, Between), 0.1),
            "long" => Measurements(form, seed, Inputs(300, Between), 1),
            "counts" => Counts(form, seed, Inputs(200, () => -Math.Log(1 - (random.NextDouble() * (1 - Math.Exp(-4)))))),
            "sample" => GrowthCurve(form, (int)seed),
            "growth" => ManyGroups(form, random),
            _ => throw new ArgumentException($"There is no model named '{name}'.", nameof(name)),
        };

        double Between() => (2 * random.NextDouble()) - 1;
    }

    private static double[] Inputs(int rows, Func<double> next) => [.. Enumerable.Range(0, rows).Select(_ => next())];

    // The example in Curves.md, or the same model with more rows. Each row counts the successes in ten trials.
    private static Problem LevelOnly(string form, ulong seed, double[] age) => FromPrior(form, seed, age.Length, (model, shape, counts) =>
    {
        var trend = Curve(model, age, 0, 10, 2.5);
        var height = Functions.Sum(trend) / age.Length;
        var level = shape == Whole
            ? model.Deterministic("level", model.Parameter(WholeLevel, new Normal(height, 1.5)) - height)
            : model.Parameter("level", new Normal(0, 1.5));
        if (shape == Present)
        {
            model.Deterministic(WholeLevel, level + height);
        }

        model.Observe("y", new Binomial(Functions.Logistic(level + trend)), Response.Binomial([.. counts.Select(count => (int)count)], 10));
        return new(model, ["level"], ["length", "sd", "trend.z"]);
    });

    // One yes or no answer for each row, which says little if there are few rows. A narrow prior for the level and the slope then
    // fixes them more closely than the data fix the whole curve.
    private static Problem Answers(string form, ulong seed, double[] x, double shortest, double priorSd) => FromPrior(form, seed, x.Length, (model, shape, answers) =>
    {
        var trend = Curve(model, x, -1, 1, shortest);
        var (level, slope) = Straight(model, shape, x, trend, (0, priorSd), (0, priorSd));
        model.Observe("y", new Binomial(Functions.Logistic(level + (slope * Expr.Constant(x)) + trend)),
            Response.Bernoulli([.. answers.Select(answer => (int)answer)]));
        return new(model, ["level", "slope"], ["length", "sd", "trend.z"]);
    });

    // Measurements with normal noise around a level, a slope and a curve.
    private static Problem Measurements(string form, ulong seed, double[] x, double shortest) => FromPrior(form, seed, x.Length, (model, shape, y) =>
    {
        var trend = Curve(model, x, -1, 1, shortest);
        var (level, slope) = Straight(model, shape, x, trend, (0, 1), (0, 1));
        var noise = model.Parameter("noise", new HalfNormal(1));
        model.Observe("y", new Normal(level + (slope * Expr.Constant(x)) + trend, noise), y);
        return new(model, ["level", "slope"], ["length", "sd", "noise", "trend.z"]);
    });

    // Counts at inputs that crowd together at one end. A row with a high rate says more about the curve than another, but the
    // line of the whole-curve form gives every row the same weight.
    private static Problem Counts(string form, ulong seed, double[] x) => FromPrior(form, seed, x.Length, (model, shape, counts) =>
    {
        var trend = Curve(model, x, 0, 4, 0.8);
        var (level, slope) = Straight(model, shape, x, trend, (1, 1), (0, 0.3));
        model.Observe("y", new Poisson(Functions.Exp(level + (slope * Expr.Constant(x)) + trend)),
            Response.Poisson([.. counts.Select(count => (int)count)]));
        return new(model, ["level", "slope"], ["length", "sd", "trend.z"]);
    });

    // The model and the data of the GrowthCurve sample. Seed 1 gives the data of the sample itself. Its priors describe the
    // ends of the line as shares, so the whole-curve form moves two beta distributions on the scale of the log odds.
    private static Problem GrowthCurve(string form, int seed)
    {
        const int Questions = 60;
        var random = new Random(seed);
#pragma warning disable CA5394 // A seeded System.Random stream makes the synthetic data. It is not used for security.
        double[] ages = [.. Enumerable.Range(0, 300).Select(_ => (double)random.Next(24, 97))];
        int[] scores = [.. ages.Select(age => Score(1 / (1 + Math.Exp(3 - (0.065 * (age - 24)) - (0.6 * Math.Sin((age - 24) / 14)))), 12))];

        int Score(double share, double size)
        {
            var correct = 0;
            for (var asked = 0; asked < Questions; asked++)
            {
                if (random.NextDouble() < ((share * size) + correct) / (size + asked))
                {
                    correct++;
                }
            }

            return correct;
        }
#pragma warning restore CA5394

        var model = new Model();
        var position = model.Parameter("position", new Beta(3, 3));
        var amplitude = model.Parameter("amplitude", new HalfNormal(0.5));
        var departure = model.ApproximateGaussianProcess("departure", ages, new HilbertSpaceBasis(60, 128, 28), 8 + (32 * position),
            amplitude * amplitude).Values;
        var line = LineThrough(ages, departure);
        var start = LogOdds("early", 2, 10, 110, line.Height + (24 * line.Tilt));
        var end = LogOdds("late", 5, 2, 30, line.Height + (96 * line.Tilt));
        var slope = model.Deterministic("slope", (end - start) / 72);
        model.Deterministic("level", start);
        model.Deterministic(WholeLevel, start + line.Height + (24 * line.Tilt));
        model.Deterministic(WholeSlope, slope + line.Tilt);
        var concentration = model.Parameter("concentration", new LogNormal(Math.Log(10), 1));
        var logOdds = start + (slope * (Expr.Constant(ages) - 24)) + departure;
        model.Observe("score", new BetaBinomial(Functions.Logistic(logOdds) * concentration, Functions.Logistic(-logOdds) * concentration),
            Response.Binomial(scores, Questions));

        return new(model, ["level", "slope"],
            ["late", "position", "amplitude", "concentration", "departure.z"]);

        Expr LogOdds(string name, double successes, double failures, double scale, Expr shift)
        {
            if (form == Present)
            {
                var share = model.Parameter(name, new Beta(successes, failures));
                model.Deterministic("whole " + name, Functions.Log(share) - Functions.Log(1 - share) + shift);
                return Functions.Log(share) - Functions.Log(1 - share);
            }

            // The density of the log odds v of a share with a beta distribution is scale * p^successes * (1 - p)^failures, where p is
            // the share. The scale is one over the beta function.
            var whole = model.Parameter("whole " + name, new CustomDistribution("shifted log odds of a share", DistributionSupport.Real, [shift],
                (value, inputs) => Math.Log(scale) + (successes * Functions.LogLogistic(value - inputs[0])) + (failures * Functions.LogLogistic(inputs[0] - value))));
            model.Deterministic(name, Functions.Logistic(whole - shift));
            return whole - shift;
        }
    }

    // The growth model of the ManyGroups study with about 475 groups and 980 parameters, and new data for each seed.
    private static Problem ManyGroups(string form, Philox random)
    {
        const int Labels = 500;
        const int Rows = 3 * Labels;
        const int Trials = 800;
        int[] drawn = [.. Enumerable.Range(0, Rows).Select(_ => random.NextInt32(Labels))];
        int[] present = [.. drawn.Distinct().Order()];
        int[] group = [.. drawn.Select(label => Array.BinarySearch(present, label))];
        var z = present.Select(_ => (NormalDistribution.Standard.Sample(random), NormalDistribution.Standard.Sample(random))).ToArray();
        double[] x = [.. Enumerable.Range(0, Rows).Select(_ => -1.8 + (3.6 * random.NextDouble()))];
        var count = new int[Rows];
        for (var i = 0; i < Rows; i++)
        {
            var (first, second) = z[group[i]];
            var slopeOfGroup = 0.35 * ((0.4 * first) + (Math.Sqrt(1 - (0.4 * 0.4)) * second));
            var mean = 1 / (1 + Math.Exp(1.2 - (1.1 * x[i]) - (0.35 * Math.Sin(1.8 * x[i])) - (0.9 * first) - (slopeOfGroup * x[i])));
            count[i] = BetaBinomial.Draw(25 * mean, 25 * (1 - mean), Trials, random);
        }

        var model = new Model();
        var length = model.Parameter("length", new LogNormal(Math.Log(0.8), 0.3));
        var sd = model.Parameter("sd", new HalfNormal(0.5));
        var trend = model.ApproximateGaussianProcess("trend", x, new HilbertSpaceBasis(0, 4, 24), length, sd * sd).Values;
        var (level, slope) = Straight(model, form, x, trend, (-1, 1), (1, 0.5));
        var groups = new Dimension("group", present.Length);
        var s0 = model.Parameter("s0", new HalfNormal(1));
        var s1 = model.Parameter("s1", new HalfNormal(1));
        var l = model.CorrelationMatrix("r", 2, CorrelationPrior.Lkj(2)).Cholesky;
        var z0 = model.Parameter("v0", new Normal(0, 1), groups);
        var z1 = model.Parameter("v1", new Normal(0, 1), groups);
        var concentration = model.Parameter("kappa", new LogNormal(Math.Log(10), 1));
        model.Deterministic("correlation", l[1, 0] + 0);
        var logOdds = level + (slope * Expr.Constant(x)) + (s0 * z0)[group]
            + ((s1 * ((l[1, 0] * z0) + (l[1, 1] * z1)))[group] * Expr.Constant(x)) + trend;
        model.Observe("y", BetaBinomial.FromMeanAndConcentration(Functions.Logistic(logOdds), concentration), Response.Binomial(count, Trials));
        return new(model, ["level", "slope"], ["length", "sd", "s0", "s1", "correlation", "kappa", "trend.z"]);
    }

    // The scales of the curve, and the curve at the inputs. About 95% of the prior for the length scale lies between the shortest
    // value and 2.6 times that value, as in Curves.md.
    private static Expr Curve(Model model, double[] x, double smallest, double largest, double shortest)
    {
        var length = model.Parameter("length", new InverseGamma(17, 26 * shortest));
        var sd = model.Parameter("sd", new HalfNormal(1));
        var basis = HilbertSpaceBasis.ForLengthScales(smallest, largest, shortest, 2.6 * shortest);
        return model.ApproximateGaussianProcess("trend", x, basis, length, sd * sd).Values;
    }

    // The straight line that fits the curve best over the rows, by least squares: its value at zero and its slope.
    private static (Expr Height, Expr Tilt) LineThrough(double[] x, Expr curve)
    {
        var center = x.Average();
        var spread = x.Sum(value => (value - center) * (value - center));
        var tilt = Functions.Sum(Expr.Constant([.. x.Select(value => (value - center) / spread)]) * curve);
        return ((Functions.Sum(curve) / x.Length) - (center * tilt), tilt);
    }

    // The two forms. They differ only in what the sampler moves.
    private static (Expr Level, Expr Slope) Straight(Model model, string form, double[] x, Expr curve,
        (double Mean, double Sd) levelPrior, (double Mean, double Sd) slopePrior)
    {
        var (height, tilt) = LineThrough(x, curve);
        if (form == Whole)
        {
            var wholeLevel = model.Parameter(WholeLevel, new Normal(levelPrior.Mean + height, levelPrior.Sd));
            var wholeSlope = model.Parameter(WholeSlope, new Normal(slopePrior.Mean + tilt, slopePrior.Sd));
            return (model.Deterministic("level", wholeLevel - height), model.Deterministic("slope", wholeSlope - tilt));
        }

        var level = model.Parameter("level", new Normal(levelPrior.Mean, levelPrior.Sd));
        var slope = model.Parameter("slope", new Normal(slopePrior.Mean, slopePrior.Sd));
        model.Deterministic(WholeLevel, level + height);
        model.Deterministic(WholeSlope, slope + tilt);
        return (level, slope);
    }

    // Draws the parameters from the priors and then one value for each row, always from the present form.
    private static Problem FromPrior(string form, ulong seed, int rows, Func<Model, string, double[], Problem> build)
    {
        var generator = build(new Model(), Present, new double[rows]).Model;
        var drawn = generator.Simulate(generator.SamplePrior(1, seed), seed)["y"];
        return build(new Model(), form, [.. Enumerable.Range(0, rows).Select(row => drawn.Draws(row)[0])]);
    }
}
