// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

// The two studies in docs/statistical-replication.md. They have different ages, numbers of trials and row orders.
internal static class StudyExample
{
    internal const string Effect = "B-A-at-12";

    internal sealed record Cell(string? Id, string Group, double Age, int Successes, int Trials);

    internal static readonly Cell[] Original =
    [
        new("o1", "A", 8, 2, 10), new("o2", "A", 10, 3, 10), new("o3", "A", 12, 4, 10),
        new("o4", "B", 8, 3, 10), new("o5", "B", 10, 5, 10), new("o6", "B", 12, 7, 10),
        new("o7", "C", 8, 4, 10), new("o8", "C", 10, 6, 10), new("o9", "C", 12, 8, 10),
    ];

    internal static readonly Cell[] Replication =
    [
        new("r1", "C", 10, 9, 20), new("r2", "C", 12, 13, 20), new("r3", "C", 14, 16, 20),
        new("r4", "B", 10, 11, 20), new("r5", "B", 12, 14, 20), new("r6", "B", 14, 17, 20),
        new("r7", "A", 10, 6, 20), new("r8", "A", 12, 9, 20), new("r9", "A", 14, 12, 20),
    ];

    internal static RunRequest OriginalRequest => Request([8, 10, 12], 10);
    internal static RunRequest ReplicationRequest => Request([10, 12, 14], 20);

    internal static RunRequest Request(double[] ages, int trials, params string[] groups) =>
        RunRequest.Original(4101).WithExpectedGrid(BinomialGrid.Create(groups.Length == 0 ? ["A", "B", "C"] : groups, ages, trials));

    internal static RegressionFormula Formula(Center? center = null, string[]? levels = null) =>
        Modeling.Formula.Binomial("successes", "trials").On(Modeling.Formula.Intercept +
            (Modeling.Formula.Continuous<double>("age", center ?? Center.At(10)) *
             Modeling.Formula.Categorical("group", Coding.Treatment("A"), levels ?? ["A", "B", "C"])), Link.Logit);

    internal static Profile At(double age, string group) => Profile.Empty.With("age", age).With("group", group);

    internal static Estimand Difference => Estimand.LogOddsRatio(Effect, At(12, "B"), At(12, "A"));

    internal static SampleRule Rule =>
        SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials");

    internal static AnalysisPlan Plan(Estimand? quantity = null, Center? center = null) =>
        AnalysisPlan.Create("task-success-v1", Formula(center)).WithUnit("age", "year").WithSample(Rule)
            .WithEstimand(quantity ?? Difference);

    internal static StudyData Study(IEnumerable<Cell> cells) => StudyData.FromFrame("study", "v1", Frame(cells)).WithUnit("age", "year");

    internal static DataFrame Frame(IEnumerable<Cell> source)
    {
        var cells = source.ToArray();
        return
        [
            Series.Create(Array.ConvertAll(cells, cell => cell.Id!), name: "cell"),
            Series.Create(Array.ConvertAll(cells, cell => cell.Age), name: "age"),
            Series.Create(Array.ConvertAll(cells, cell => cell.Group), name: "group"),
            Series.Create(Array.ConvertAll(cells, cell => cell.Successes), name: "successes"),
            Series.Create(Array.ConvertAll(cells, cell => cell.Trials), name: "trials"),
        ];
    }

    // Check and Bind must agree, so every test that looks at the issues looks at both.
    internal static IReadOnlyList<RunIssue> Issues(AnalysisPlan plan, StudyData data, RunRequest request)
    {
        var check = plan.Check(data, request);
        if (check.Issues.Any(issue => issue.IsBlocking))
        {
            var error = Assert.Throws<InvalidOperationException>(check.ThrowIfInvalid);
            Assert.Equal(error.Message, Assert.Throws<InvalidOperationException>(() => plan.Bind(data, request)).Message);
        }
        else
        {
            check.ThrowIfInvalid();
            Assert.Equal(check.Issues.Select(issue => issue.ToString()), plan.Bind(data, request).Issues.Select(issue => issue.ToString()));
        }

        return check.Issues;
    }
}
