// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed class AdjustmentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AnArrowAloneNeedsObservedEndpointsAndNoAdjustment(bool latentTreatment, bool latentOutcome)
    {
        var builder = new DagBuilder();
        var t = latentTreatment ? builder.Latent("T") : builder.Observed("T");
        var y = latentOutcome ? builder.Latent("Y") : builder.Observed("Y");
        var dag = builder.Arrow(t, y).Build();
        var question = dag.TotalEffect(t, y);
        var check = question.CheckAdjustment();
        var choices = question.FindMinimalAdjustmentSets(1, Token);

        Assert.Same(dag, question.Graph);
        Assert.Equal(!latentTreatment && !latentOutcome, question.IsSupported);
        Assert.Equal(question.IsSupported, check.Report.Passed);
        Assert.Equal(question.IsSupported, choices.HasAdjustmentSet);
        if (question.IsSupported)
        {
            Assert.Empty(check.Formula!.Variables);
            Assert.Empty(Assert.Single(choices.Sets).Variables);
            Assert.True(choices.IsComplete);
            Assert.Empty(question.FindAdjustmentSet().Formula!.Variables);
            Assert.Empty(question.FindOptimalAdjustmentSet().Formula!.Variables);
            Assert.True(dag.CanReach(t, y));
        }
        else
        {
            Assert.Equal(dag.Variables.Where(v => v.IsLatent),
                question.Report.Diagnostics.Select(d => Assert.Single(d.Variables)));
            Assert.All(question.Report.Diagnostics, d => Assert.Equal(AdjustmentCode.LatentEndpoint, d.Code));
            Assert.Same(question.Report, choices.Report);
            Assert.Same(question.Report, check.Report);
            Assert.Same(question.Report, question.FindAdjustmentSet().Report);
            Assert.Same(question.Report, question.FindOptimalAdjustmentSet().Report);
            Assert.Null(check.Formula);
            Assert.Empty(choices.Sets);
        }
    }

    [Theory]
    [InlineData("Z -> T Z -> Y", false, true, true, true)] // Only an open back door joins the endpoints.
    [InlineData("T -> C Y -> C", false, false, true, true)] // Nothing open joins them.
    [InlineData("T -> M M -> Y", true, true, true, true)]
    [InlineData("T -> Y U -> T U -> Y U [latent]", true, true, true, false)] // A latent common cause.
    [InlineData("T [latent] T -> Y", true, true, false, false)]
    [InlineData("T [latent] Z -> T Z -> Y", false, true, false, false)]
    public void ACausalPathIsNotAnOpenTrailASupportedQuestionOrAnAdjustmentSet(string text, bool causal, bool connected,
        bool supported, bool adjustable)
    {
        var graph = Dagitty.Read($"dag {{ {text} }}").Graph;
        var t = graph.GetVariable("T");
        var y = graph.GetVariable("Y");
        var question = graph.TotalEffect(t, y);

        Assert.Equal(causal, question.HasCausalPath);
        Assert.Equal(causal, graph.CanReach(t, y));
        Assert.Equal(connected, graph.TryFindOpenTrail(t, y, [], out _));
        Assert.Equal(supported, question.IsSupported);
        Assert.Equal(adjustable, question.HasAdjustmentSet());
    }

    [Fact]
    public void ReversingAChainCanRequireADescendantOfTheOutcome()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var d = builder.Observed("D");
        var y = builder.Observed("Y");
        var question = builder.Arrow(y, d).Arrow(d, t).Build().TotalEffect(t, y);
        Assert.True(question.IsSupported);
        Assert.Equal(AdjustmentCode.NoCausalPath, Assert.Single(question.Report.Diagnostics).Code);
        var empty = question.CheckAdjustment();
        Assert.Null(empty.Formula);
        var path = Assert.Single(empty.Report.Diagnostics, item => item.Code == AdjustmentCode.OpenBackDoor);
        Assert.Equal([t, d, y], path.Path);
        Assert.Equal([d], path.Variables);
        Assert.Equal([d], question.CheckAdjustment(d).Formula!.Variables);
        Assert.Equal([d], Assert.Single(question.FindMinimalAdjustmentSets(1, Token).Sets).Variables);
        Assert.Null(question.FindOptimalAdjustmentSet().Formula);
    }

    [Fact]
    public void AFormulaTellsAnUnavailableSetFromAnAcceptedEmptySetAndARejectedOne()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var d = builder.Observed("D");
        var y = builder.Observed("Y");
        var question = builder.Arrow(y, d).Arrow(d, t).Build().TotalEffect(t, y);

        // Without a causal path there is no optimal set to check, so the report is the one that describes the endpoints.
        var unavailable = question.FindOptimalAdjustmentSet();
        Assert.False(unavailable.HasFormula);
        Assert.Empty(unavailable.Variables);
        Assert.Same(question.Report, unavailable.Report);
        Assert.True(unavailable.Report.Passed);

        var rejected = question.CheckAdjustment();
        Assert.False(rejected.HasFormula);
        Assert.Empty(rejected.Variables);
        Assert.False(rejected.Report.Passed);

        var direct = new DagBuilder();
        var cause = direct.Observed("T");
        var effect = direct.Observed("Y");
        var accepted = direct.Arrow(cause, effect).Build().TotalEffect(cause, effect).FindOptimalAdjustmentSet();
        Assert.True(accepted.HasFormula);
        Assert.Empty(accepted.Formula.Variables);
        Assert.True(accepted.Report.Passed);
    }

    [Fact]
    public void TheTutoringQuestionDistinguishesConfoundingMediationAndSelection()
    {
        var builder = new DagBuilder();
        var prior = builder.Observed("prior");
        var tutoring = builder.Observed("tutoring");
        var practice = builder.Observed("practice");
        var passed = builder.Observed("passed");
        var reply = builder.Observed("reply");
        var dag = builder.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, practice)
            .Arrow(practice, passed).Arrow(tutoring, passed).Arrow(tutoring, reply).Arrow(passed, reply).Build();
        var question = dag.TotalEffect(tutoring, passed);

        var unadjusted = Assert.Single(question.CheckAdjustment().Report.Diagnostics);
        Assert.Equal(AdjustmentCode.OpenBackDoor, unadjusted.Code);
        Assert.Equal([prior], unadjusted.Variables);
        Assert.Equal([tutoring, prior, passed], unadjusted.Path);
        Assert.Equal([(prior, tutoring), (prior, passed)], unadjusted.Arrows.Select(arrow => (arrow.From, arrow.To)));
        Assert.True(question.CheckAdjustment(prior).Report.Passed);
        var choices = question.FindMinimalAdjustmentSets(1, Token);
        Assert.True(choices.HasAdjustmentSet);
        Assert.True(choices.IsComplete);
        Assert.Equal([prior], Assert.Single(choices.Sets).Variables);
        Assert.Equal([prior], question.FindOptimalAdjustmentSet().Formula!.Variables);

        var blocked = Assert.Single(question.CheckAdjustment(prior, practice).Report.Diagnostics);
        Assert.Equal(AdjustmentCode.BlockedCausalPath, blocked.Code);
        Assert.Equal([tutoring, practice, passed], blocked.Path);
        Assert.Equal([(tutoring, practice), (practice, passed)], blocked.Arrows.Select(arrow => (arrow.From, arrow.To)));
        var selection = question.CheckAdjustment(prior, reply);
        Assert.Null(selection.Formula);
        Assert.Collection(selection.Report.Diagnostics,
            item =>
            {
                Assert.Equal(AdjustmentCode.OutcomeDescendant, item.Code);
                Assert.Equal([passed, reply], item.Path);
            },
            item =>
            {
                Assert.Equal(AdjustmentCode.OpenedCollider, item.Code);
                Assert.Equal([tutoring, reply, passed], item.Path);
                Assert.Equal([(tutoring, reply), (passed, reply)], item.Arrows.Select(arrow => (arrow.From, arrow.To)));
                Assert.Equal([reply], item.Trail!.OpeningRoute(reply));
            });
    }

    [Fact]
    public void AHarmlessTreatmentDescendantPassesButADescendantOfAMediatorFails()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var m = builder.Observed("M");
        var y = builder.Observed("Y");
        var d = builder.Observed("D");
        var first = builder.Arrow(t, y).Arrow(t, d).Build().TotalEffect(t, y);
        var check = first.CheckAdjustment(d);
        Assert.True(check.Report.Passed);
        Assert.Equal(AdjustmentCode.TreatmentDescendant, Assert.Single(check.Report.Diagnostics).Code);

        var second = builder.Arrow(t, m).Arrow(m, y).Arrow(m, d).Build().TotalEffect(t, y);
        var failed = second.CheckAdjustment(d);
        Assert.False(failed.Report.Passed);
        var finding = Assert.Single(failed.Report.Diagnostics, item => item.Code == AdjustmentCode.MediatorDescendant);
        Assert.Equal([m, d], finding.Path);
        Assert.True(first.CheckAdjustment(d).Report.Passed);
    }

    [Fact]
    public void OnlyTheHarmlessDescendantHasAnAdvisoryWhenOtherInputsOpenPaths()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var y = builder.Observed("Y");
        var a = builder.Observed("A");
        var b = builder.Observed("B");
        var c = builder.Observed("C");
        var d = builder.Observed("D");
        var question = builder.Arrow(t, y).Arrow(t, a).Arrow(t, b).Arrow(t, d)
            .Arrow(c, a).Arrow(c, b).Arrow(c, y).Build().TotalEffect(t, y);
        var check = question.CheckAdjustment(a, b, d);
        Assert.False(check.Report.Passed);
        Assert.Single(check.Report.Diagnostics, item => item.Code == AdjustmentCode.OpenedCollider);
        var advisory = Assert.Single(check.Report.Diagnostics, item => item.IsAdvisory);
        Assert.Equal(AdjustmentCode.TreatmentDescendant, advisory.Code);
        Assert.Equal([d], advisory.Variables);
    }

    [Fact]
    public void AColliderFindingNamesEveryInputThatKeepsTheReportedPathOpen()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var y = builder.Observed("Y");
        var collider = builder.Observed("C");
        var first = builder.Observed("A");
        var second = builder.Observed("B");
        var other = builder.Observed("D");
        var question = builder.Arrow(t, y).Arrow(t, collider).Arrow(y, collider)
            .Arrow(collider, first).Arrow(first, second).Build().TotalEffect(t, y);

        var check = question.CheckAdjustment(second, other, first);
        var opened = Assert.Single(check.Report.Diagnostics, item => item.Code == AdjustmentCode.OpenedCollider);
        Assert.Equal([t, collider, y], opened.Path);
        Assert.Equal([collider, first], opened.Trail!.OpeningRoute(collider));
        Assert.Equal([first, second], opened.Variables);
        Assert.Contains(question.CheckAdjustment(second).Report.Diagnostics,
            item => item.Code == AdjustmentCode.OpenedCollider);
        Assert.True(question.CheckAdjustment(other).Report.Passed);
    }

    [Fact]
    public void AConditionedDescendantCanOpenAHiddenCausalArrowAtACollider()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var y = builder.Observed("Y");
        var m = builder.Observed("M");
        var a = builder.Observed("A");
        var child = builder.Observed("child");
        var question = builder.Arrow(t, m).Arrow(m, y).Arrow(a, m).Arrow(a, y).Arrow(m, child).Build().TotalEffect(t, y);
        var check = question.CheckAdjustment(child);
        var opened = Assert.Single(check.Report.Diagnostics, d => d.Code == AdjustmentCode.OpenedCollider);
        Assert.Equal([child], opened.Variables);
        Assert.Equal([t, m, a, y], opened.Path);
        Assert.Equal([m, child], opened.Trail!.OpeningRoute(m));
        Assert.Contains(check.Report.Diagnostics, d => d.Code == AdjustmentCode.MediatorDescendant);
    }

    [Fact]
    public void ALatentCommonCausePreventsAdjustmentEvenWithEveryObservedVariable()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var y = builder.Observed("Y");
        var u = builder.Latent("U");
        var question = builder.Arrow(u, t).Arrow(u, y).Arrow(t, y).Build().TotalEffect(t, y);
        Assert.True(question.IsSupported);
        Assert.False(question.HasAdjustmentSet());
        Assert.Equal(AdjustmentCode.LatentInput, Assert.Single(question.CheckAdjustment(u).Report.Diagnostics).Code);
        Assert.Empty(Assert.Single(question.CheckAdjustment().Report.Diagnostics).Variables);
        Assert.Null(question.FindAdjustmentSet().Formula);
        Assert.Null(question.FindOptimalAdjustmentSet().Formula);
        var choices = question.FindMinimalAdjustmentSets(0, Token);
        Assert.True(choices.IsComplete);
        Assert.False(choices.HasAdjustmentSet);
        Assert.Empty(choices.Sets);
        Assert.Equal(AdjustmentCode.NoAdjustmentSet, Assert.Single(choices.Report.Diagnostics).Code);
    }

    [Fact]
    public void TheOptimalSetCanDifferFromAMinimalSetOrBeUnavailable()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var y = builder.Observed("Y");
        var m = builder.Observed("M");
        var p = builder.Observed("P");
        var u = builder.Latent("U");
        var question = builder.Arrow(t, m).Arrow(m, y).Arrow(p, m).Build().TotalEffect(t, y);
        Assert.Empty(question.FindAdjustmentSet().Formula!.Variables);
        Assert.Equal([p], question.FindOptimalAdjustmentSet().Formula!.Variables);
        var hidden = builder.Arrow(u, y).Build().TotalEffect(t, y);
        Assert.True(hidden.HasAdjustmentSet());
        Assert.Null(hidden.FindOptimalAdjustmentSet().Formula);
    }

    [Fact]
    public void TheLimitDoesNotChangeExistenceOrConfuseAnExactFitWithTruncation()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var y = builder.Observed("Y");
        var a = builder.Observed("A");
        var b = builder.Observed("B");
        var question = builder.Arrow(t, y).Arrow(a, t).Arrow(a, b).Arrow(b, y).Build().TotalEffect(t, y);
        var zero = question.FindMinimalAdjustmentSets(0, Token);
        Assert.True(zero.HasAdjustmentSet);
        Assert.False(zero.IsComplete);
        Assert.Empty(zero.Sets);
        var one = question.FindMinimalAdjustmentSets(1, Token);
        Assert.True(one.HasAdjustmentSet);
        Assert.False(one.IsComplete);
        Assert.Equal([a], Assert.Single(one.Sets).Variables);
        var two = question.FindMinimalAdjustmentSets(2, Token);
        Assert.True(two.IsComplete);
        Assert.Equal([[a], [b]], two.Sets.Select(s => s.Variables));
        Assert.Throws<ArgumentOutOfRangeException>("maxResults", () => question.FindMinimalAdjustmentSets(-1, Token));
    }

    [Fact]
    public void AShortListDoesNotExploreEveryCombinationOfIndependentPaths()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var y = builder.Observed("Y");
        // Each of 64 paths has two choices, giving 2^64 minimal sets.
        for (var i = 0; i < 64; i++)
        {
            var a = builder.Observed($"A{i}");
            var b = builder.Observed($"B{i}");
            builder.Arrow(a, t).Arrow(a, b).Arrow(b, y);
        }

        var question = builder.Arrow(t, y).Build().TotalEffect(t, y);
        var choices = question.FindMinimalAdjustmentSets(3, Token);
        Assert.False(choices.IsComplete);
        Assert.Equal(3, choices.Sets.Count);
        Assert.All(choices.Sets, formula => Assert.Equal(64, formula.Variables.Count));
        Assert.Distinct(choices.Sets.Select(formula => string.Join(",", formula.Variables)));
    }

    [Fact]
    public void ArgumentsAreCheckedAndTheInputIsCopiedInDeclarationOrder()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("T");
        var y = builder.Observed("Y");
        var a = builder.Observed("A");
        var b = builder.Observed("B");
        var foreign = new DagBuilder().Observed("A");
        var dag = builder.Arrow(t, y).Build();
        Assert.Throws<ArgumentException>("outcome", () => dag.TotalEffect(t, t));
        Assert.Throws<ArgumentException>("treatment", () => dag.TotalEffect(foreign, y));
        Assert.Throws<ArgumentException>("outcome", () => dag.TotalEffect(t, foreign));
        var question = dag.TotalEffect(t, y);
        foreach (var invalid in new[] { t, y, foreign })
        {
            Assert.Throws<ArgumentException>("adjustment", () => question.CheckAdjustment(a, invalid));
        }

        Assert.Throws<ArgumentNullException>("adjustment", () => question.CheckAdjustment(null!));
        Assert.Throws<ArgumentNullException>("adjustment", () => question.CheckAdjustment(a, null!));
        DagVariable[] inputs = [b, a, b];
        var check = question.CheckAdjustment(inputs);
        inputs[1] = t;
        Assert.Equal([a, b], check.Variables);
        Assert.Equal(check.Variables, check.Formula!.Variables);
    }
}
