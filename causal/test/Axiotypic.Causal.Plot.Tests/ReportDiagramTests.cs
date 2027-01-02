// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Causal.Modeling;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

public sealed class ReportDiagramTests
{
    private static readonly TextStyle Style = new(DejaVuSans.Regular, 14);
    private static readonly SizeD Page = new(480, 400);
    private readonly DagVariable _prior;
    private readonly DagVariable _tutoring;
    private readonly DagVariable _practice;
    private readonly DagVariable _passed;
    private readonly DagVariable _reply;
    private readonly Dag _graph;
    private readonly TotalEffectQuestion _question;
    private readonly DagDiagram _diagram;

    public ReportDiagramTests()
    {
        var builder = new DagBuilder();
        _prior = builder.AddObservedVariable("prior");
        _tutoring = builder.AddObservedVariable("tutoring");
        _practice = builder.AddObservedVariable("practice");
        _passed = builder.AddObservedVariable("passed");
        _reply = builder.AddObservedVariable("reply");
        builder.AddArrow(_prior, _tutoring);
        builder.AddArrow(_prior, _passed);
        builder.AddArrow(_tutoring, _practice);
        builder.AddArrow(_practice, _passed);
        builder.AddArrow(_tutoring, _passed);
        builder.AddArrow(_tutoring, _reply);
        builder.AddArrow(_passed, _reply);
        _graph = builder.Build();
        _question = _graph.TotalEffect(_tutoring, _passed);
        _diagram = CausalPlot.Diagram(_graph);
    }

    [Fact]
    public void BackDoorAndOpenedColliderUseOnlyTheArrowsInTheirReports()
    {
        var empty = _question.CheckAdjustment();
        var open = _diagram.Highlight(empty).Layout(Page, Style);
        AssertPath(open, Assert.Single(empty.Report.Diagnostics), "tutoring <- prior -> passed");
        Assert.DoesNotContain(open.Nodes, node => node.IsAdjusted);

        var selection = _question.CheckAdjustment(_prior, _reply);
        var collider = Assert.Single(selection.Report.Diagnostics, d => d.Code == AdjustmentCode.OpenedCollider);
        var view = _diagram.Highlight(selection).WithLabel(_tutoring, "Lessons").Layout(Page, Style);
        AssertPath(view, collider, "tutoring -> reply <- passed");
        Assert.Equal([_prior, _reply], view.Nodes.Where(n => n.IsAdjusted).Select(n => n.Variable));
        Assert.Same(_tutoring, Assert.Single(view.Nodes, n => n.IsTreatment).Variable);
        Assert.Same(_passed, Assert.Single(view.Nodes, n => n.IsOutcome).Variable);
        Assert.Contains("tutoring (Lessons) [observed] [treatment]", view.Summary, StringComparison.Ordinal);
        Assert.Contains("passed [observed] [outcome]", view.Summary, StringComparison.Ordinal);
        Assert.Contains("reply [observed] [adjusted]", view.Summary, StringComparison.Ordinal);
        Assert.Contains("Adjustment criterion failed", view.Summary, StringComparison.Ordinal);
        Assert.Contains("OutcomeDescendant", view.Summary, StringComparison.Ordinal);
        var svg = Encoding.UTF8.GetString(DiagramTests.Svg(view));
        Assert.Contains("<title>Treatment</title>", svg, StringComparison.Ordinal);
        Assert.Contains("<title>Outcome</title>", svg, StringComparison.Ordinal);
        // Each arrow has a stroked shaft and each node has a border. The two adjusted nodes get an extra border.
        Assert.Equal(view.Arrows.Length + view.Nodes.Length + 2, svg.Split(" stroke=", StringSplitOptions.None).Length - 1);

        var other = Assert.Single(selection.Report.Diagnostics, d => d.Code == AdjustmentCode.OutcomeDescendant);
        AssertPath(_diagram.Highlight(selection, other).Layout(Page, Style), other, "passed -> reply");
        Assert.Throws<ArgumentException>("diagnostic", () => _diagram.Highlight(empty, collider));
    }

    [Fact]
    public void AHiddenStepOfAReportedPathRemainsInTheSummaryOnly()
    {
        var check = _question.CheckAdjustment(_prior, _practice);
        var finding = Assert.Single(check.Report.Diagnostics);
        var view = _diagram.Highlight(check).Layout(Page, Style);
        AssertPath(view, finding, "tutoring -> practice -> passed");
        var adjustment = _diagram.AdjustmentView(_question).Highlight(check).Layout(Page, Style);
        Assert.Same(_practice, Assert.Single(adjustment.HiddenArrows, a => a.IsHighlighted).To);
        Assert.Same(_practice, Assert.Single(adjustment.Arrows, a => a.IsHighlighted).From);
        Assert.Contains("tutoring -> practice -> passed", adjustment.Summary, StringComparison.Ordinal);
        Assert.Equal(DiagramTests.Svg(adjustment), DiagramTests.Svg(_diagram.Highlight(check).AdjustmentView().Layout(Page, Style)));
    }

    [Theory]
    [InlineData(DiagramDirection.TopToBottom, 160, 40)]
    [InlineData(DiagramDirection.LeftToRight, 40, 160)]
    public void TheAdjustmentViewAndTheInterventionHideDifferentArrowsWithoutMovingAnything(DiagramDirection direction, double x, double y)
    {
        var plain = _diagram.WithLayout(DagLayout.Layered(_graph).WithDirection(direction).Pin(_prior, x, y));
        var original = plain.Layout(Page, Style);
        var report = plain.Highlight(_question.CheckAdjustment(_prior));
        var highlighted = report.Layout(Page, Style);
        var adjustment = report.AdjustmentView().Layout(Page, Style);
        var intervention = report.Intervene(_tutoring, value: 1).Layout(Page, Style);

        Assert.Null(original.Caption);
        Assert.Empty(original.HiddenArrows);
        Assert.Contains("Adjustment criterion passed", highlighted.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("Highlighted", highlighted.Summary, StringComparison.Ordinal);
        Assert.Equal([(_tutoring, _practice), (_tutoring, _passed)], adjustment.HiddenArrows.Select(a => (a.From, a.To)));
        Assert.Contains("first arrow", adjustment.Caption, StringComparison.Ordinal);
        Assert.Contains("causal path", adjustment.Caption, StringComparison.Ordinal);
        Assert.Contains("Hidden arrows\ntutoring -> practice\ntutoring -> passed\n", adjustment.Summary, StringComparison.Ordinal);
        Assert.Equal([(_prior, _tutoring)], intervention.HiddenArrows.Select(a => (a.From, a.To)));
        Assert.Contains("into the treatment", intervention.Caption, StringComparison.Ordinal);
        Assert.Contains("1", intervention.Caption, StringComparison.Ordinal);
        Assert.Contains("Hidden arrows\nprior -> tutoring\n", intervention.Summary, StringComparison.Ordinal);
        foreach (var view in new[] { highlighted, adjustment, intervention })
        {
            Assert.Equal(original.Nodes.Select(n => n.Bounds), view.Nodes.Select(n => n.Bounds));
            Assert.True(view.Nodes[0].IsAdjusted);
            Assert.Equal(original.Arrows.Length, view.Arrows.Length + view.HiddenArrows.Length);
            foreach (var arrow in view.Arrows)
            {
                var before = Assert.Single(original.Arrows, a => a.From == arrow.From && a.To == arrow.To);
                Assert.Equal(before.Points.AsEnumerable(), arrow.Points.AsEnumerable());
                Assert.DoesNotContain(view.HiddenArrows, a => a.From == arrow.From && a.To == arrow.To);
            }

            if (view.Caption is { } caption)
            {
                Assert.Contains(caption, view.Summary, StringComparison.Ordinal);
                Assert.Contains($"<title>{caption}</title>", Encoding.UTF8.GetString(DiagramTests.Svg(view)), StringComparison.Ordinal);
            }
        }

        Assert.Equal(DiagramTests.Svg(original), DiagramTests.Svg(plain.Layout(Page, Style)));
    }

    [Fact]
    public void NoCausalPathKeepsEveryOutgoingArrowAndInterventionRemovesEvenLatentCauses()
    {
        var builder = new DagBuilder();
        var cause = builder.AddLatentVariable("u");
        var treatment = builder.AddObservedVariable("x");
        var outcome = builder.AddObservedVariable("y");
        var side = builder.AddObservedVariable("s");
        builder.AddArrow(cause, treatment);
        builder.AddArrow(outcome, treatment);
        builder.AddArrow(treatment, side);
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph);
        var question = graph.TotalEffect(treatment, outcome);
        var check = diagram.AdjustmentView(question).Layout(Page, Style);
        Assert.Empty(check.HiddenArrows);
        Assert.Equal(3, check.Arrows.Length);
        var report = diagram.Highlight(question.CheckAdjustment()).Layout(Page, Style);
        Assert.Contains("NoCausalPath", report.Summary, StringComparison.Ordinal);
        var intervention = diagram.Intervene(treatment, value: 0).Layout(Page, Style);
        Assert.Equal([cause, outcome], intervention.HiddenArrows.Select(a => a.From));
        Assert.Same(side, Assert.Single(intervention.Arrows).To);
        Assert.Throws<ArgumentException>("question", () => _diagram.AdjustmentView(question));
        Assert.Throws<ArgumentException>("report", () => _diagram.Highlight(question.CheckAdjustment()));
        Assert.Throws<ArgumentException>("treatment", () => _diagram.Intervene(treatment, 1));
        Assert.Throws<ArgumentNullException>("treatment", () => _diagram.Intervene(null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>("value", () => diagram.Intervene(treatment, double.NaN));
        Assert.Throws<InvalidOperationException>(() => diagram.AdjustmentView());
    }

    [Fact]
    public void ATrailKeepsTheInterventionThatHidesItsArrow()
    {
        var builder = new DagBuilder();
        var y = builder.AddObservedVariable("y");
        var d = builder.AddObservedVariable("d");
        var t = builder.AddObservedVariable("t");
        builder.AddArrow(y, d);
        builder.AddArrow(d, t);
        var graph = builder.Build();
        Assert.False(graph.IsDSeparated(y, t, [], out var trail));
        var intervention = CausalPlot.Diagram(graph).Intervene(t, 1);
        var before = intervention.Layout(Page, Style);
        var after = intervention.Highlight(trail).Layout(Page, Style);

        Assert.Equal([(d, t)], after.HiddenArrows.Select(a => (a.From, a.To)));
        Assert.Equal([(y, d)], after.Arrows.Select(a => (a.From, a.To)));
        Assert.Equal("Intervention at 1 hides arrows into the treatment.", after.Caption);
        Assert.Same(t, Assert.Single(after.Nodes, n => n.IsTreatment).Variable);
        Assert.StartsWith(before.Summary, after.Summary, StringComparison.Ordinal);
        Assert.EndsWith("Highlighted trail of the original graph, using hidden arrows\ny -> d -> t\n", after.Summary, StringComparison.Ordinal);
        Assert.Contains("using hidden arrows", HtmlContentWriter.Render(after), StringComparison.Ordinal);
        // The first diagram is unchanged.
        Assert.Equal(before.Summary, intervention.Layout(Page, Style).Summary);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AHighlightAndAViewGiveTheSameDiagramInEitherOrder(bool intervene, bool causal)
    {
        // The intervention hides the arrow of the back-door trail, and the adjustment view hides the arrow of the causal one.
        var trail = Assert.Single(_question.CheckAdjustment().Report.Diagnostics).Trail;
        if (causal)
        {
            Assert.False(_graph.IsDSeparated(_tutoring, _practice, [_prior], out trail));
        }

        Assert.NotNull(trail);
        Assert.Equal(causal ? [_tutoring, _practice] : [_tutoring, _prior, _passed], trail.Variables);
        DagDiagram View(DagDiagram diagram) => intervene ? diagram.Intervene(_tutoring, 1) : diagram.AdjustmentView(_question);
        var plain = View(_diagram).Layout(Page, Style);
        bool isHidden = intervene != causal;

        AssertSame(View(_diagram).Highlight(trail), View(_diagram.Highlight(trail)), "Highlighted trail", "\n");
        if (!causal)
        {
            var check = _question.CheckAdjustment();
            var shown = AssertSame(View(_diagram).Highlight(check), View(_diagram.Highlight(check)), "Highlighted path", " (OpenBackDoor)\n");
            Assert.Contains("Adjustment criterion failed", shown.Summary, StringComparison.Ordinal);

            // The trail replaces the report, but not the view.
            var replaced = View(_diagram).Highlight(check).Highlight(trail).Layout(Page, Style);
            Assert.DoesNotContain("Adjustment criterion", replaced.Summary, StringComparison.Ordinal);
            Assert.Equal(plain.Caption, replaced.Caption);
        }

        DiagramLayout AssertSame(DagDiagram first, DagDiagram second, string heading, string end)
        {
            var layout = first.Layout(Page, Style);
            Assert.Equal(DiagramTests.Svg(layout), DiagramTests.Svg(second.Layout(Page, Style)));
            Assert.Equal(plain.Caption, layout.Caption);
            Assert.Equal(plain.Arrows.Select(a => (a.From, a.To)), layout.Arrows.Select(a => (a.From, a.To)));
            Assert.Equal(plain.HiddenArrows.Select(a => (a.From, a.To)), layout.HiddenArrows.Select(a => (a.From, a.To)));
            Assert.Same(_tutoring, Assert.Single(layout.Nodes, n => n.IsTreatment).Variable);
            Assert.Equal(isHidden ? 1 : 0, layout.HiddenArrows.Count(a => a.IsHighlighted));
            Assert.Contains(heading + (isHidden ? " of the original graph, using hidden arrows" : "") + end,
                layout.Summary, StringComparison.Ordinal);
            return layout;
        }
    }

    [Fact]
    public void ATrailWhoseColliderOpensThroughAHiddenArrowBelongsToTheOriginalGraph()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("a");
        var b = builder.AddObservedVariable("b");
        var c = builder.AddObservedVariable("c");
        var t = builder.AddObservedVariable("t");
        builder.AddArrow(a, c);
        builder.AddArrow(b, c);
        builder.AddArrow(c, t);
        var graph = builder.Build();
        Assert.False(graph.IsDSeparated(a, b, [t], out var trail));
        var diagram = CausalPlot.Diagram(graph).Highlight(trail);
        Assert.EndsWith("Highlighted trail\na -> c <- b\n", diagram.Layout(Page, Style).Summary, StringComparison.Ordinal);

        // Both arrows of the trail stay visible, but the intervention cuts the route from the collider to t.
        var view = diagram.Intervene(t, 1).Layout(Page, Style);
        Assert.All(view.Arrows, arrow => Assert.True(arrow.IsHighlighted));
        Assert.EndsWith("Highlighted trail of the original graph, using hidden arrows\na -> c <- b\n", view.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void ATrailMustOpenThroughArrowsOfThisGraph()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("a");
        var b = builder.AddObservedVariable("b");
        var c = builder.AddObservedVariable("c");
        var d = builder.AddObservedVariable("d");
        var t = builder.AddObservedVariable("t");
        builder.AddArrow(a, c);
        builder.AddArrow(b, c);
        builder.AddArrow(d, t);
        var before = builder.Build();
        builder.AddArrow(c, d);
        var after = builder.Build();
        Assert.True(before.IsDSeparated(a, b, [t]));
        Assert.False(after.IsDSeparated(a, b, [t], out var trail));

        // Both graphs have the arrows of the trail, but only the later one has the route from the collider to t.
        var diagram = CausalPlot.Diagram(before);
        Assert.Throws<ArgumentException>("trail", () => diagram.Highlight(trail));
        Assert.Throws<ArgumentException>("trail", () => diagram.Intervene(t, 1).Highlight(trail));
        Assert.EndsWith("Highlighted trail\na -> c <- b\n",
            CausalPlot.Diagram(after).Highlight(trail).Layout(Page, Style).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void AReportSaysWhenItsTrailOpensThroughAHiddenArrow()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("a");
        var c = builder.AddObservedVariable("c");
        var t = builder.AddObservedVariable("t");
        var s = builder.AddObservedVariable("s");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(a, c);
        builder.AddArrow(a, s);
        builder.AddArrow(y, c);
        builder.AddArrow(y, t);
        builder.AddArrow(y, s);
        builder.AddArrow(c, t);
        builder.AddArrow(t, s);
        var graph = builder.Build();
        var check = graph.TotalEffect(t, y).CheckAdjustment(s);
        var finding = Assert.Single(check.Report.Diagnostics, d => d.Code == AdjustmentCode.OpenedCollider);
        Assert.Equal([t, s, a, c, y], finding.Path);
        Assert.Equal([c, t, s], finding.Trail!.OpeningRoute(c));

        // The intervention keeps every arrow of the path and hides c -> t, which opens the collider c.
        var view = CausalPlot.Diagram(graph).Highlight(check, finding).Intervene(t, 1).Layout(Page, Style);
        Assert.DoesNotContain(view.HiddenArrows, arrow => arrow.IsHighlighted);
        Assert.Contains("Highlighted path of the original graph, using hidden arrows (OpenedCollider)\n", view.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void AViewAboutAnotherQuestionDropsTheReportAndItsLabels()
    {
        var highlighted = _diagram.Highlight(_question.CheckAdjustment(_prior));
        var other = _graph.TotalEffect(_practice, _passed);
        AssertDropped(highlighted.Intervene(_practice, 1), null);
        AssertDropped(highlighted.AdjustmentView(other), _passed);
        AssertDropped(highlighted.AdjustmentView(_graph.TotalEffect(_tutoring, _reply)), _reply);

        // The outcome label belongs to the earlier view, so another treatment drops it too.
        AssertDropped(_diagram.AdjustmentView(_question).Intervene(_practice, 1), null);
        // The same treatment keeps it.
        var same = _diagram.AdjustmentView(_question).Intervene(_tutoring, 1).Layout(Page, Style);
        Assert.Same(_passed, Assert.Single(same.Nodes, n => n.IsOutcome).Variable);

        static void AssertDropped(DagDiagram diagram, DagVariable? outcome)
        {
            var view = diagram.Layout(Page, Style);
            Assert.DoesNotContain("Adjustment criterion", view.Summary, StringComparison.Ordinal);
            Assert.DoesNotContain(view.Nodes, n => n.IsAdjusted);
            Assert.Equal(outcome, view.Nodes.SingleOrDefault(n => n.IsOutcome)?.Variable);
        }
    }

    [Fact]
    public void TheLastViewDecidesWhichReportsFit()
    {
        var check = _question.CheckAdjustment(_prior);
        var reply = _graph.TotalEffect(_tutoring, _reply).CheckAdjustment(_prior);

        // A highlight does not make the diagram forget that it shows an adjustment view.
        Assert.Throws<ArgumentException>("report", () => _diagram.AdjustmentView(_question).Highlight(check).Highlight(reply));
        // An intervention in place of the adjustment view accepts another outcome.
        var view = _diagram.AdjustmentView(_question).Intervene(_tutoring, 1).Highlight(reply).Layout(Page, Style);
        Assert.Equal([(_prior, _tutoring)], view.HiddenArrows.Select(a => (a.From, a.To)));
        // An adjustment view in place of the intervention does not.
        Assert.Throws<ArgumentException>("report", () => _diagram.Intervene(_tutoring, 1).AdjustmentView(_question).Highlight(reply));
    }

    [Fact]
    public void AReportAboutAnotherQuestionCannotUndoAView()
    {
        var other = _graph.TotalEffect(_practice, _passed).CheckAdjustment(_tutoring);
        var reply = _graph.TotalEffect(_tutoring, _reply).CheckAdjustment(_prior);
        var intervention = _diagram.Intervene(_tutoring, 1);
        var adjustment = _diagram.AdjustmentView(_question);
        Assert.Throws<ArgumentException>("report", () => intervention.Highlight(other));
        Assert.Throws<ArgumentException>("report", () => adjustment.Highlight(other));
        Assert.Throws<ArgumentException>("report", () => adjustment.Highlight(reply));

        // An intervention does not depend on the outcome, so a report about another outcome of the same treatment fits.
        var view = intervention.Highlight(_question.CheckAdjustment(_prior)).Highlight(reply).Layout(Page, Style);
        Assert.Equal([(_prior, _tutoring)], view.HiddenArrows.Select(a => (a.From, a.To)));
        Assert.Same(_reply, Assert.Single(view.Nodes, n => n.IsOutcome).Variable);

        // Without a view, a report still replaces the one before it.
        Assert.Same(_practice, Assert.Single(_diagram.Highlight(reply).Highlight(other).Layout(Page, Style).Nodes, n => n.IsTreatment).Variable);
    }

    [Fact]
    public void ADiagramSeparatesAnUnavailableSetFromAnAcceptedOrRejectedEmptySet()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var d = builder.AddObservedVariable("D");
        var y = builder.AddObservedVariable("Y");
        builder.AddArrow(y, d);
        builder.AddArrow(d, t);
        var graph = builder.Build();
        var question = graph.TotalEffect(t, y);
        var diagram = CausalPlot.Diagram(graph);
        AssertDecision(diagram.Highlight(question.OptimalAdjustmentSet()), "Optimal adjustment set unavailable\nAdvisory NoCausalPath T Y\n");
        AssertDecision(diagram.Highlight(question.CheckAdjustment()), "Adjustment criterion failed\nAdvisory NoCausalPath T Y\nFailure OpenBackDoor D\n");
        AssertDecision(diagram.Highlight(question.CheckAdjustment(d)), "Adjustment criterion passed\nAdvisory NoCausalPath T Y\n");

        var direct = new DagBuilder();
        var cause = direct.AddObservedVariable("T");
        var effect = direct.AddObservedVariable("Y");
        direct.AddArrow(cause, effect);
        var arrow = direct.Build();
        AssertDecision(CausalPlot.Diagram(arrow).Highlight(arrow.TotalEffect(cause, effect).OptimalAdjustmentSet()), "Adjustment criterion passed\n");

        static void AssertDecision(DagDiagram diagram, string decision)
        {
            var view = diagram.Layout(Page, Style);
            Assert.Contains("\n" + decision, view.Summary, StringComparison.Ordinal);
            Assert.Contains(decision.Split('\n')[0], HtmlContentWriter.Render(view), StringComparison.Ordinal);
            Assert.Contains(decision.Split('\n')[0], view.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void OutcomeReportsMarkTheActualPredictorsAndKeepTheOriginalAdjustmentFinding()
    {
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous<int>("tutoring", [0, 1, 1]).Continuous<int>("reply", [1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Series.Create([0d, 1, 0], name: "passed")), Link.Identity);
        var report = _question.AdjustFor(_prior).CheckOutcome(spec);
        var finding = Assert.Single(report.Diagnostics, d => d.Adjustment?.Code == AdjustmentCode.OpenedCollider);
        var view = _diagram.Highlight(report, finding).Layout(Page, Style);
        AssertPath(view, finding.Adjustment!, "tutoring -> reply <- passed");
        Assert.Same(_reply, Assert.Single(view.Nodes, n => n.IsAdjusted).Variable);
        Assert.Contains("SetMismatch", view.Summary, StringComparison.Ordinal);
        var backDoor = Assert.Single(report.Diagnostics, d => d.Adjustment?.Code == AdjustmentCode.OpenBackDoor);
        AssertPath(_diagram.Highlight(report).Layout(Page, Style), backDoor.Adjustment!, "tutoring <- prior -> passed");

        var mechanism = _graph.CheckMechanism(_passed, spec);
        var local = _diagram.Highlight(mechanism).Layout(Page, Style);
        Assert.Contains("Mechanism check Fail", local.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain(local.Nodes, node => node.IsAdjusted || node.IsTreatment || node.IsOutcome);
        Assert.Throws<ArgumentException>("diagnostic", () => _diagram.Highlight(mechanism, finding));

        // A mechanism has no treatment, so its report fits an intervention and keeps the treatment.
        var after = _diagram.Intervene(_tutoring, 1).Highlight(mechanism).Layout(Page, Style);
        Assert.Contains("Mechanism check Fail", after.Summary, StringComparison.Ordinal);
        Assert.Same(_prior, Assert.Single(after.HiddenArrows).From);
        Assert.Same(_tutoring, Assert.Single(after.Nodes, node => node.IsTreatment).Variable);
        Assert.Equal(after.Summary, _diagram.Highlight(mechanism).Intervene(_tutoring, 1).Layout(Page, Style).Summary);
    }

    private static void AssertPath(DiagramLayout view, AdjustmentDiagnostic finding, string path)
    {
        var highlighted = view.Arrows.Where(arrow => arrow.IsHighlighted).ToArray();
        Assert.Equal(finding.Arrows.Count, highlighted.Length);
        foreach (var arrow in highlighted)
        {
            Assert.Contains(finding.Arrows, step => step.From == arrow.From && step.To == arrow.To);
            Assert.Equal(view.Nodes.Single(n => n.Variable == arrow.To).Bounds.Y, arrow.Points[^1].Y);
        }

        Assert.Contains(finding.Code.ToString(), view.Summary, StringComparison.Ordinal);
        Assert.Contains(path, view.Summary, StringComparison.Ordinal);
    }
}
