// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

// models.py declares the same models in the same order with the same names. The density check fails if they differ.
internal static class Models
{
    internal static readonly string[] Names =
        ["schools", "radon", "logistic", "items", "visits", "growth", "curve", "volatility"];

    internal static Model Build(string name, JsonElement data) => name switch
    {
        "schools" => Schools(data),
        "radon" => Radon(data),
        "logistic" => Logistic(data),
        "items" => Items(data),
        "visits" => Visits(data),
        "growth" => Growth(data),
        "curve" => Curve(data),
        "volatility" => Volatility(data),
        _ => throw new ArgumentException($"There is no model named '{name}'.", nameof(name)),
    };

    // Eight parallel studies with known standard errors.
    private static Model Schools(JsonElement data)
    {
        var y = Doubles(data, "y");
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 5));
        var tau = model.Parameter("tau", new HalfStudentT(1, 5));
        var z = model.Parameter("z", new Normal(0, 1), new Dimension("school", y.Length));
        model.Observe("y", new Normal(mu + (tau * z), Expr.Constant(Doubles(data, "sigma"))), y);
        return model;
    }

    // Each county has its own intercept and floor effect.
    private static Model Radon(JsonElement data)
    {
        var county = Integers(data, "county");
        var counties = new Dimension("county", county.Max() + 1);
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 2));
        var slope = model.Parameter("slope", new Normal(0, 2));
        var interceptScale = model.Parameter("intercept_sd", new HalfNormal(1));
        var slopeScale = model.Parameter("slope_sd", new HalfNormal(1));
        var u = model.Parameter("u", new Normal(0, 1), counties);
        var v = model.Parameter("v", new Normal(0, 1), counties);
        var noise = model.Parameter("noise", new HalfNormal(1));
        var level = intercept + (interceptScale * u);
        var effect = slope + (slopeScale * v);
        var mean = Gather(level, county) + (Gather(effect, county) * Expr.Constant(Doubles(data, "floor")));
        model.Observe("y", new Normal(mean, noise), Doubles(data, "y"));
        return model;
    }

    private static Model Logistic(JsonElement data)
    {
        var (values, columns) = Matrix(data, "x");
        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 1), new Dimension("coefficient", columns));
        var eta = Dot(new ReadOnlyTensorSpan<double>(values, [values.Length / columns, columns]), beta);
        model.Observe("y", new Binomial(Functions.Logistic(eta)), Response.Bernoulli(Integers(data, "y")));
        return model;
    }

    // The Rasch model. Each answer depends on the ability of the pupil and the difficulty of the item.
    private static Model Items(JsonElement data)
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var abilityScale = model.Parameter("ability_sd", new HalfNormal(1));
        var difficultyScale = model.Parameter("difficulty_sd", new HalfNormal(1));
        var ability = model.Parameter("ability", new Normal(0, 1),
            new Dimension("pupil", data.GetProperty("pupils").GetInt32()));
        var difficulty = model.Parameter("difficulty", new Normal(0, 1),
            new Dimension("item", data.GetProperty("items").GetInt32()));
        var eta = mean + Gather(abilityScale * ability, Integers(data, "pupil"))
            - Gather(difficultyScale * difficulty, Integers(data, "item"));
        model.Observe("y", new Binomial(Functions.Logistic(eta)), Response.Bernoulli(Integers(data, "y")));
        return model;
    }

    private static Model Visits(JsonElement data)
    {
        var (values, columns) = Matrix(data, "x");
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 2));
        var beta = model.Parameter("beta", new Normal(0, 1), new Dimension("predictor", columns));
        var scale = model.Parameter("clinic_sd", new HalfNormal(1));
        var u = model.Parameter("u", new Normal(0, 1), new Dimension("clinic", data.GetProperty("clinics").GetInt32()));
        var precision = model.Parameter("precision", new LogNormal(1, 1));
        var log = Gather(intercept + (scale * u), Integers(data, "clinic"))
            + Dot(new ReadOnlyTensorSpan<double>(values, [values.Length / columns, columns]), beta);
        model.Observe("y", new NegativeBinomial(Exp(log), precision), Response.Poisson(Integers(data, "y")));
        return model;
    }

    // A line on the log odds scale plus a smooth curve from 28 sine waves.
    private static Model Growth(JsonElement data)
    {
        var age = Doubles(data, "age");
        var model = new Model();
        var early = model.Parameter("early", new Beta(2, 10));
        var late = model.Parameter("late", new Beta(5, 2));
        var position = model.Parameter("position", new Beta(3, 3));
        var amplitude = model.Parameter("amplitude", new HalfNormal(0.5));
        var curve = model.ApproximateGaussianProcess("departure", age, new HilbertSpaceBasis(60, 128, 28),
            8 + (32 * position), amplitude * amplitude);
        var concentration = model.Parameter("concentration", new LogNormal(Math.Log(10), 1));
        var start = Logit(early);
        var slope = (Logit(late) - start) / 72;
        var eta = start + (slope * (Expr.Constant(age) - 24)) + curve.Values;
        model.Observe("score",
            new BetaBinomial(Functions.Logistic(eta) * concentration, Functions.Logistic(-eta) * concentration),
            Response.Binomial(Integers(data, "score"), data.GetProperty("words").GetInt32()));
        return model;

        static Expr Logit(Expr p) => Log(p) - Log(1 - p);
    }

    // An exact Gaussian process with the curve integrated out. Each gradient factors a 200 by 200 matrix.
    private static Model Curve(JsonElement data)
    {
        var model = new Model();
        var length = model.Parameter("length", new Gamma(3, 2));
        var amplitude = model.Parameter("amplitude", new HalfNormal(2));
        var noise = model.Parameter("noise", new HalfNormal(1));
        model.ObserveGaussianProcess("y", Doubles(data, "x"), Doubles(data, "y"), length, amplitude * amplitude,
            noise * noise);
        return model;
    }

    // The log scale of each daily return is a random walk.
    private static Model Volatility(JsonElement data)
    {
        var y = Doubles(data, "y");
        var model = new Model();
        var start = model.Parameter("start", new Normal(0, 1));
        var step = model.Parameter("step", new Exponential(10));
        var freedom = model.Parameter("freedom", new Exponential(0.1));
        var z = model.Parameter("z", new Normal(0, 1), new Dimension("day", y.Length));
        var log = start + (step * CumulativeSum(z));
        model.Observe("y", new StudentT(freedom, 0, Exp(log)), y);
        return model;
    }

    private static double[] Doubles(JsonElement data, string name) => data.GetProperty(name).Deserialize<double[]>()!;

    private static int[] Integers(JsonElement data, string name) => data.GetProperty(name).Deserialize<int[]>()!;

    private static (double[] Values, int Columns) Matrix(JsonElement data, string name)
    {
        var rows = data.GetProperty(name).Deserialize<double[][]>()!;
        return ([.. rows.SelectMany(row => row)], rows[0].Length);
    }
}
