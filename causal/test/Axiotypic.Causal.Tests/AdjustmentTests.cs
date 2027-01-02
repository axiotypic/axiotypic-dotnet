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
        var t = latentTreatment ? builder.AddLatentVariable("T") : builder.AddObservedVariable("T");
        var y = latentOutcome ? builder.AddLatentVariable("Y") : builder.AddObservedVariable("Y");
        builder.AddArrow(t, y);
        var dag = builder.Build();
        var question = dag.TotalEffect(t, y);
        var check = question.CheckAdjustment();
        var choices = question.MinimalAdjustmentSets(1, Token);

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
            Assert.Empty(question.OptimalAdjustmentSet().Formula!.Variables);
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
            Assert.Same(question.Report, question.OptimalAdjustmentSet().Report);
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
        var t = builder.AddObservedVariable("T");
        var d = builder.AddObservedVariable("D");
        var y = builder.AddObservedVariable("Y");
        builder.AddArrow(y, d);
        builder.AddArrow(d, t);
        var question = builder.Build().TotalEffect(t, y);
        Assert.True(question.IsSupported);
        Assert.Equal(AdjustmentCode.NoCausalPath, Assert.Single(question.Report.Diagnostics).Code);
        var empty = question.CheckAdjustment();
        Assert.Null(empty.Formula);
        var path = Assert.Single(empty.Report.Diagnostics, item => item.Code == AdjustmentCode.OpenBackDoor);
        Assert.Equal([t, d, y], path.Path);
        Assert.Equal([d], path.Variables);
        Assert.Equal([d], question.CheckAdjustment(d).Formula!.Variables);
        Assert.Equal([d], Assert.Single(question.MinimalAdjustmentSets(1, Token).Sets).Variables);
        Assert.Null(question.OptimalAdjustmentSet().Formula);
    }

    [Fact]
    public void AFormulaTellsAnUnavailableSetFromAnAcceptedEmptySetAndARejectedOne()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var d = builder.AddObservedVariable("D");
        var y = builder.AddObservedVariable("Y");
        builder.AddArrow(y, d);
        builder.AddArrow(d, t);
        var question = builder.Build().TotalEffect(t, y);

        // Without a causal path there is no optimal set to check, so the report is the one that describes the endpoints.
        var unavailable = question.OptimalAdjustmentSet();
        Assert.False(unavailable.HasFormula);
        Assert.Empty(unavailable.Variables);
        Assert.Same(question.Report, unavailable.Report);
        Assert.True(unavailable.Report.Passed);

        var rejected = question.CheckAdjustment();
        Assert.False(rejected.HasFormula);
        Assert.Empty(rejected.Variables);
        Assert.False(rejected.Report.Passed);

        var direct = new DagBuilder();
        var cause = direct.AddObservedVariable("T");
        var effect = direct.AddObservedVariable("Y");
        direct.AddArrow(cause, effect);
        var accepted = direct.Build().TotalEffect(cause, effect).OptimalAdjustmentSet();
        Assert.True(accepted.HasFormula);
        Assert.Empty(accepted.Formula.Variables);
        Assert.True(accepted.Report.Passed);
    }

    [Fact]
    public void TheTutoringQuestionDistinguishesConfoundingMediationAndSelection()
    {
        var builder = new DagBuilder();
        var prior = builder.AddObservedVariable("prior");
        var tutoring = builder.AddObservedVariable("tutoring");
        var practice = builder.AddObservedVariable("practice");
        var passed = builder.AddObservedVariable("passed");
        var reply = builder.AddObservedVariable("reply");
        builder.AddArrow(prior, tutoring);
        builder.AddArrow(prior, passed);
        builder.AddArrow(tutoring, practice);
        builder.AddArrow(practice, passed);
        builder.AddArrow(tutoring, passed);
        builder.AddArrow(tutoring, reply);
        builder.AddArrow(passed, reply);
        var dag = builder.Build();
        var question = dag.TotalEffect(tutoring, passed);

        var unadjusted = Assert.Single(question.CheckAdjustment().Report.Diagnostics);
        Assert.Equal(AdjustmentCode.OpenBackDoor, unadjusted.Code);
        Assert.Equal([prior], unadjusted.Variables);
        Assert.Equal([tutoring, prior, passed], unadjusted.Path);
        Assert.Equal([(prior, tutoring), (prior, passed)], unadjusted.Arrows.Select(arrow => (arrow.From, arrow.To)));
        Assert.True(question.CheckAdjustment(prior).Report.Passed);
        var choices = question.MinimalAdjustmentSets(1, Token);
        Assert.True(choices.HasAdjustmentSet);
        Assert.True(choices.IsComplete);
        Assert.Equal([prior], Assert.Single(choices.Sets).Variables);
        Assert.Equal([prior], question.OptimalAdjustmentSet().Formula!.Variables);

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
        var t = builder.AddObservedVariable("T");
        var m = builder.AddObservedVariable("M");
        var y = builder.AddObservedVariable("Y");
        var d = builder.AddObservedVariable("D");
        builder.AddArrow(t, y);
        builder.AddArrow(t, d);
        var first = builder.Build().TotalEffect(t, y);
        var check = first.CheckAdjustment(d);
        Assert.True(check.Report.Passed);
        Assert.Equal(AdjustmentCode.TreatmentDescendant, Assert.Single(check.Report.Diagnostics).Code);

        builder.AddArrow(t, m);
        builder.AddArrow(m, y);
        builder.AddArrow(m, d);
        var second = builder.Build().TotalEffect(t, y);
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
        var t = builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        var c = builder.AddObservedVariable("C");
        var d = builder.AddObservedVariable("D");
        builder.AddArrow(t, y);
        builder.AddArrow(t, a);
        builder.AddArrow(t, b);
        builder.AddArrow(t, d);
        builder.AddArrow(c, a);
        builder.AddArrow(c, b);
        builder.AddArrow(c, y);
        var question = builder.Build().TotalEffect(t, y);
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
        var t = builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        var collider = builder.AddObservedVariable("C");
        var first = builder.AddObservedVariable("A");
        var second = builder.AddObservedVariable("B");
        var other = builder.AddObservedVariable("D");
        builder.AddArrow(t, y);
        builder.AddArrow(t, collider);
        builder.AddArrow(y, collider);
        builder.AddArrow(collider, first);
        builder.AddArrow(first, second);
        var question = builder.Build().TotalEffect(t, y);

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
        var t = builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        var m = builder.AddObservedVariable("M");
        var a = builder.AddObservedVariable("A");
        var child = builder.AddObservedVariable("child");
        builder.AddArrow(t, m);
        builder.AddArrow(m, y);
        builder.AddArrow(a, m);
        builder.AddArrow(a, y);
        builder.AddArrow(m, child);
        var question = builder.Build().TotalEffect(t, y);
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
        var t = builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        var u = builder.AddLatentVariable("U");
        builder.AddArrow(u, t);
        builder.AddArrow(u, y);
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        Assert.True(question.IsSupported);
        Assert.False(question.HasAdjustmentSet());
        Assert.Equal(AdjustmentCode.LatentInput, Assert.Single(question.CheckAdjustment(u).Report.Diagnostics).Code);
        Assert.Empty(Assert.Single(question.CheckAdjustment().Report.Diagnostics).Variables);
        Assert.Null(question.FindAdjustmentSet().Formula);
        Assert.Null(question.OptimalAdjustmentSet().Formula);
        var choices = question.MinimalAdjustmentSets(0, Token);
        Assert.True(choices.IsComplete);
        Assert.False(choices.HasAdjustmentSet);
        Assert.Empty(choices.Sets);
        Assert.Equal(AdjustmentCode.NoAdjustmentSet, Assert.Single(choices.Report.Diagnostics).Code);
    }

    [Fact]
    public void TheOptimalSetCanDifferFromAMinimalSetOrBeUnavailable()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        var m = builder.AddObservedVariable("M");
        var p = builder.AddObservedVariable("P");
        var u = builder.AddLatentVariable("U");
        builder.AddArrow(t, m);
        builder.AddArrow(m, y);
        builder.AddArrow(p, m);
        var question = builder.Build().TotalEffect(t, y);
        Assert.Empty(question.FindAdjustmentSet().Formula!.Variables);
        Assert.Equal([p], question.OptimalAdjustmentSet().Formula!.Variables);
        builder.AddArrow(u, y);
        var hidden = builder.Build().TotalEffect(t, y);
        Assert.True(hidden.HasAdjustmentSet());
        Assert.Null(hidden.OptimalAdjustmentSet().Formula);
    }

    [Fact]
    public void TheLimitDoesNotChangeExistenceOrConfuseAnExactFitWithTruncation()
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
        var zero = question.MinimalAdjustmentSets(0, Token);
        Assert.True(zero.HasAdjustmentSet);
        Assert.False(zero.IsComplete);
        Assert.Empty(zero.Sets);
        var one = question.MinimalAdjustmentSets(1, Token);
        Assert.True(one.HasAdjustmentSet);
        Assert.False(one.IsComplete);
        Assert.Equal([a], Assert.Single(one.Sets).Variables);
        var two = question.MinimalAdjustmentSets(2, Token);
        Assert.True(two.IsComplete);
        Assert.Equal([[a], [b]], two.Sets.Select(s => s.Variables));
        Assert.Throws<ArgumentOutOfRangeException>("maxResults", () => question.MinimalAdjustmentSets(-1, Token));
    }

    [Fact]
    public void AShortListDoesNotExploreEveryCombinationOfIndependentPaths()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        // Each of 64 paths has two choices, giving 2^64 minimal sets.
        for (var i = 0; i < 64; i++)
        {
            var a = builder.AddObservedVariable($"A{i}");
            var b = builder.AddObservedVariable($"B{i}");
            builder.AddArrow(a, t);
            builder.AddArrow(a, b);
            builder.AddArrow(b, y);
        }

        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        var choices = question.MinimalAdjustmentSets(3, Token);
        Assert.False(choices.IsComplete);
        Assert.Equal(3, choices.Sets.Count);
        Assert.All(choices.Sets, formula => Assert.Equal(64, formula.Variables.Count));
        Assert.Distinct(choices.Sets.Select(formula => string.Join(",", formula.Variables)));
    }

    [Fact]
    public void ArgumentsAreCheckedAndTheInputIsCopiedInDeclarationOrder()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var y = builder.AddObservedVariable("Y");
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        var foreign = new DagBuilder().AddObservedVariable("A");
        builder.AddArrow(t, y);
        var dag = builder.Build();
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
