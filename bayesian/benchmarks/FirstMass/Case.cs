// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian.FirstMass;

// One model of the trial with its settings. Pairs is the planned number of seeds. Shared lists the coordinates that the checks
// use in a large model. A small one checks every quantity. Its target holds the quantities with a known answer, if it has any.
internal sealed record Case(string Name, CompiledModel Model, int Pairs, int Warmup, int Draws, double Acceptance,
    (string Name, int Coordinate)[] Shared, Target? Known)
{
    private const double Default = 0.9;

    // The five targets of NutsComparison also run with the settings of their own study. Those runs serve only the accuracy check.
    private const string OwnStudy = " (0.8)";

    internal static readonly string[] Targets = ["centered", "noncentered", "independent", "rotated", "radon"];

    internal static readonly string[] Names =
    [
        "linear-1000", "items-1000", "growth-1000", "linear-5000", "items-5000", "growth-5000", "scales", "poisson", "tail",
        .. Targets, .. Targets.Select(name => name + OwnStudy),
    ];

    internal static bool JudgesCost(string name) => !name.EndsWith(OwnStudy, StringComparison.Ordinal);
    internal static bool IsLargest(string name) => name.EndsWith("-5000", StringComparison.Ordinal);
    internal static bool IsLarge(string name) => name.EndsWith("000", StringComparison.Ordinal);

    // Two pairs of 100 draws can show the cost of warm-up, and not the quality of the draws.
    internal static bool JudgesDraws(string name) => JudgesCost(name) && name != "growth-5000";

    internal static Case Create(string name) => name switch
    {
        "linear-1000" => Large("linear", 1_000, 100, 500, 1_000),
        "items-1000" => Large("items", 1_000, 50, 500, 1_000),
        "growth-1000" => Large("growth", 1_000, 12, 500, 1_000),
        "linear-5000" => Large("linear", 5_000, 30, 500, 1_000),
        "items-5000" => Large("items", 5_000, 10, 500, 2_000),
        "growth-5000" => Large("growth", 5_000, 2, 500, 100),
        "scales" => Small(name, 100, Scales(), null, Default),
        "poisson" => Small(name, 100, Counts(2), null, Default),
        "tail" => Small(name, 1_000, Counts(20), null, Default),
        _ when name.EndsWith(OwnStudy, StringComparison.Ordinal) => Study(name[..^OwnStudy.Length], name, 100, 0.8),
        _ => Study(name, name, name switch { "centered" => 1_000, "rotated" => 400, _ => 100 }, Default),
    };

    private static Case Large(string model, int size, int pairs, int warmup, int draws)
    {
        var problem = Problem.Create(model, size);
        return new($"{model}-{size}", problem.Target, pairs, warmup, draws, Default, problem.Shared, null);
    }

    private static Case Small(string name, int pairs, CompiledModel model, Target? known, double acceptance) =>
        new(name, model, pairs, 500, 1_000, acceptance, [], known);

    private static Case Study(string target, string name, int pairs, double acceptance)
    {
        var known = target switch
        {
            "centered" => Target.Funnel(true),
            "noncentered" => Target.Funnel(false),
            "independent" => Target.Gaussian(false),
            "rotated" => Target.Gaussian(true),
            "radon" => Target.Radon(Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!,
                "../../test/Axiotypic.Statistics.Bayesian.Tests/ReferenceValues/published_posteriors.json")),
            _ => throw new ArgumentException($"There is no model '{target}'."),
        };
        return Small(name, pairs, known.Model, known, acceptance);
    }

    // Independent normals whose standard deviations run from 0.001 to 1,000.
    private static CompiledModel Scales()
    {
        var model = new Model();
        for (var i = -6; i <= 6; i++)
        {
            model.Parameter($"x{i + 6}", new Normal(0, Math.Pow(10, 0.5 * i)));
        }

        return model.Compile();
    }

    // A log link makes the gradient very large far from the answer. With predictors of standard deviation 2 the first inverse mass
    // can be as small as 1e-8. With 20 it can be 1e-68, as for a user who forgets to scale the predictors.
    private static CompiledModel Counts(double spread)
    {
        const int Rows = 300;
        var rng = new Philox(1821, 1);
        var (x, z, y) = (new double[Rows], new double[Rows], new int[Rows]);
        NormalDistribution.Standard.Sample(x, rng);
        NormalDistribution.Standard.Sample(z, rng);
        for (var i = 0; i < Rows; i++)
        {
            x[i] *= spread;
            z[i] *= spread;
            y[i] = (int)new PoissonDistribution(Math.Exp(1 + (((0.6 * x[i]) - (0.4 * z[i])) / spread))).Sample(rng);
        }

        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 2));
        var b = model.Parameter("b", new Normal(0, 1));
        var c = model.Parameter("c", new Normal(0, 1));
        model.Observe("y", new Poisson(Functions.Exp(a + (b * x) + (c * z))), Response.Poisson(y));
        return model.Compile();
    }
}
