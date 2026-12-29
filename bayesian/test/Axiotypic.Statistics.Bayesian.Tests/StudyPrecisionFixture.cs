// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Bayesian.ReplicationFixture;

namespace Axiotypic.Statistics.Bayesian;

internal static class StudyPrecisionFixture
{
    internal const string Method = "nuts";
    internal const string ContrastId = "B-A-at-12";

    internal static AnalysisPlan Plan(int warmup = 1000, int draws = 2000)
    {
        var age = Formula.Continuous<double>("age", Center.At(10));
        var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
        var at12 = Profile.Empty.With("age", 12.0);
        return AnalysisPlan.Create("task-success", Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
            .WithUnit("age", "year")
            .WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "trials"))
            .WithEstimand(Estimand.LogOddsRatio(ContrastId, at12.With("group", "B"), at12.With("group", "A")))
            .WithMethod(WaldLogit.Plan("wald", new CountFitOptions(), 0.95, ContrastId))
            .WithMethod(StudyPrecision.Plan(Method, ContrastId, 0.01, 0.05, warmup: warmup, draws: draws));
    }

    internal static BoundAnalysis BindStudy(AnalysisPlan plan, bool replication, ulong seed, RunRecord? parent)
    {
        var cells = Observed(replication);
        var grid = Expected(replication);
        DataFrame frame =
        [
            Series.Create(cells.Select(c => c.Id).ToArray(), name: "cell"),
            Series.Create(cells.Select(c => c.Age).ToArray(), name: "age"),
            Series.Create(cells.Select(c => c.Group).ToArray(), name: "group"),
            Series.Create(cells.Select(c => c.Successes).ToArray(), name: "successes"),
            Series.Create(cells.Select(c => c.Trials).ToArray(), name: "trials"),
        ];
        var data = StudyData.FromFrame(replication ? "replication" : "original", "v1", frame).WithUnit("age", "year");
        var request = parent is null ? RunRequest.Original(seed) : RunRequest.Replicate(parent, seed, "Disjoint cohorts");
        return plan.Bind(data, request.WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], grid.Ages, grid.Trials)));
    }

    internal static (RunRecord Record, StudyPrecisionFit Fit) FitStudy(BoundAnalysis bound)
    {
        var token = TestContext.Current.CancellationToken;
        var run = bound.StartRun();
        run.Record(WaldLogit.Run(bound, "wald", token).Outcome);
        var fit = StudyPrecision.Run(bound, Method, token);
        run.Record(fit.Outcome);
        return (run.Finish(), fit);
    }
}
