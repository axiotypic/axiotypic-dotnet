// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Causal.Plot;

public sealed class LabelTests
{
    private const double Em = 14;
    private static readonly TextStyle Style = new(DejaVuSans.Regular, Em);

    [Theory]
    [InlineData(DiagramDirection.TopToBottom, false)]
    [InlineData(DiagramDirection.TopToBottom, true)]
    [InlineData(DiagramDirection.LeftToRight, false)]
    [InlineData(DiagramDirection.LeftToRight, true)]
    public void ALineBreakDrawsTwoLinesInsideTheOutline(DiagramDirection direction, bool isTreatment)
    {
        var builder = new DagBuilder();
        var tutoring = builder.AddObservedVariable("tutoring");
        builder.AddArrow(tutoring, builder.AddObservedVariable("passed"));
        var graph = builder.Build();
        var diagram = CausalPlot.Diagram(graph).WithLabel(tutoring, "Weekly\ntutoring")
            .WithLayout(DagLayout.Layered(graph).WithDirection(direction));
        var view = (isTreatment ? diagram.Intervene(tutoring, value: 1) : diagram).Layout(Style);

        var box = view.Nodes[0].Bounds;
        string[] expected = isTreatment ? ["Treatment", "Weekly", "tutoring"] : ["Weekly", "tutoring"];
        DrawnText[] lines = [.. DrawnText.Read(view).Take(expected.Length)];
        Assert.Equal(expected, lines.Select(line => line.Text));
        Assert.All(lines, line =>
        {
            Assert.True(line.Ink.X > box.X && line.Ink.Right < box.Right && line.Ink.Y > box.Y && line.Ink.Bottom < box.Bottom, $"{line} {box}");
            Assert.Equal(view.Nodes[0].Center.X, line.Ink.X + line.Ink.Width / 2, 0.1 * Em);
        });
        Assert.All(lines.Zip(lines.Skip(1)), pair => Assert.True(pair.First.Ink.Bottom < pair.Second.Ink.Y, $"{pair}"));

        // Only the outline of this variable is taller.
        Assert.True(box.Height > view.Nodes[1].Bounds.Height + Em);
        Assert.Equal("Weekly\ntutoring", view.Nodes[0].Label);
        Assert.Contains("tutoring (Weekly\\u000Atutoring) [observed", view.Summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    [InlineData("\v")]
    [InlineData("\f")]
    [InlineData("\u0085")]
    [InlineData("\u2028")]
    [InlineData("\u2029")]
    public void EveryLineBreakThatASingleLineRefusesStartsANewLine(string lineBreak)
    {
        Assert.Throws<TypographyException>(() => TextLayout.SingleLine($"a{lineBreak}b", Style, TestContext.Current.CancellationToken));
        Assert.Equal(["a", "b"], Lines($"a{lineBreak}b"));
        // An empty line keeps its height.
        Assert.Equal(Outline("a\nb\nc").Height, Outline($"a{lineBreak}{lineBreak}c").Height);
    }

    [Fact]
    public void ACarriageReturnAndAVerticalTabLeaveAnEmptyLine()
    {
        Assert.Equal(Outline("a\nb\nc").Height, Outline("a\r\vc").Height);
        Assert.Equal(Outline("a\nc").Height, Outline("a\r\nc").Height);
    }

    [Theory]
    [InlineData("Hours of tutoring in each week of the last school year", 100)]
    [InlineData("Hours of tutoring in each week of the last school year", 60)]
    [InlineData("Score in internationalization examinations", 80)]
    [InlineData("internationalization", 5)]
    [InlineData("a b  c", 1)]
    public void ALabelBreaksAtSpacesToStayWithinTheLargestWidth(string label, double width)
    {
        ArgumentNullException.ThrowIfNull(label);
        string[] lines = Lines(label, width);
        Assert.Equal(label.Split(' ', StringSplitOptions.RemoveEmptyEntries), lines.SelectMany(line => line.Split(' ')));
        Assert.All(lines, line => Assert.True(Width(line) <= width || !line.Contains(' ', StringComparison.Ordinal), line));
        // The first word of the next line would not fit on this one.
        Assert.All(lines.Zip(lines.Skip(1)), pair => Assert.True(Width($"{pair.First} {pair.Second.Split(' ')[0]}") > width, $"{pair}"));
        // The outline leaves 0.9 em on each side of the widest line, and is never narrower than 3 em.
        Assert.Equal(Math.Max(3 * Em, lines.Max(Width) + 1.8 * Em), Outline(label, width).Width, 9);

        static double Width(string line) => TextLayout.SingleLine(line, Style) is var text
            ? Math.Max(text.Advance, text.InkBounds!.Value.Right) - Math.Min(0, text.InkBounds.Value.Left) : 0;
    }

    [Fact]
    public void TheLargestWidthKeepsLineBreaksAndAppliesToIds()
    {
        Assert.Equal(["one", "two", "three", "four"], Lines("one two\nthree four", 50));
        Assert.Equal(["one two", "three four"], Lines("one two\nthree four", 100));

        var builder = new DagBuilder();
        builder.AddObservedVariable("hours of tutoring");
        var diagram = CausalPlot.Diagram(builder.Build());
        var whole = diagram.Layout(Style);
        var broken = diagram.WithMaximumLabelWidth(70).Layout(Style);
        Assert.Equal(["hours of tutoring"], DrawnText.Read(whole).Select(line => line.Text));
        Assert.Equal(["hours of", "tutoring"], DrawnText.Read(broken).Select(line => line.Text));
        Assert.Equal(whole.Summary, broken.Summary);
        Assert.Equal("hours of tutoring", broken.Nodes[0].Label);

        foreach (double width in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("width", () => diagram.WithMaximumLabelWidth(width));
        }
    }

    private static string[] Lines(string label, double? width = null) => [.. DrawnText.Read(Draw(label, width)).Select(line => line.Text)];

    private static RectD Outline(string label, double? width = null) => Draw(label, width).Nodes[0].Bounds;

    private static DiagramLayout Draw(string label, double? width)
    {
        var builder = new DagBuilder();
        var variable = builder.AddObservedVariable("x");
        var diagram = CausalPlot.Diagram(builder.Build()).WithLabel(variable, label);
        return (width is { } largest ? diagram.WithMaximumLabelWidth(largest) : diagram).Layout(Style);
    }
}
