// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed class FrontDoorTests
{
    [Fact]
    public void AMeasuredMediatorIdentifiesTheEffectDespiteAHiddenCommonCause()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var m = builder.Observed("M");
        var y = builder.Observed("Y");
        var u = builder.Latent("U");
        var question = builder.Arrow(t, m).Arrow(m, y).Arrow(u, t).Arrow(u, y).Build().TotalEffect(t, y);

        Assert.False(question.HasAdjustmentSet());
        Assert.Null(question.CheckAdjustment(m).Formula);
        foreach (var check in new[] { question.CheckFrontDoor(m), question.FindFrontDoorSet() })
        {
            Assert.Same(question, check.Question);
            Assert.Equal("Front-door criterion", check.Rule);
            Assert.True(check.Report.Passed);
            Assert.Empty(check.Report.Diagnostics);
            Assert.Equal([m], check.Variables);
            Assert.True(check.HasFormula);
            var formula = Assert.IsType<FrontDoorFormula>(check.Formula);
            Assert.Same(question, formula.Question);
            Assert.Same(check.Variables, formula.Variables);
            Assert.Equal("P(y | do(t)) = sum over m of P(m | t) * sum over t' of P(y | m, t') P(t')", formula.Expression);
            Assert.Contains("Each treatment level must occur with each joint value", formula.SupportRequirement, StringComparison.Ordinal);
        }

        Assert.Null(question.FindAdjustmentSet().Formula);
        Assert.Equal([t, m, y], Assert.Single(question.CheckFrontDoor().Report.Diagnostics).Path);

        var direct = builder.Arrow(t, y).Build().TotalEffect(t, y);
        var bypass = Assert.Single(direct.CheckFrontDoor(m).Report.Diagnostics);
        Assert.Equal(FrontDoorCode.UninterceptedCausalPath, bypass.Code);
        Assert.Equal([t, y], bypass.Path);
        Assert.Equal([t, y], Assert.Single(direct.FindFrontDoorSet().Report.Diagnostics).Path);
    }

    [Fact]
    public void ConditioningOnTreatmentCanOpenASecondBackDoor()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var m = builder.Observed("M");
        var y = builder.Observed("Y");
        var u = builder.Latent("U");
        var v = builder.Latent("V");
        builder.Arrow(t, m).Arrow(m, y).Arrow(u, t).Arrow(u, y).Arrow(v, m);
        var check = builder.Arrow(v, t).Build().TotalEffect(t, y).CheckFrontDoor(m);
        Assert.Null(check.Formula);
        Assert.Collection(check.Report.Diagnostics,
            first =>
            {
                Assert.Equal(FrontDoorCode.TreatmentBackDoor, first.Code);
                Assert.Equal([t, v, m], first.Path);
            },
            second =>
            {
                Assert.Equal(FrontDoorCode.OutcomeBackDoor, second.Code);
                Assert.Equal([m, v, t, u, y], second.Path);
                Assert.Equal([(v, m), (v, t), (u, t), (u, y)], second.Arrows.Select(arrow => (arrow.From, arrow.To)));
            });
        Assert.Contains("M <- V (latent) -> T <- U (latent) -> Y", check.Report.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AHiddenCauseOfMediatorAndOutcomeFailsOnlyTheThirdCondition()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var m = builder.Observed("M");
        var y = builder.Observed("Y");
        var u = builder.Latent("U");
        var v = builder.Latent("V");
        var question = builder.Arrow(t, m).Arrow(m, y).Arrow(u, t).Arrow(u, y)
            .Arrow(v, m).Arrow(v, y).Build().TotalEffect(t, y);
        var diagnostic = Assert.Single(question.CheckFrontDoor(m).Report.Diagnostics);
        Assert.Equal(FrontDoorCode.OutcomeBackDoor, diagnostic.Code);
        Assert.Equal([m, v, y], diagnostic.Path);
        Assert.Null(question.FindFrontDoorSet().Formula);
    }

    [Fact]
    public void RemovingOneMemberCanExposeAPathThatRemovingTwoAvoids()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var a = builder.Observed("A");
        var b = builder.Observed("B");
        var c = builder.Observed("C");
        var d = builder.Latent("D");
        var y = builder.Observed("Y");
        var question = builder.Arrow(t, a).Arrow(a, y).Arrow(b, y).Arrow(c, y)
            .Arrow(d, b).Arrow(d, c).Build().TotalEffect(t, y);

        Assert.NotNull(question.CheckFrontDoor(a).Formula);
        var rejected = question.CheckFrontDoor(a, b);
        Assert.Equal([b, d, c, y], Assert.Single(rejected.Report.Diagnostics).Path);
        var inputs = new[] { c, b, a, b };
        var all = question.CheckFrontDoor(inputs);
        inputs[0] = d;
        Assert.Equal([a, b, c], all.Formula!.Variables);
        Assert.NotNull(question.FindFrontDoorSet().Formula);
    }

    [Fact]
    public void TheSetCanNeedAMemberOutsideEveryCausalPath()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var a = builder.Observed("A");
        var c = builder.Observed("C");
        var y = builder.Observed("Y");
        var d = builder.Latent("D");
        var question = builder.Arrow(t, a).Arrow(a, y).Arrow(d, a).Arrow(d, c).Arrow(c, y)
            .Build().TotalEffect(t, y);

        Assert.Equal([a, d, c, y], Assert.Single(question.CheckFrontDoor(a).Report.Diagnostics).Path);
        Assert.Null(question.CheckFrontDoor(c).Formula);
        Assert.Equal([a, c], question.FindFrontDoorSet().Formula!.Variables);

        // Once V rules out C, the search must resume at C to rule out A as well.
        var v = builder.Latent("V");
        var changed = builder.Arrow(v, c).Arrow(v, y).Build().TotalEffect(t, y);
        Assert.Equal([t, a, y], Assert.Single(changed.FindFrontDoorSet().Report.Diagnostics).Path);
    }

    [Fact]
    public void ASetCanNeedThousandsOfParallelMediators()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var y = builder.Observed("Y");
        var u = builder.Latent("U");
        builder.Arrow(u, t).Arrow(u, y);
        for (var i = 0; i < 10_000; i++)
        {
            var m = builder.Observed($"M{i}");
            builder.Arrow(t, m).Arrow(m, y);
        }

        var question = builder.Build().TotalEffect(t, y);
        Assert.Equal(10_000, question.FindFrontDoorSet().Formula!.Variables.Count);
    }

    [Fact]
    public void OnlyAnObservedMemberOfThisGraphCanSupplyTheFormula()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var m = builder.Latent("M");
        var y = builder.Observed("Y");
        var dag = builder.Arrow(t, m).Arrow(m, y).Build();
        var question = dag.TotalEffect(t, y);

        Assert.Throws<ArgumentNullException>("mediators", () => question.CheckFrontDoor(null!));
        Assert.Throws<ArgumentNullException>("mediators", () => question.CheckFrontDoor([null!]));
        foreach (var invalid in new[] { t, y, new DagBuilder().Observed("M"), builder.Observed("late") })
        {
            Assert.Throws<ArgumentException>("mediators", () => question.CheckFrontDoor(invalid));
        }

        var latent = Assert.Single(question.CheckFrontDoor(m).Report.Diagnostics);
        Assert.Equal(FrontDoorCode.LatentInput, latent.Code);
        Assert.Equal([m], latent.Variables);
        Assert.Equal(FrontDoorCode.NoFrontDoorSet, Assert.Single(question.FindFrontDoorSet().Report.Diagnostics).Code);

        foreach (var unsupported in new[] { dag.TotalEffect(m, y), dag.TotalEffect(t, m), dag.TotalEffect(y, t) })
        {
            foreach (var check in new[] { unsupported.CheckFrontDoor(), unsupported.FindFrontDoorSet() })
            {
                Assert.Null(check.Formula);
                Assert.False(check.HasFormula);
                Assert.Equal(unsupported.IsSupported ? FrontDoorCode.NoCausalPath : FrontDoorCode.LatentEndpoint,
                    Assert.Single(check.Report.Diagnostics).Code);
            }
        }
    }

    [Fact]
    public void PracticeCannotInterceptTheDirectEffectOfTutoring()
    {
        var graph = ReferenceGraphs.Find("tutoringLatentResources").Graph;
        var dag = DagReferenceTests.Build(graph);
        DagVariable Get(string name) => dag.Variables[graph.IndexOf(name)];
        var question = dag.TotalEffect(Get("tutoring"), Get("passed"));
        var result = question.FindFrontDoorSet();
        Assert.Null(result.Formula);
        Assert.Empty(result.Variables);
        var failure = Assert.Single(result.Report.Diagnostics);
        Assert.Equal(FrontDoorCode.NoFrontDoorSet, failure.Code);
        Assert.Equal([question.Treatment, question.Outcome], failure.Path);
    }
}
