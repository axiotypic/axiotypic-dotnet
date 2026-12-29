// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Modeling;

/// <summary>The plan and the two studies in <c>docs/statistical-replication.md</c>. Both sets of counts are made up.</summary>
internal static class ReplicationStudy
{
    internal const string Effect = "B-A-at-12";
    internal const string Wald = "wald";
    internal const string Nuts = "nuts";

    /// <summary>One row, which holds the trials of one group at one age.</summary>
    internal sealed record Cell(string Id, string Group, double Age, int Successes, int Trials);

    internal static Cell[] Original =>
    [
        new("o1", "A", 8, 2, 10), new("o2", "A", 10, 3, 10), new("o3", "A", 12, 4, 10),
        new("o4", "B", 8, 3, 10), new("o5", "B", 10, 5, 10), new("o6", "B", 12, 7, 10),
        new("o7", "C", 8, 4, 10), new("o8", "C", 10, 6, 10), new("o9", "C", 12, 8, 10),
    ];

    internal static Cell[] Replication =>
    [
        new("r1", "C", 10, 9, 20), new("r2", "C", 12, 13, 20), new("r3", "C", 14, 16, 20),
        new("r4", "B", 10, 11, 20), new("r5", "B", 12, 14, 20), new("r6", "B", 14, 17, 20),
        new("r7", "A", 10, 6, 20), new("r8", "A", 12, 9, 20), new("r9", "A", 14, 12, 20),
    ];

    internal static RunRequest OriginalRequest => Request(4101, [8, 10, 12], 10);

    internal static RunRequest ReplicationRequest => Request(9203, [10, 12, 14], 20);

    /// <summary>The plan of the example, or one that differs from it in the center or in the estimand.</summary>
    internal static AnalysisPlan Plan(Center? center = null, Estimand? effect = null)
    {
        effect ??= Estimand.LogOddsRatio(Effect, At(12, "B"), At(12, "A"));
        return AnalysisPlan.Create("task-success-v1", Formula(center ?? Center.At(10)))
            .WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
            .WithEstimand(effect)
            .WithMethod(MethodSpec.Create(Wald, "wald-logit", 1, effect.Id)
                .WithSettings(MethodValues.Empty.With("level", 0.95).With("maxIterations", 50).With("tolerance", 1e-9)))
            .WithMethod(MethodSpec.Create(Nuts, "nuts-logit", 1, effect.Id)
                .WithSettings(MethodValues.Empty.With("chains", 4).With("warmup", 1000).With("draws", 2000).With("level", 0.95)
                    .With("priorMean", 0).With("priorStandardDeviation", 1))
                .WithStreams(RandomStreamOperation.BayesianFit, 4));
    }

    internal static RegressionFormula Formula(Center center)
    {
        var age = Modeling.Formula.Continuous<double>("age", center);
        var group = Modeling.Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
        return Modeling.Formula.Binomial("successes", "trials").On(Modeling.Formula.Intercept + age * group);
    }

    internal static Profile At(double age, string group) => Profile.Empty.With("age", age).With("group", group);

    internal static RunRequest Request(ulong seed, double[] ages, int trials) =>
        RunRequest.Original(seed).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], ages, trials));

    internal static StudyData Data(IReadOnlyCollection<Cell> cells, string id = "study", string? unit = "year")
    {
        var data = StudyData.FromFrame(id, "v1", Frame(cells));
        return unit is null ? data : data.WithUnit("age", unit);
    }

    internal static DataFrame Frame(IReadOnlyCollection<Cell> cells) =>
    [
        Series.Create(cells.Select(cell => cell.Id).ToArray(), name: "cell"),
        Series.Create(cells.Select(cell => cell.Age).ToArray(), name: "age"),
        Series.Create(cells.Select(cell => cell.Group).ToArray(), name: "group"),
        Series.Create(cells.Select(cell => cell.Successes).ToArray(), name: "successes"),
        Series.Create(cells.Select(cell => cell.Trials).ToArray(), name: "trials"),
    ];
}
