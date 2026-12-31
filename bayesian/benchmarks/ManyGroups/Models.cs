// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian.Comparison;

// One simulated dataset. The arrays hold one value per row. An array that a model does not use is empty.
internal sealed record Dataset(int[] Group, int Groups, double[] X, int[] Item, int Items, int[] Count, double[] Y);

// A model with its data. The main parameters are the single values that no group owns. Each starts at a coordinate of its own.
// The typical position lies near the values that generated the data.
internal sealed record Problem(string Name, string Form, Dataset Data, CompiledModel Target, string[] Main,
    double[] Typical)
{
    internal static readonly string[] Names = ["growth", "linear", "items"];
    internal static readonly int[] Sizes = [1_000, 5_000, 15_000];

    // Each wave of the curve basis in the whole-curve form, with the level and the slope of the straight line that fits it best
    // over the rows.
    private readonly (double Frequency, double Level, double Slope)[] _waves = Form == "whole curve" ? Waves(Data.X) : [];

    internal int Coordinate(string name) => Target.Parameters.Single(parameter => parameter.Name == name).Offset;

    // Every coordinate that all groups share: the main parameters and each weight of the curve. The checks apply to all of them.
    internal (string Name, int Coordinate)[] Shared =>
    [
        .. Main.Select(name => (name, Coordinate(name))),
        .. Target.Parameters.Where(parameter => parameter.Name == "curve.z")
            .SelectMany(z => Enumerable.Range(0, z.Length).Select(i => ($"{z.Name}[{i}]", z.Offset + i))),
    ];

    // The whole-curve form samples other quantities under the names a and b than the standard form does.
    internal bool Shifts(string name) => _waves.Length > 0 && name is "a" or "b";

    // The value that a coordinate has in the standard form, so that the checks judge every form on the same quantities.
    internal double Original(string name, int coordinate, Func<int, double> position)
    {
        if (!Shifts(name))
        {
            return position(coordinate);
        }

        var length = Math.Exp(position(Coordinate("ell")));
        var scale = Math.Exp(position(Coordinate("amp"))) * Math.Sqrt(Math.Sqrt(2 * Math.PI) * length);
        var first = Coordinate("curve.z");
        var shift = _waves.Select((wave, i) => position(first + i) * (name == "a" ? wave.Level : wave.Slope)
            * scale * Math.Exp(-0.25 * wave.Frequency * wave.Frequency * length * length)).Sum();
        return position(coordinate) - shift;
    }

    // The two forms differ by a shift of a and b, so the standard form must give the same density at the converted position.
    internal void CheckOriginal(Func<int, double> position)
    {
        var standard = Create(Name, Size);
        var sampled = new double[Target.CoordinateCount];
        var converted = new double[sampled.Length];
        foreach (var parameter in Target.Parameters)
        {
            for (var i = 0; i < parameter.Length; i++)
            {
                sampled[parameter.Offset + i] = position(parameter.Offset + i);
                converted[standard.Coordinate(parameter.Name) + i] = Original(parameter.Name, parameter.Offset + i, position);
            }
        }

        var gradient = new double[sampled.Length];
        var (expected, actual) = (Target.Evaluate(sampled, gradient), standard.Target.Evaluate(converted, gradient));
        if (!(Math.Abs(actual - expected) <= 1e-10 * Math.Abs(expected)))
        {
            throw new InvalidOperationException($"The two forms give the densities {expected} and {actual}.");
        }
    }

    // The basis is sin(w (x + 4)) / 2 for w = π/8, 2π/8, ..., 24π/8.
    private static (double Frequency, double Level, double Slope)[] Waves(double[] x)
    {
        var center = x.Average();
        var spread = x.Sum(value => (value - center) * (value - center));
        return [.. Enumerable.Range(1, 24).Select(j =>
        {
            var frequency = j * Math.PI / 8;
            double[] wave = [.. x.Select(value => Math.Sin(frequency * (value + 4)) / 2)];
            var slope = x.Zip(wave, (value, height) => (value - center) * height).Sum() / spread;
            return (frequency, wave.Average() - (center * slope), slope);
        })];
    }

    internal int Size { get; private init; }

    internal static Problem Create(string name, int size, string form = "standard") =>
        Build(name, size, form) with { Size = size };

    private static Problem Build(string name, int size, string form) => name switch
    {
        "growth" => Growth(size, form),
        "linear" => Linear(size, form),
        "items" when form is "standard" or "item means" => PupilsAndItems(size, form),
        _ => throw new ArgumentException($"There is no model '{name}' in the form '{form}'."),
    };

    // The model of issue 1599. Its data come from the same recipe with another random generator.
    private static Problem Growth(int size, string form)
    {
        const int Trials = 800;
        var labels = size switch { 1_000 => 500, 5_000 => 2_600, 15_000 => 7_900, _ => throw new ArgumentOutOfRangeException(nameof(size)) };
        var rng = new Philox(1599, 1);
        var rows = 3 * labels;
        int[] drawn = [.. Enumerable.Range(0, rows).Select(_ => rng.NextInt32(labels)).Order()];
        int[] present = [.. drawn.Distinct()];
        int[] group = [.. drawn.Select(label => Array.BinarySearch(present, label))];
        var (level, slope) = Effects(rng, present.Length, 0.9, 0.35, 0.4);
        double[] x = [.. Enumerable.Range(0, rows).Select(_ => -1.8 + (3.6 * rng.NextDouble()))];
        var count = new int[rows];
        for (var i = 0; i < rows; i++)
        {
            var mean = Logistic(-1.2 + (1.1 * x[i]) + (0.35 * Math.Sin(1.8 * x[i])) + level[group[i]] + (slope[group[i]] * x[i]));
            count[i] = BetaBinomial.Draw(25 * mean, 25 * (1 - mean), Trials, rng);
        }

        var data = new Dataset(group, present.Length, x, [], 0, count, []);
        var model = new Model();
        Expr predictor;
        if (form == "whole curve")
        {
            // The curve can take up a level and a slope of its own. Sampling the totals in place of a and b removes that
            // freedom. The shifted priors keep the model the same.
            var curve = Curve();
            var center = x.Average();
            var spread = x.Sum(value => (value - center) * (value - center));
            var tilt = Functions.Sum(Expr.Constant([.. x.Select(value => (value - center) / spread)]) * curve);
            var height = (Functions.Sum(curve) / rows) - (center * tilt);
            var a = model.Parameter("a", new Normal(-1 + height, 1));
            var b = model.Parameter("b", new Normal(1 + tilt, 0.5));
            predictor = Varying(model, "standard", a - height, b - tilt, data, new HalfNormal(1)) + curve;
        }
        else
        {
            var a = model.Parameter("a", new Normal(-1, 1));
            var b = model.Parameter("b", new Normal(1, 0.5));
            var curve = Curve();
            predictor = Varying(model, form, a, b, data, new HalfNormal(1)) + curve;
        }

        var kappa = model.Parameter("kappa", new LogNormal(Math.Log(10), 1));
        model.Observe("y", BetaBinomial.FromMeanAndConcentration(Functions.Logistic(predictor), kappa),
            Response.Binomial(count, Trials));
        return Finish("growth", form, data, model, ["a", "b", "ell", "amp", "s0", "s1", "r.logits", "kappa"],
            new() { ["a"] = -1.2, ["b"] = 1.1, ["ell"] = Math.Log(0.8), ["amp"] = Math.Log(0.3), ["kappa"] = Math.Log(25) },
            level, slope, 0.9, 0.35, 0.4);

        Expr Curve()
        {
            var ell = model.Parameter("ell", new LogNormal(Math.Log(0.8), 0.3));
            var amp = model.Parameter("amp", new HalfNormal(0.5));
            return model.ApproximateGaussianProcess("curve", x, new HilbertSpaceBasis(0, 4, 24), ell, amp * amp).Values;
        }
    }

    // Eight normal measurements for each group, with a level and a slope that vary and correlate.
    private static Problem Linear(int size, string form)
    {
        const int Visits = 8;
        var groups = size / 2;
        var rng = new Philox(1599, 2);
        int[] group = [.. Enumerable.Range(0, groups * Visits).Select(i => i / Visits)];
        var (level, slope) = Effects(rng, groups, 1, 0.5, 0.3);
        double[] x = [.. group.Select((_, i) => ((i % Visits) - 3.5) / 2)];
        double[] y = [.. group.Select((g, i) => 0.5 + (0.8 * x[i]) + level[g] + (slope[g] * x[i])
            + NormalDistribution.Standard.Sample(rng))];

        var data = new Dataset(group, groups, x, [], 0, [], y);
        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 2));
        var b = model.Parameter("b", new Normal(0, 2));
        var predictor = Varying(model, form, a, b, data, new HalfNormal(1));
        var noise = model.Parameter("noise", new HalfNormal(1));
        model.Observe("y", new Normal(predictor, noise), y);
        return Finish("linear", form, data, model, ["a", "b", "s0", "s1", "r.logits", "noise"],
            new() { ["a"] = 0.5, ["b"] = 0.8, ["noise"] = 0 }, level, slope, 1, 0.5, 0.3);
    }

    // Each pupil answers ten of the items, right or wrong. The form "item means" moves the level of each item in place of a
    // standard normal value, because every item has many answers.
    private static Problem PupilsAndItems(int size, string form)
    {
        const int Answers = 10;
        var pupils = size - 60;
        const int Items = 57;
        var rng = new Philox(1599, 3);
        var ability = Normals(rng, pupils);
        var difficulty = Normals(rng, Items);
        int[] pupil = [.. Enumerable.Range(0, pupils * Answers).Select(i => i / Answers)];
        var item = new int[pupil.Length];
        var order = Enumerable.Range(0, Items).ToArray();
        for (var i = 0; i < item.Length; i += Answers)
        {
            rng.Shuffle<int>(order);
            order.AsSpan(0, Answers).CopyTo(item.AsSpan(i));
        }

        int[] right = [.. pupil.Select((p, i) =>
            rng.NextDouble() < Logistic(0.5 + ability[p] - (0.8 * difficulty[item[i]])) ? 1 : 0)];
        var data = new Dataset(pupil, pupils, [], item, Items, right, []);
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var s0 = model.Parameter("s0", new HalfNormal(1));
        var s1 = model.Parameter("s1", new HalfNormal(1));
        var v0 = model.Parameter("v0", new Normal(0, 1), new Dimension("pupil", pupils));
        var labels = new Dimension("item", Items);
        var v1 = model.Parameter("v1", form == "standard" ? new Normal(0, 1) : new Normal(mean, s1), labels);
        var predictor = form == "standard" ? mean + (s0 * v0)[pupil] - (s1 * v1)[item] : (s0 * v0)[pupil] + v1[item];
        model.Observe("y", new Binomial(Functions.Logistic(predictor)), Response.Binomial(right, 1));
        var target = model.Compile();
        var problem = new Problem("items", form, data, target, ["mean", "s0", "s1"], new double[target.CoordinateCount]);
        problem.Typical[problem.Coordinate("mean")] = 0.5;
        problem.Typical[problem.Coordinate("s1")] = Math.Log(0.8);
        ability.CopyTo(problem.Typical, problem.Coordinate("v0"));
        for (var i = 0; i < Items; i++)
        {
            problem.Typical[problem.Coordinate("v1") + i] = form == "standard" ? difficulty[i] : 0.5 - (0.8 * difficulty[i]);
        }

        return problem;
    }

    // Returns a + b x plus the level and the slope of each group. The forms describe the same model.
    // standard: one standard normal value for each group and column, as in the issue and in GroupCoordinates.StandardNormal.
    // means: the level and the slope of each group, as in GroupCoordinates.GroupMeans.
    // mixed: the level of each group and a standard normal value for its slope.
    private static Expr Varying(Model model, string form, Expr a, Expr b, Dataset data, RealDistribution scale)
    {
        var groups = new Dimension("group", data.Groups);
        var s0 = model.Parameter("s0", scale);
        var s1 = model.Parameter("s1", scale);
        var l = model.CorrelationMatrix("r", 2, CorrelationPrior.Lkj(2)).Cholesky;
        var x = Expr.Constant(data.X);
        if (form == "standard")
        {
            var z0 = model.Parameter("v0", new Normal(0, 1), groups);
            var z1 = model.Parameter("v1", new Normal(0, 1), groups);
            return a + (b * x) + (s0 * z0)[data.Group] + ((s1 * ((l[1, 0] * z0) + (l[1, 1] * z1)))[data.Group] * x);
        }

        var level = model.Parameter("v0", new Normal(a, s0), groups);
        var shift = b + (s1 * l[1, 0] * ((level - a) / s0));
        var slope = form switch
        {
            "means" => model.Parameter("v1", new Normal(shift, s1 * l[1, 1]), groups),
            "mixed" => shift + (s1 * l[1, 1] * model.Parameter("v1", new Normal(0, 1), groups)),
            _ => throw new ArgumentException($"There is no form '{form}'."),
        };
        return level[data.Group] + (slope[data.Group] * x);
    }

    // Places the coordinates near the values that generated the data. Curve coefficients stay at zero.
    private static Problem Finish(string name, string form, Dataset data, Model model, string[] main,
        Dictionary<string, double> known, double[] level, double[] slope, double s0, double s1, double r)
    {
        var target = model.Compile();
        var problem = new Problem(name, form, data, target, main, new double[target.CoordinateCount]);
        known["s0"] = Math.Log(s0);
        known["s1"] = Math.Log(s1);
        known["r.logits"] = Math.Log((1 + r) / (1 - r));
        foreach (var (parameter, value) in known)
        {
            problem.Typical[problem.Coordinate(parameter)] = value;
        }

        var root = Math.Sqrt(1 - (r * r));
        for (var g = 0; g < data.Groups; g++)
        {
            var z0 = level[g] / s0;
            var z1 = ((slope[g] / s1) - (r * z0)) / root;
            problem.Typical[problem.Coordinate("v0") + g] = form is "standard" or "whole curve" ? z0 : known["a"] + level[g];
            problem.Typical[problem.Coordinate("v1") + g] = form == "means" ? known["b"] + slope[g] : z1;
        }

        return problem;
    }

    private static (double[] Level, double[] Slope) Effects(Philox rng, int groups, double s0, double s1, double r)
    {
        var z0 = Normals(rng, groups);
        var z1 = Normals(rng, groups);
        var root = Math.Sqrt(1 - (r * r));
        return ([.. z0.Select(z => s0 * z)], [.. z0.Select((z, g) => s1 * ((r * z) + (root * z1[g])))]);
    }

    private static double[] Normals(Philox rng, int count)
    {
        var values = new double[count];
        NormalDistribution.Standard.Sample(values, rng);
        return values;
    }

    private static double Logistic(double x) => 1 / (1 + Math.Exp(-x));
}
