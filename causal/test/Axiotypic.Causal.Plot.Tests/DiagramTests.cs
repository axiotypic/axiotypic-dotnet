// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Content;
using Axiotypic.Drawing;
using Axiotypic.Processes;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

public sealed class DiagramTests
{
    private static readonly TextStyle Style = new(DejaVuSans.Regular, 14);
    private static readonly SizeD Page = new(320, 180);

    [Fact]
    public void DiagramTextPreservesTheDistinctionBetweenAnEscapeAndALiteralBackslash()
    {
        var builder = new DagBuilder();
        var cause = builder.AddObservedVariable("first|\n\u202E");
        var effect = builder.AddObservedVariable("last\\u202E\uFFFE\uFFFF");
        builder.AddArrow(cause, effect);
        var view = CausalPlot.Diagram(builder.Build())
            .WithLabel(cause, "Cause").WithLabel(effect, "Effect").Layout(Page, Style);
        Assert.Contains(@"first|\u000A\u202E", view.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"last\\u202E", view.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"last\\u202E\uFFFE\uFFFF", view.Summary, StringComparison.Ordinal);
        Assert.Contains(@"first\|\\u000A\\u202E", MarkdownContentWriter.Render(view), StringComparison.Ordinal);
        Assert.Contains(@"first|\u000A\u202E", HtmlContentWriter.Render(view), StringComparison.Ordinal);
        CheckImage(view);
    }

    [Fact]
    public void TheCaptionTitlesTheSvgAndTheContent()
    {
        var builder = new DagBuilder();
        var cause = builder.AddObservedVariable("cause");
        var effect = builder.AddObservedVariable("effect");
        builder.AddArrow(cause, effect);
        var graph = builder.Build();
        var view = CausalPlot.Diagram(graph).Highlight(graph.TotalEffect(cause, effect).CheckAdjustment())
            .AdjustmentView().Layout(Page, Style);
        Assert.NotNull(view.Caption);
        Assert.StartsWith(view.Caption, view.ToString(), StringComparison.Ordinal);
        CheckImage(view);
    }

    private static void CheckImage(DiagramLayout view)
    {
        Assert.Equal(TextContentWriter.Render(view), view.ToString());
        var image = Assert.IsType<ImageBlock>(Assert.Single(view.ToContent(ContentOptions.Default).Blocks));
        Assert.Equal(view.Summary, image.Description);
        Assert.Equal(view.Caption, image.Title);
        using var expected = new MemoryStream();
        using var actual = new MemoryStream();
        SvgWriter.Write(view.Picture, expected, new SvgOptions { Title = view.Caption, Description = view.Summary });
        image.Source.WriteTo(actual);
        Assert.Equal(expected.ToArray(), actual.ToArray());
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task TheFSharpProgramDrawsTheSamePictureAsCSharp()
    {
        var builder = new DagBuilder();
        var interest = builder.AddLatentVariable("interest");
        var study = builder.AddObservedVariable("study");
        var result = builder.AddObservedVariable("result");
        builder.AddArrow(interest, study);
        builder.AddArrow(interest, result);
        var graph = builder.Build();
        var layout = DagLayout.Layered(graph).Pin(interest, x: 160, y: 40);
        var diagram = CausalPlot.Diagram(graph).WithLayout(layout).WithLabel(study, "Study time");
        Assert.False(graph.IsDSeparated(study, result, [], out var trail));

        var exam = new DagBuilder();
        var prior = exam.AddObservedVariable("prior");
        var tutoring = exam.AddObservedVariable("tutoring");
        var passed = exam.AddObservedVariable("passed");
        exam.AddArrow(prior, tutoring);
        exam.AddArrow(prior, passed);
        exam.AddArrow(tutoring, passed);
        var dag = exam.Build();
        var question = dag.TotalEffect(tutoring, passed);
        var original = CausalPlot.Diagram(dag);
        var adjusted = original.Highlight(question.CheckAdjustment(prior));

        // The arrows of this graph cross in declaration order, and one of them skips a layer.
        var course = new DagBuilder();
        var ability = course.AddObservedVariable("ability");
        var support = course.AddObservedVariable("support");
        var homework = course.AddObservedVariable("homework");
        var attendance = course.AddObservedVariable("attendance");
        var grade = course.AddObservedVariable("grade");
        course.AddArrow(ability, attendance);
        course.AddArrow(support, homework);
        course.AddArrow(homework, grade);
        course.AddArrow(attendance, grade);
        course.AddArrow(ability, grade);
        var reordered = CausalPlot.Diagram(course.Build());
        var view = reordered.Layout(Page, Style);
        Assert.Equal(0, CrossingOracle.Count(view));
        DagDiagram[] diagrams =
        [
            diagram.Highlight(trail),
            original.Highlight(question.CheckAdjustment()),
            adjusted.AdjustmentView(),
            adjusted.Intervene(tutoring, value: 1),
            adjusted.InterveneAt(tutoring, "yes"),
            adjusted.InterveneAt(tutoring, 9_007_199_254_740_993),
            adjusted.InterveneAt(tutoring, value: 1),
            adjusted.InterveneAt(tutoring, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1)),
            reordered,
        ];

        // The layout chooses the page here. One label breaks at a line break and the other at a space.
        var sideways = adjusted.WithLayout(DagLayout.Layered(dag).WithDirection(DiagramDirection.LeftToRight))
            .WithLabel(tutoring, "Weekly\ntutoring").WithLabel(prior, "Prior attainment").WithMaximumLabelWidth(80);
        DiagramLayout[] chosen = [sideways.Layout(Style), sideways.Intervene(tutoring, value: 1).Layout(Style)];
        Assert.Equal(["Prior", "attainment", "Treatment", "Weekly", "tutoring"], DrawnText.Read(chosen[0]).Take(5).Select(line => line.Text));

        var script = Path.Combine(AppContext.BaseDirectory, "Diagram.fsx");
        var command = new ProcessCommand("dotnet", ["fsi", "--warnaserror+", "--exec", script])
        {
            Timeout = TimeSpan.FromMinutes(5), // A slow CI machine needs far longer than this script takes alone.
        };
        var output = await new ProcessRunner().RunAsync(command, TestContext.Current.CancellationToken).ConfigureAwait(true);
        output.EnsureSuccess();
        var expected = diagrams.Select(spec => spec.Layout(Page, Style)).Concat(chosen).Select(Svg)
            .Concat(new[] { view, chosen[1] }.Select(layout => Encoding.UTF8.GetBytes(layout.Summary)))
            .Select(Convert.ToBase64String);
        Assert.Equal(expected, output.StandardOutput.ReplaceLineEndings("\n").Split('\n'));
    }

    [Fact]
    public void HighlightingABackwardStepKeepsTheArrowheadsAtTheEffects()
    {
        var builder = new DagBuilder();
        var cause = builder.AddLatentVariable("interest");
        var left = builder.AddObservedVariable("study");
        var right = builder.AddObservedVariable("result");
        var isolated = builder.AddObservedVariable("other");
        builder.AddArrow(cause, left);
        builder.AddArrow(cause, right);
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph).WithLabel(left, "Study time");
        Assert.False(graph.IsDSeparated(left, right, [], out var trail));
        var highlighted = diagram.Highlight(trail).Layout(Page, Style);
        var plain = diagram.Layout(Page, Style);

        Assert.Equal("Variables\ninterest [latent]\nstudy (Study time) [observed]\nresult [observed]\nother [observed]\n"
            + "Arrows\ninterest -> study\ninterest -> result\nHighlighted trail\nstudy <- interest -> result\n", highlighted.Summary);
        Assert.Equal(isolated, highlighted.Nodes[^1].Variable);
        Assert.All(plain.Arrows, arrow => Assert.False(arrow.IsHighlighted));
        Assert.All(highlighted.Arrows, arrow =>
        {
            Assert.True(arrow.IsHighlighted);
            Assert.Same(cause, arrow.From);
            Assert.Equal(highlighted.Nodes.Single(node => node.Variable == arrow.To).Bounds.Y, arrow.Points[^1].Y);
        });
        Assert.Equal(plain.Arrows.SelectMany(arrow => arrow.Points), highlighted.Arrows.SelectMany(arrow => arrow.Points));
        Assert.NotEqual(Svg(plain), Svg(highlighted));
    }

    [Fact]
    public void TheSummaryEscapesControlCharactersWithoutChangingLabelsOrIds()
    {
        var builder = new DagBuilder();
        const string Id = "Café\r\n\u001b\u2028\u202e\ud800";
        const string EscapedCause = @"Café\u000D\u000A\u001B\u2028\u202E\uD800";
        const string EscapedEffect = @"x\\u000A";
        const string Label = "A\tB";
        var cause = builder.AddObservedVariable(Id);
        var effect = builder.AddObservedVariable(@"x\u000A");
        builder.AddArrow(cause, effect);
        var graph = builder.Build();
        Assert.False(graph.IsDSeparated(effect, cause, [], out var trail));
        var diagram = CausalPlot.Diagram(graph).WithLabel(cause, Label).Highlight(trail);
        var style = new TextStyle(DejaVuSans.Regular, 14) { UnsupportedText = UnsupportedText.Replace };
        var view = diagram.Layout(Page, style);

        Assert.Equal(Label, view.Nodes[0].Label);
        Assert.True(view.Positions.ContainsKey(Id));
        Assert.Equal($"Variables\n{EscapedCause} (A\\u0009B) [observed]\n{EscapedEffect} [observed]\n"
            + $"Arrows\n{EscapedCause} -> {EscapedEffect}\nHighlighted trail\n{EscapedEffect} <- {EscapedCause}\n",
            view.Summary);
    }

    [Fact]
    public void LayoutErrorsEscapeTheIdEvenWhenTheLabelIsSafe()
    {
        var builder = new DagBuilder();
        var node = builder.AddObservedVariable("a\nb");
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph).WithLabel(node, "a");
        var automatic = Assert.Throws<InvalidOperationException>(() => diagram.Layout(new SizeD(10, 100), Style));
        var pinned = diagram.WithLayout(DagLayout.Layered(graph).Pin(node, 0, 50));
        var fixedNode = Assert.Throws<InvalidOperationException>(() => pinned.Layout(Page, Style));

        Assert.Contains(@"a\u000Ab", automatic.Message, StringComparison.Ordinal);
        Assert.Contains(@"a\u000Ab", fixedNode.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingLabelsUseIdsAndOnlyLatentNodesHaveDashedOutlines()
    {
        var builder = new DagBuilder();
        var measured = builder.AddObservedVariable("speed");
        var hidden = builder.AddLatentVariable("skill");
        builder.AddArrow(hidden, measured);
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph);
        var view = diagram.Layout(Page, Style);
        Assert.Equal("speed", view.Nodes[0].Label);
        Assert.Equal("skill", view.Nodes[1].Label);
        Assert.Throws<ArgumentException>(() => diagram.WithLabel(measured, " "));
        Assert.Throws<ArgumentNullException>(() => diagram.WithLabel(measured, null!));

        var svg = Encoding.UTF8.GetString(Svg(view));
        Assert.Contains("<title>speed</title>", svg, StringComparison.Ordinal);
        Assert.Contains("<title>skill</title>", svg, StringComparison.Ordinal);
        Assert.Equal(2, svg.Split("stroke-dasharray", StringSplitOptions.None).Length);
        Assert.Equal(Page, view.Picture.Size);
        var ink = view.Picture.InkBounds!.Value;
        Assert.True(ink.X >= 0 && ink.Right <= Page.Width && ink.Y >= 0 && ink.Bottom <= Page.Height);
    }

    [Fact]
    public void ADiagramRefusesAnotherGraphAndATrailWithAnAbsentEdge()
    {
        var builder = new DagBuilder();
        var first = builder.AddObservedVariable("x");
        var second = builder.AddObservedVariable("y");
        var before = builder.Build();
        builder.AddArrow(first, second);
        var after = builder.Build();
        Assert.False(after.IsDSeparated(first, second, [], out var trail));
        var diagram = CausalPlot.Diagram(before);
        var other = new DagBuilder();
        var foreign = other.AddObservedVariable("x");
        var target = other.AddObservedVariable("y");
        other.AddArrow(foreign, target);
        var graph = other.Build();
        Assert.False(graph.IsDSeparated(foreign, target, [], out var foreignTrail));
        Assert.Throws<ArgumentException>("trail", () => diagram.Highlight(trail));
        Assert.Throws<ArgumentException>("trail", () => diagram.Highlight(foreignTrail));
        Assert.Throws<ArgumentException>(() => diagram.WithLayout(DagLayout.Layered(after)));
        Assert.Throws<ArgumentException>(() => diagram.WithLabel(foreign, "X"));
        Assert.Throws<ArgumentException>(() => DagLayout.Layered(before).Pin(foreign, 20, 20));
    }

    internal static byte[] Svg(DiagramLayout view)
    {
        using var stream = new MemoryStream();
        SvgWriter.Write(view.Picture, stream);
        return stream.ToArray();
    }
}
