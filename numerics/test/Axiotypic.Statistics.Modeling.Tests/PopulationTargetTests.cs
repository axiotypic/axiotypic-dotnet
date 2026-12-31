// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Text;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Modeling;

public sealed class PopulationTargetTests
{
    private static PopulationTarget Target(int trials = 3) =>
        PopulationTarget.Create("rate", "Census 2025", "visit", PopulationPrediction.ProbabilityPerTrial,
            new PopulationCell(At(12, "A"), 1), new PopulationCell(At(12, "B"), trials));

    [Fact]
    public void CountsAreFixedNonnegativeAndHaveAPositiveTotal()
    {
        var profile = At(12, "A");
        Assert.Throws<ArgumentOutOfRangeException>(() => new PopulationCell(profile, -1));
        Assert.Throws<ArgumentException>(() => PopulationTarget.Create("rate", "source", "visit",
            PopulationPrediction.ProbabilityPerTrial, new PopulationCell(profile, 0)));

        PopulationCell[] cells = [new(profile, int.MaxValue), new(profile, int.MaxValue), new(profile, 0)];
        var target = PopulationTarget.Create("rate", "source", "visit", PopulationPrediction.ProbabilityPerTrial, cells);
        cells[0] = new PopulationCell(profile, 1);
        Assert.Equal(2L * int.MaxValue, target.TotalTrials);
        Assert.Equal(0.5, target.Multiplier(0));
        Assert.Equal(0, target.Multiplier(2));
        Assert.Throws<NotSupportedException>(() => ((ICollection)target.Cells).SyncRoot);
    }

    [Fact]
    public void ProfilesMustMatchThePlan()
    {
        var target = PopulationTarget.Create("rate", "source", "visit", PopulationPrediction.ExpectedSuccesses,
            new PopulationCell(Profile.Empty.With("group", "A"), 1));
        Assert.Throws<ArgumentException>(() => Plan().WithPopulation(target));
        Assert.Throws<InvalidOperationException>(() => Plan().WithPopulation(Target()).WithPopulation(Target()));
    }

    [Fact]
    public void AnInterceptOnlyPopulationHasOneRowPerCell()
    {
        var target = PopulationTarget.Create("rate", "Census", "visit", PopulationPrediction.ProbabilityPerTrial,
            new PopulationCell(Profile.Empty, 1), new PopulationCell(Profile.Empty, 3));
        var plan = AnalysisPlan.Create("rate", Formula.Binomial("successes", "trials").On(Formula.Intercept))
            .WithSample(SampleRule.RequireComplete("cell")).WithPopulation(target);
        var data = Data(Original);
        var request = RunRequest.Original(1);
        Assert.Empty(plan.Check(data, request).Issues);

        var population = plan.Bind(data, request).Population!;
        Assert.Equal((2, 1), (population.Design.RowCount, population.Design.ColumnCount));
        Assert.Equal(1, population.Design[0, 0]);
        Assert.Equal(1, population.Design[1, 0]);
        Assert.Equal([data.RowCount, data.RowCount], population.Support.Select(cell => cell.RowCount));
    }

    [Fact]
    public void EachStudyChecksTheSameCellsInItsOwnRanges()
    {
        var target = PopulationTarget.Create("rate", "source", "visit", PopulationPrediction.ProbabilityPerTrial,
            new PopulationCell(At(14, "A"), 1));
        var plan = Plan().WithPopulation(target);
        var data = Data(Original);
        var issue = Assert.Single(plan.Check(data, OriginalRequest).Issues, i => i.Code == RunIssueCode.OutsideObservedRange);
        Assert.True(issue.StopsBinding);
        Assert.Equal("rate", issue.EstimandId);

        var allowed = Plan().WithPopulation(target.AllowExtrapolation());
        var original = allowed.Bind(data, OriginalRequest);
        var replication = allowed.Bind(Data(Replication), ReplicationRequest);
        Assert.Contains(original.Notes, i => i.Code == RunIssueCode.OutsideObservedRange && !i.StopsBinding);
        Assert.True(original.Population!.IsExtrapolation);
        Assert.False(replication.Population!.IsExtrapolation);
        original.Population.RequireSameTarget(replication.Population);
    }

    [Fact]
    public void CellMessagesShortenThePopulationNameAndKeepItsId()
    {
        var id = "rate-" + new string('p', 10_000);
        var cells = Enumerable.Range(10, 20).Select(age => new PopulationCell(At(age, "C"), 1)).ToArray();
        var target = PopulationTarget.Create(id, "source", "visit", PopulationPrediction.ProbabilityPerTrial, cells);
        var rows = Original.Where(cell => cell.Group != "C").ToArray();
        var request = RunRequest.Original(1).WithExpectedGrid(BinomialGrid.Create(["A", "B"], [8, 10, 12], 10));
        var issues = Plan().WithPopulation(target).Check(Data(rows), request).Issues;

        // Group C has neither observed ranges nor an estimable logit.
        Assert.Equal(cells.Length, issues.Count(issue => issue.Code == RunIssueCode.OutsideObservedRange));
        Assert.Equal(cells.Length, issues.Count(issue => issue.Code == RunIssueCode.EstimandUnsupported));
        Assert.All(issues, issue =>
        {
            Assert.Equal(id, issue.EstimandId);
            Assert.Contains("rate-", issue.Message, StringComparison.Ordinal);
        });
        Assert.InRange(issues.Sum(issue => issue.Message.Length), 1, 500 * issues.Count);
    }

    [Fact]
    public void TheGridStaysInOriginalUnitsWhenTheStudyLearnsItsOwnCenter()
    {
        var plan = Plan(Center.Mean).WithPopulation(Target());
        var first = plan.Bind(Data(Original), OriginalRequest).Population!;
        var second = plan.Bind(Data(Replication), ReplicationRequest).Population!;
        first.RequireSameTarget(second);

        // Age 12 is two years above the original study mean and at the replication mean.
        Assert.Equal([1, 2, 1, 0, 2, 0], first.Design.RowSpan(1).ToArray());
        Assert.Equal([1, 0, 1, 0, 0, 0], second.Design.RowSpan(1).ToArray());
    }

    [Fact]
    public void PermissionCannotSupplyAnUnknownSlope()
    {
        // One age in group B identifies its logit at that age only.
        var rows = Original.Where(cell => cell.Group != "B" || cell.Age == 10).ToArray();
        var plan = AnalysisPlan.Create("rate", ReplicationStudy.Formula(Center.At(10)))
            .WithPopulation(Target().AllowExtrapolation())
            .WithSample(SampleRule.RequireComplete("cell")).WithUnit("age", "year");
        var issues = plan.Check(Data(rows), RunRequest.Original(1)).Issues;
        Assert.Contains(issues, issue => issue.Code == RunIssueCode.EstimandUnsupported && issue.StopsBinding);
    }

    [Fact]
    public void PopulationChangesAreReportedAndCannotBeReplayedOrCompared()
    {
        var data = Data(Original);
        var plan = Plan().WithPopulation(Target());
        var bound = plan.Bind(data, OriginalRequest);
        var record = RunRecordTests.Finish(bound, MethodOutcome.Succeeded(bound, Wald, [RunRecordTests.WaldEffect()]),
            MethodOutcome.Failed(bound, Nuts, "No start had a finite density."));
        using var stream = new MemoryStream();
        record.Save(stream);
        stream.Position = 0;
        var loaded = RunRecord.Load(stream);
        Assert.Empty(PlanDifference.Find(plan, loaded.Plan));
        var changed = Plan().WithPopulation(Target(4));
        Assert.Equal(PlanPart.Population, Assert.Single(PlanDifference.Find(loaded.Plan, changed)).Part);
        Assert.Contains(changed.Check(data, RunRequest.Replay(loaded)).Issues, i => i.Code == RunIssueCode.ReplayPlanChanged);
        var other = changed.Bind(Data(Replication), ReplicationRequest);
        Assert.Throws<ArgumentException>(() => bound.Population!.RequireSameTarget(other.Population!));
    }

    [Fact]
    public void VersionThreePreservesTheScaleGroupChoicesAndPolicy()
    {
        var target = PopulationTarget.Create("count", "source", "visit", PopulationPrediction.ExpectedSuccesses,
            new PopulationCell(At(12, "A"), 1, PopulationGroup.NewGroup),
            new PopulationCell(At(12, "B"), 3, PopulationGroup.AverageOverGroups)).AllowExtrapolation();
        using var stream = new MemoryStream();
        Plan().WithPopulation(target).Save(stream);
        var json = Encoding.UTF8.GetString(stream.ToArray());
        Assert.Contains("\"version\": 3", json, StringComparison.Ordinal);
        Assert.Contains("\"expectedSuccesses\"", json, StringComparison.Ordinal);
        Assert.Contains("\"newGroup\"", json, StringComparison.Ordinal);
        Assert.Contains("\"averageOverGroups\"", json, StringComparison.Ordinal);
        stream.Position = 0;
        var loaded = AnalysisPlan.Load(stream).Population!;
        Assert.True(loaded.AllowsExtrapolation);
        Assert.Equal(PopulationPrediction.ExpectedSuccesses, loaded.Prediction);
        Assert.Equal(PopulationGroup.NewGroup, loaded.Cells[0].Group);
        Assert.Equal(PopulationGroup.AverageOverGroups, loaded.Cells[1].Group);
        Invalid("newGroup", "unknown");
        Invalid("\"trials\": 3", "\"trials\": -1");
        Invalid("\"version\": 3", "\"version\": 2");

        void Invalid(string before, string after)
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(json.Replace(before, after, StringComparison.Ordinal)));
            Assert.Throws<FormatException>(() => AnalysisPlan.Load(input));
        }
    }
}
