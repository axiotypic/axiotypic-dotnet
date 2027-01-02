// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

internal static class TutoringStudy
{
    public static OutcomeComparison Compare()
    {
        // Prior attainment affects both the choice of tutoring and the chance of passing.
        var builder = new DagBuilder();
        var prior = builder.AddObservedVariable("prior");
        var tutoring = builder.AddObservedVariable("tutoring");
        var passed = builder.AddObservedVariable("passed");
        builder.AddArrow(prior, tutoring);
        builder.AddArrow(prior, passed);
        builder.AddArrow(tutoring, passed);
        var graph = builder.Build();
        var question = graph.TotalEffect(tutoring, passed);

        // Expand the four groups to one row per student.
        var rows = new List<(int Prior, int Tutoring, int Passed)>();
        foreach (var (high, tutored, passes, count) in new[] { (0, 0, 4, 20), (0, 1, 32, 80), (1, 0, 56, 80), (1, 1, 16, 20) })
        {
            for (int i = 0; i < count; i++)
            {
                rows.Add((high, tutored, i < passes ? 1 : 0));
            }
        }

        DataFrame students = [
            Series.Create(rows.Select(row => row.Prior).ToArray(), name: "prior"),
            Series.Create(rows.Select(row => row.Tutoring).ToArray(), name: "tutoring"),
            Series.Create(rows.Select(row => row.Passed).ToArray(), name: "passed")
        ];

        // Allow the effect to vary with prior attainment. Predict twice for each of the same 200 students.
        var terms = Formula.Continuous<int>("tutoring") * Formula.Continuous<int>("prior");
        var recipe = Formula.Bernoulli("passed").On(Formula.Intercept + terms);
        var plan = question.AdjustFor(prior).BindOutcome(recipe, students).RequirePlan();
        return plan.Compare(treated: 1, control: 0);
    }
}
