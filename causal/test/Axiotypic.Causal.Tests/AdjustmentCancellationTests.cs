// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed class AdjustmentCancellationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(ReferenceGraphTests.Names), MemberType = typeof(ReferenceGraphTests))]
    public void BothOverloadsReturnTheSamePrefixAtEveryLimit(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var graph = reference.Graph;
        var dag = DagReferenceTests.Build(graph);
        foreach (var entry in reference.Adjustment)
        {
            var treatment = dag.Variables[graph.IndexOf(entry.Treatment)];
            var outcome = dag.Variables[graph.IndexOf(entry.Outcome)];
            var question = dag.TotalEffect(treatment, outcome);
            var count = entry.Minimal.Count;
            Func<int, AdjustmentSets> originalSearch = question.MinimalAdjustmentSets;
            var all = originalSearch(count + 1);
            Assert.Equal(entry.Minimal.Select(graph.SetOf).Order(),
                all.Sets.Select(set => graph.SetOf(set.Variables.Select(v => v.Id))).Order());

            for (var limit = 0; limit <= count + 1; limit++)
            {
                var original = originalSearch(limit);
                var result = question.MinimalAdjustmentSets(limit, Token);
                Assert.Equal(count > 0, result.HasAdjustmentSet);
                Assert.Equal(count <= limit, result.IsComplete);
                Assert.Equal(original.HasAdjustmentSet, result.HasAdjustmentSet);
                Assert.Equal(original.IsComplete, result.IsComplete);
                Assert.Equal(original.Report.Diagnostics.Select(d => d.Code), result.Report.Diagnostics.Select(d => d.Code));
                Assert.Equal(Math.Min(count, limit), result.Sets.Count);
                Assert.Equal(original.Sets.Count, result.Sets.Count);
                for (var i = 0; i < result.Sets.Count; i++)
                {
                    Assert.Equal(all.Sets[i].Variables, result.Sets[i].Variables);
                    Assert.Equal(original.Sets[i].Variables, result.Sets[i].Variables);
                }
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellationPrecedesAResultButNotAnInvalidLimit(bool latent)
    {
        var builder = new DagBuilder();
        var t = latent ? builder.AddLatentVariable("T") : builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        var canceled = new CancellationToken(canceled: true);
        Assert.Throws<ArgumentOutOfRangeException>("maxResults", () => question.MinimalAdjustmentSets(-1, canceled));
        foreach (var limit in new[] { 0, 1 })
        {
            var error = Assert.Throws<OperationCanceledException>(() => question.MinimalAdjustmentSets(limit, canceled));
            Assert.Equal(canceled, error.CancellationToken);
        }

        var result = question.MinimalAdjustmentSets(1, Token);
        Assert.Equal(!latent, result.HasAdjustmentSet);
        Assert.Equal(!latent, result.IsComplete);
    }

    [Fact]
    public void AStoppedExistenceCheckCannotReportThatNoSetExists()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        var u = builder.AddLatentVariable("U");
        builder.AddArrow(u, t);
        builder.AddArrow(u, y);
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var error = Assert.Throws<OperationCanceledException>(() => question.MinimalAdjustmentSets(0, variable =>
        {
            if (variable == u)
            {
                source.Cancel();
            }
        }, source.Token));

        Assert.Equal(source.Token, error.CancellationToken);
        var result = question.MinimalAdjustmentSets(0, Token);
        Assert.False(result.HasAdjustmentSet);
        Assert.True(result.IsComplete);
        Assert.Empty(result.Sets);
    }

    [Theory]
    [InlineData(0, 1, "T")] // Existence check.
    [InlineData(2, 1, "Y")] // The first branch has yet to produce a set.
    [InlineData(1, 2, "A")] // The next branch would prove that the list is truncated.
    [InlineData(2, 3, "B")] // The final branch would prove that the list is complete.
    public void CancellationDuringTraversalLeavesTheQuestionReusable(int limit, int branch, string variable)
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        builder.AddArrow(t, y);
        builder.AddArrow(a, t);
        builder.AddArrow(a, b);
        builder.AddArrow(b, y);
        var question = builder.Build().TotalEffect(t, y);

        // The path T <- A -> B -> Y first yields A, then B. Each branch starts from T.
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var branches = 0;
        void Expanding(DagVariable current)
        {
            Assert.False(source.IsCancellationRequested);
            if (current == t)
            {
                branches++;
            }

            if (branches == branch && current.Id == variable)
            {
                source.Cancel();
            }
        }

        var error = Assert.Throws<OperationCanceledException>(() =>
            question.MinimalAdjustmentSets(limit, Expanding, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(branch, branches);

        var result = question.MinimalAdjustmentSets(2, Token);
        Assert.True(result.HasAdjustmentSet);
        Assert.True(result.IsComplete);
        Assert.Equal([[a], [b]], result.Sets.Select(set => set.Variables));
    }
}
