// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Bayesian;

// The two examples in docs/statistical-replication.md share no fitted state.
internal static class ReplicationFixture
{
    internal const ulong OriginalSeed = 4101;
    internal const ulong ReplicationSeed = 9203;

    private static readonly string[] s_groups = ["A", "B", "C"];
    private static readonly double[] s_profileAges = [12, 12];
    private static readonly string[] s_profileGroups = ["B", "A"];
    private static readonly string[] s_quantities = ["original", "replication", "change"];

    internal sealed record Cell(string Id, string Group, double Age, int Successes, int Trials);
    internal sealed record Grid(double[] Ages, int Trials);
    internal sealed record Result(MarginalEstimate Wald, Posterior? Draws, string? Reason);

    internal static Grid Expected(bool replication) =>
        replication ? new([10, 12, 14], 20) : new([8, 10, 12], 10);

    internal static Cell[] Observed(bool replication) => replication
        ? [
            new("r1", "C", 10, 9, 20), new("r2", "C", 12, 13, 20), new("r3", "C", 14, 16, 20),
            new("r4", "B", 10, 11, 20), new("r5", "B", 12, 14, 20), new("r6", "B", 14, 17, 20),
            new("r7", "A", 10, 6, 20), new("r8", "A", 12, 9, 20), new("r9", "A", 14, 12, 20)
        ]
        : [
            new("o1", "A", 8, 2, 10), new("o2", "A", 10, 3, 10), new("o3", "A", 12, 4, 10),
            new("o4", "B", 8, 3, 10), new("o5", "B", 10, 5, 10), new("o6", "B", 12, 7, 10),
            new("o7", "C", 8, 4, 10), new("o8", "C", 10, 6, 10), new("o9", "C", 12, 8, 10)
        ];

    internal static void Check(Cell[] cells, Grid grid)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<(string, double)>();
        var pending = (from g in s_groups from age in grid.Ages select (g, age)).ToHashSet();
        foreach (var cell in cells)
        {
            if (string.IsNullOrWhiteSpace(cell.Id) || !ids.Add(cell.Id))
            {
                throw new InvalidDataException("Invalid cell ID");
            }

            if (!seen.Add((cell.Group, cell.Age)))
            {
                throw new InvalidDataException("Repeated cell");
            }

            if (!pending.Remove((cell.Group, cell.Age)))
            {
                throw new InvalidDataException("Unexpected cell");
            }

            if (cell.Trials != grid.Trials)
            {
                throw new InvalidDataException("Wrong denominator");
            }

            if (cell.Successes < 0 || cell.Successes > cell.Trials)
            {
                throw new InvalidDataException("Invalid count");
            }
        }

        if (pending.Count != 0)
        {
            throw new InvalidDataException("Missing cell");
        }
    }

    internal static (RegressionSpec Spec, Contrast Delta) Bind(Cell[] cells, Grid grid,
        double origin = 10, string reference = "A", bool reverse = false)
    {
        Check(cells, grid);
        var frame = new DataFrame();
        frame.Add(Series.Create(cells.Select(c => c.Id).ToArray(), name: "cell"));
        frame.Add(Series.Create(cells.Select(c => c.Age).ToArray(), name: "age"));
        frame.Add(Series.Create(cells.Select(c => c.Group).ToArray(), name: "group"));
        frame.Add(Series.Create(cells.Select(c => c.Successes).ToArray(), name: "successes"));
        frame.Add(Series.Create(cells.Select(c => c.Trials).ToArray(), name: "trials"));
        var x = Formula.Continuous<double>("age", Center.At(origin));
        var group = Formula.Categorical<string>("group", Coding.Treatment(reference), ["A", "B", "C"]);
        var spec = Formula.Binomial("successes", "trials").On(Formula.Intercept + x * group, Link.Logit).Bind(frame);

        var profiles = new DataFrame();
        profiles.Add(Series.Create(s_profileAges, name: "age"));
        profiles.Add(Series.Create(s_profileGroups, name: "group"));
        var rows = spec.Design.Schema.Transform(profiles);
        var delta = Contrast.Difference(rows, reverse ? 1 : 0, reverse ? 0 : 1, "B-A-at-12");
        return (spec, delta);
    }

    internal static Model Build(RegressionSpec spec, Contrast delta, double scale = 1)
    {
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, scale));
        model.Observe("successes", spec, beta);
        model.Deterministic("theta", delta.Evaluate(beta));
        return model;
    }

    internal static Result Analyze(bool replication, ulong seed, ulong? parent,
        Func<Model, NutsOptions, Posterior> sample)
    {
        var (spec, delta) = Bind(Observed(replication), Expected(replication));
        var rank = DesignRank.Find(spec.Design);
        if (!rank.IsEstimable(delta) || rank.Rank != spec.Design.ColumnCount)
        {
            throw new InvalidDataException("Unestimable contrast or rank deficiency");
        }

        var fit = GeneralizedLinearModel.FitBinomial(spec, 50, 1e-9).GetFitOrThrow();
        var wald = fit.Estimate(delta)[0];
        if (replication && (parent is null || seed == parent))
        {
            return new(wald, null, parent is null ? "StreamIdentityUnknown" : "StreamOverlap");
        }

        var options = new NutsOptions(seed) { Chains = 4, Warmup = 1000, Draws = 2000 };
        return new(wald, sample(Build(spec, delta), options), null);
    }

    internal static Posterior Sample(Model model, NutsOptions options) =>
        model.Sample(options, cancellationToken: TestContext.Current.CancellationToken);

    internal static double[] Reference(string method)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "replication.csv");
        var rows = File.ReadLines(path).Skip(1).Select(line => line.Split(',')).ToDictionary(r => r[0], StringComparer.Ordinal);
        return [.. s_quantities
            .SelectMany(name => rows[method + "-" + name].Skip(1)).Select(s => double.Parse(s, CultureInfo.InvariantCulture))];
    }
}
