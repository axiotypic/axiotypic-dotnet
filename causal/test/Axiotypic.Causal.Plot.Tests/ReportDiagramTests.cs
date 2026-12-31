// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Causal.Modeling;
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
        _prior = builder.Observed("prior");
        _tutoring = builder.Observed("tutoring");
        _practice = builder.Observed("practice");
        _passed = builder.Observed("passed");
        _reply = builder.Observed("reply");
        _graph = builder.Arrow(_prior, _tutoring).Arrow(_prior, _passed)
            .Arrow(_tutoring, _practice).Arrow(_practice, _passed).Arrow(_tutoring, _passed)
            .Arrow(_tutoring, _reply).Arrow(_passed, _reply).Build();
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
        var cause = builder.Latent("u");
        var treatment = builder.Observed("x");
        var outcome = builder.Observed("y");
        var side = builder.Observed("s");
        var graph = builder.Arrow(cause, treatment).Arrow(outcome, treatment).Arrow(treatment, side).Build();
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
    }

    private static void AssertPath(DiagramLayout view, AdjustmentDiagnostic finding, string path)
    {
        var highlighted = view.Arrows.Where(arrow => arrow.IsHighlighted).ToArray();
        Assert.Equal(finding.Arrows.Count, highlighted.Length);
        foreach (var arrow in highlighted)
        {
            Assert.Contains((arrow.From, arrow.To), finding.Arrows);
            Assert.Equal(view.Nodes.Single(n => n.Variable == arrow.To).Bounds.Y, arrow.Points[^1].Y);
        }

        Assert.Contains(finding.Code.ToString(), view.Summary, StringComparison.Ordinal);
        Assert.Contains(path, view.Summary, StringComparison.Ordinal);
    }
}
