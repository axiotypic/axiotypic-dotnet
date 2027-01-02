// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed class FrontDoorTests
{
    [Fact]
    public void AMeasuredMediatorIdentifiesTheEffectDespiteAHiddenCommonCause()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var m = builder.AddObservedVariable("M");
        var y = builder.AddObservedVariable("Y");
        var u = builder.AddLatentVariable("U");
        builder.AddArrow(t, m);
        builder.AddArrow(m, y);
        builder.AddArrow(u, t);
        builder.AddArrow(u, y);
        var question = builder.Build().TotalEffect(t, y);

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

        builder.AddArrow(t, y);
        var direct = builder.Build().TotalEffect(t, y);
        var bypass = Assert.Single(direct.CheckFrontDoor(m).Report.Diagnostics);
        Assert.Equal(FrontDoorCode.UninterceptedCausalPath, bypass.Code);
        Assert.Equal([t, y], bypass.Path);
        Assert.Equal([t, y], Assert.Single(direct.FindFrontDoorSet().Report.Diagnostics).Path);
    }

    [Fact]
    public void ConditioningOnTreatmentCanOpenASecondBackDoor()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var m = builder.AddObservedVariable("M");
        var y = builder.AddObservedVariable("Y");
        var u = builder.AddLatentVariable("U");
        var v = builder.AddLatentVariable("V");
        builder.AddArrow(t, m);
        builder.AddArrow(m, y);
        builder.AddArrow(u, t);
        builder.AddArrow(u, y);
        builder.AddArrow(v, m);
        builder.AddArrow(v, t);
        var check = builder.Build().TotalEffect(t, y).CheckFrontDoor(m);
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
        var t = builder.AddObservedVariable("T");
        var m = builder.AddObservedVariable("M");
        var y = builder.AddObservedVariable("Y");
        var u = builder.AddLatentVariable("U");
        var v = builder.AddLatentVariable("V");
        builder.AddArrow(t, m);
        builder.AddArrow(m, y);
        builder.AddArrow(u, t);
        builder.AddArrow(u, y);
        builder.AddArrow(v, m);
        builder.AddArrow(v, y);
        var question = builder.Build().TotalEffect(t, y);
        var diagnostic = Assert.Single(question.CheckFrontDoor(m).Report.Diagnostics);
        Assert.Equal(FrontDoorCode.OutcomeBackDoor, diagnostic.Code);
        Assert.Equal([m, v, y], diagnostic.Path);
        Assert.Null(question.FindFrontDoorSet().Formula);
    }

    [Fact]
    public void RemovingOneMemberCanExposeAPathThatRemovingTwoAvoids()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        var c = builder.AddObservedVariable("C");
        var d = builder.AddLatentVariable("D");
        var y = builder.AddObservedVariable("Y");
        builder.AddArrow(t, a);
        builder.AddArrow(a, y);
        builder.AddArrow(b, y);
        builder.AddArrow(c, y);
        builder.AddArrow(d, b);
        builder.AddArrow(d, c);
        var question = builder.Build().TotalEffect(t, y);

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
        var t = builder.AddObservedVariable("T");
        var a = builder.AddObservedVariable("A");
        var c = builder.AddObservedVariable("C");
        var y = builder.AddObservedVariable("Y");
        var d = builder.AddLatentVariable("D");
        builder.AddArrow(t, a);
        builder.AddArrow(a, y);
        builder.AddArrow(d, a);
        builder.AddArrow(d, c);
        builder.AddArrow(c, y);
        var question = builder.Build().TotalEffect(t, y);

        Assert.Equal([a, d, c, y], Assert.Single(question.CheckFrontDoor(a).Report.Diagnostics).Path);
        Assert.Null(question.CheckFrontDoor(c).Formula);
        Assert.Equal([a, c], question.FindFrontDoorSet().Formula!.Variables);

        // Once V rules out C, the search must resume at C to rule out A as well.
        var v = builder.AddLatentVariable("V");
        builder.AddArrow(v, c);
        builder.AddArrow(v, y);
        var changed = builder.Build().TotalEffect(t, y);
        Assert.Equal([t, a, y], Assert.Single(changed.FindFrontDoorSet().Report.Diagnostics).Path);
    }

    [Fact]
    public void ASetCanNeedThousandsOfParallelMediators()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        var u = builder.AddLatentVariable("U");
        builder.AddArrow(u, t);
        builder.AddArrow(u, y);
        for (var i = 0; i < 10_000; i++)
        {
            var m = builder.AddObservedVariable($"M{i}");
            builder.AddArrow(t, m);
            builder.AddArrow(m, y);
        }

        var question = builder.Build().TotalEffect(t, y);
        Assert.Equal(10_000, question.FindFrontDoorSet().Formula!.Variables.Count);
    }

    [Fact]
    public void OnlyAnObservedMemberOfThisGraphCanSupplyTheFormula()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var m = builder.AddLatentVariable("M");
        var y = builder.AddObservedVariable("Y");
        builder.AddArrow(t, m);
        builder.AddArrow(m, y);
        var dag = builder.Build();
        var question = dag.TotalEffect(t, y);

        Assert.Throws<ArgumentNullException>("mediators", () => question.CheckFrontDoor(null!));
        Assert.Throws<ArgumentNullException>("mediators", () => question.CheckFrontDoor([null!]));
        foreach (var invalid in new[] { t, y, new DagBuilder().AddObservedVariable("M"), builder.AddObservedVariable("late") })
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
