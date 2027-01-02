// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace EmbeddedLaplaceTrial;

/// <summary>A way to fit a model. All of them have the same priors and likelihood.</summary>
internal enum Form
{
    /// <summary>NUTS samples the settings. A Laplace approximation averages out the hidden values.</summary>
    Embedded,

    /// <summary>NUTS samples every value. Each hidden value is a calculation on standard normal values.</summary>
    StandardNormal,

    /// <summary>NUTS samples every value. Each group has its own mean.</summary>
    GroupMeans,

    /// <summary>NUTS samples every value. A weighted sum of sine waves replaces the curve.</summary>
    Waves,

    /// <summary>NUTS samples the settings. The likelihood is normal, so the curve averages out exactly.</summary>
    Exact,
}

/// <summary>A model in one form.</summary>
/// <param name="Model">The model.</param>
/// <param name="Term">The approximation, in the embedded form.</param>
internal sealed record Fitted(Model Model, EmbeddedLaplace? Term)
{
    /// <summary>Returns the draws of each hidden value. In the embedded form this draws them first.</summary>
    internal double[][] Hidden(Posterior fit, ulong seed) => Term is not null
        ? Term.Draw(Model, fit, seed)
        : [.. Enumerable.Range(0, fit["hidden"].Length).Select(i => fit["hidden"].Draws(i))];
}

/// <summary>A model with its data.</summary>
/// <param name="Name">The name in the results.</param>
/// <param name="Settings">The parameters that NUTS samples in every form.</param>
/// <param name="Forms">The forms to compare. The first is the embedded one, and the second gives the reference.</param>
/// <param name="Make">Makes the model in one of those forms.</param>
internal sealed record Case(string Name, string[] Settings, Form[] Forms, Func<Form, Fitted> Make)
{
    internal const double Jitter = 1e-6;

    /// <summary>Makes the model in a form, which has to be one of <see cref="Forms"/>.</summary>
    internal Fitted Build(Form form) => Forms.Contains(form)
        ? Make(form)
        : throw new ArgumentException($"{Name} has no form {form}. Use {string.Join(", ", Forms)}.", nameof(form));

    /// <summary>The names for <see cref="Create"/>, without the number of a dataset.</summary>
    internal static readonly string[] Names =
        ["normal-20", "poisson-20", "poisson-100", "poisson-300", "negative-binomial-100", "groups-2", "groups-5", "groups-10",
            "groups-30", "coal", "factory", "faces"];

    /// <summary>Makes a case. The dataset number matters only for simulated groups.</summary>
    /// <param name="name">One of <see cref="Names"/>.</param>
    /// <param name="data">The root of the repository, which holds the real data.</param>
    /// <param name="dataset">The number of the simulated dataset, from one.</param>
    internal static Case Create(string name, string data, int dataset = 1)
    {
        var parts = name.Split('-');
        return name switch
        {
            "coal" => Coal(Path.Combine(data, "bayesian/samples/ChangeYear/coal.json")),
            "factory" or "faces" => Participants(name, Path.Combine(data,
                "numerics/test/Axiotypic.Statistics.Regression.Tests/ReferenceValues/binary_mixed.json")),
            _ when int.TryParse(parts[^1], CultureInfo.InvariantCulture, out var size) => parts[0] switch
            {
                "normal" => NormalCurve(size),
                "poisson" => CountCurve(name, size, extra: false),
                "negative" => CountCurve(name, size, extra: true),
                "groups" => SimulatedGroups(size, dataset),
                _ => throw new ArgumentException($"Unknown case '{name}'.", nameof(name)),
            },
            _ => throw new ArgumentException($"Unknown case '{name}'.", nameof(name)),
        };
    }

    private static double[] Grid(int points) => [.. Enumerable.Range(0, points).Select(i => 10.0 * i / (points - 1))];

    // Waves that cover the middle 95% of the prior of the length scale.
    private static HilbertSpaceBasis Basis(double[] x, double mean, double sd) =>
        HilbertSpaceBasis.ForLengthScales(x[0], x[^1], Math.Exp(mean - (1.96 * sd)), Math.Exp(mean + (1.96 * sd)));

    // Adds the curve, and keeps its values as "hidden". The exact form of the curve already keeps them.
    private static Expr AddCurve(Model model, Form form, double[] x, HilbertSpaceBasis basis, Expr length, Expr variance) =>
        form == Form.Waves
            ? model.Deterministic("hidden", model.ApproximateGaussianProcess("curve", x, basis, length, variance).Values)
            : model.GaussianProcess("hidden", x, length, variance, jitter: Jitter).Values;

    // Normal errors, where the approximation is exact.
    private static Case NormalCurve(int points)
    {
        var x = Grid(points);
        var rng = new Philox((UInt128)213001);
        double[] y = [.. x.Select(value => 1.2 + (0.8 * Math.Sin(value)) + (0.3 * NormalDistribution.Standard.Sample(rng)))];
        var basis = Basis(x, 0.3, 0.4);
        Form[] forms = [Form.Embedded, Form.StandardNormal, Form.Waves, Form.Exact];
        return new Case($"normal-{points}", ["beta", "length", "sd", "noise"], forms, form =>
        {
            var model = new Model();
            var beta = model.Parameter("beta", new Normal(1, 1));
            var length = model.Parameter("length", new LogNormal(0.3, 0.4));
            var sd = model.Parameter("sd", new HalfNormal(1));
            var noise = model.Parameter("noise", new HalfNormal(1));
            if (form == Form.Exact)
            {
                model.ObserveGaussianProcess("y", x, y, length, sd * sd, noise * noise, beta, jitter: Jitter);
                return new Fitted(model, null);
            }

            if (form == Form.Embedded)
            {
                return new Fitted(model, new EmbeddedLaplace(model, new CurveValues(x, Jitter), new NormalRows(y),
                    [.. Enumerable.Range(0, points)], beta, Concat(length, sd * sd), noise * noise));
            }

            model.Observe("y", new Normal(beta + AddCurve(model, form, x, basis, length, sd * sd), noise), y);
            return new Fitted(model, null);
        });
    }

    // A curve behind counts, with the mean and priors of the first result in the issue.
    private static Case CountCurve(string name, int points, bool extra)
    {
        var x = Grid(points);
        var rng = new Philox((UInt128)213002, (uint)points);
        int[] y = [.. x.Select(value => Math.Exp(1.2 + (0.8 * Math.Sin(value)))).Select(mean => extra
            ? new NegativeBinomialDistribution(mean, 4).Sample(rng)
            : new PoissonDistribution(mean).Sample(rng))];
        return Curve(name, x, [.. Enumerable.Range(0, points)], y, new Normal(1, 1), (0.3, 0.4), extra);
    }

    // Accidents in British coal mines in each year from 1851 through 1961. Two years have no count.
    private static Case Coal(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        int?[] counts = [.. document.RootElement.GetProperty("counts").EnumerateArray()
            .Select(value => value.ValueKind == JsonValueKind.Null ? (int?)null : value.GetInt32())];
        int[] known = [.. Enumerable.Range(0, counts.Length).Where(i => counts[i] is not null)];
        return Curve("coal", [.. counts.Select((_, year) => (double)year)], known, [.. known.Select(i => counts[i]!.Value)],
            new Normal(0, 1), (3, 0.5), extra: false);
    }

    private static Case Curve(string name, double[] x, int[] rows, int[] y, RealDistribution average, (double Mean, double Sd) scale,
        bool extra)
    {
        var basis = Basis(x, scale.Mean, scale.Sd);
        string[] settings = ["beta", "length", "sd", .. extra ? ["precision"] : Array.Empty<string>()];
        return new Case(name, settings, [Form.Embedded, Form.StandardNormal, Form.Waves], form =>
        {
            var model = new Model();
            var beta = model.Parameter("beta", average);
            var length = model.Parameter("length", new LogNormal(scale.Mean, scale.Sd));
            var sd = model.Parameter("sd", new HalfNormal(1));
            var precision = extra ? model.Parameter("precision", new LogNormal(1.5, 1)) : null;
            if (form == Form.Embedded)
            {
                return new Fitted(model, new EmbeddedLaplace(model, new CurveValues(x, Jitter),
                    extra ? new NegativeBinomialRows(y) : new PoissonRows(y), rows, beta, Concat(length, sd * sd), precision));
            }

            var curve = AddCurve(model, form, x, basis, length, sd * sd);
            var mean = Exp(beta + (rows.Length == x.Length ? curve : curve[rows]));
            model.Observe("y", precision is null ? new Poisson(mean) : new NegativeBinomial(mean, precision), Response.Poisson(y));
            return new Fitted(model, null);
        });
    }

    // 200 groups with a standard deviation of 2, as in the guide to mixed models of counts.
    private static Case SimulatedGroups(int answers, int dataset)
    {
        const int Groups = 200;
        var rng = new Philox((UInt128)(213100 + answers), (uint)dataset);
        var successes = new int[Groups];
        for (var i = 0; i < Groups; i++)
        {
            var logOdds = 2 * NormalDistribution.Standard.Sample(rng);
            successes[i] = new BinomialDistribution(answers, 1 / (1 + Math.Exp(-logOdds))).Sample(rng);
        }

        return Answers($"groups-{answers}", successes, [.. Enumerable.Repeat(answers, Groups)], [.. Enumerable.Range(0, Groups)],
            Groups, null);
    }

    // Yes/no answers of people in two conditions, from two published experiments.
    private static Case Participants(string name, string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var data = document.RootElement.GetProperty("cases").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == name).GetProperty("data");
        var counts = Array.ConvertAll<string, int[]>(["failures0", "successes0", "failures1", "successes1"],
            key => [.. data.GetProperty(key).EnumerateArray().Select(value => value.GetInt32())]);
        var people = counts[0].Length;
        var rows = Enumerable.Range(0, people).SelectMany(i => new[]
        {
            (Person: i, Condition: 0.0, Yes: counts[1][i], Trials: counts[0][i] + counts[1][i]),
            (Person: i, Condition: 1.0, Yes: counts[3][i], Trials: counts[2][i] + counts[3][i]),
        }).Where(row => row.Trials > 0).ToArray();
        return Answers(name, [.. rows.Select(row => row.Yes)], [.. rows.Select(row => row.Trials)],
            [.. rows.Select(row => row.Person)], people, [.. rows.Select(row => row.Condition)]);
    }

    private static Case Answers(string name, int[] successes, int[] trials, int[] group, int groups, double[]? condition) =>
        new(name, ["beta", .. condition is null ? Array.Empty<string>() : ["slope"], "sd"],
            [Form.Embedded, Form.StandardNormal, Form.GroupMeans], form =>
            {
                var model = new Model();
                var beta = model.Parameter("beta", new Normal(0, 2));
                var slope = condition is null ? null : model.Parameter("slope", new Normal(0, 2));
                var sd = model.Parameter("sd", new HalfNormal(2));
                var index = group.Length == groups ? null : group;
                if (form == Form.Embedded)
                {
                    return new Fitted(model, new EmbeddedLaplace(model, new IndependentValues(groups),
                        new BinomialRows(successes, trials), group, slope is null ? beta : beta + (slope * condition!), sd * sd));
                }

                var dimension = new Dimension("group", groups);
                Expr own;
                if (form == Form.GroupMeans)
                {
                    own = model.Parameter("mean", new Normal(beta, sd), dimension);
                    model.Deterministic("hidden", own - beta);
                }
                else
                {
                    var hidden = model.Deterministic("hidden", sd * model.Parameter("z", new Normal(0, 1), dimension));
                    own = beta + hidden;
                }

                var logOdds = index is null ? own : own[index];
                model.Observe("y", new Binomial(Logistic(slope is null ? logOdds : logOdds + (slope * condition!))),
                    Response.Binomial(successes, trials));
                return new Fitted(model, null);
            });
}
