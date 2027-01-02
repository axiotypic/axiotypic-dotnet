// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class LongNameTests
{
    private const double Tolerance = 1e-9;

    private static readonly SizeD _page = new(640, 480);
    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);

    // Each character is 6 units wide, and a line is 10 units high.
    private static readonly FixedTextMeasurer _text = new();

    // From 21 to 32 characters.
    private static readonly string[] _names =
    [
        "Reading comprehension", "Phonological awareness", "Spoken language and listening", "Number recognition and counting",
        "Early writing and spelling", "Working memory and attention", "Social and emotional development", "Fine motor skills and drawing",
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(4, false)]
    [InlineData(8, true)]
    public void LongCategoryNamesFitTheDefaultPage(int count, bool turned)
    {
        // Eight names have about 75 units each, which is less than a word such as "comprehension", so they turn. Four have 150.
        Assert.Equal((21, 32), (_names.Min(name => name.Length), _names.Max(name => name.Length)));
        var names = _names[..count];
        int[] heights = [5, 3, 6, 2, 7, 4, 1, 8];
        var prepared = Figure.Single(Plots.Bars(names, heights[..count])).Prepare(Token);
        var layout = prepared.Layout(_page, _style, CultureInfo.InvariantCulture, Token);

        CheckLabels(layout, _page);
        var labels = Labels(layout, LabelRole.XTick);
        Assert.All(labels, label => Assert.Equal(turned, label.IsTurned));
        Assert.Equal(names, NamesByPlace(layout));
        Assert.Contains($"X categories include {names[0]}", prepared.Summary, StringComparison.Ordinal);
        Assert.Equal(names, prepared.Panels[0].X.Categories);
    }

    [Theory]
    [InlineData(LegendPlacement.Below)]
    [InlineData(LegendPlacement.Right)]
    public void TwentyFourTitledLinesLeaveRoomForThePlot(LegendPlacement placement)
    {
        var layers = Enumerable.Range(1, 24)
            .Select(i => Mark.Line(Column.Copy([0, 1, 2]), Column.Copy([i, i + 2, i + 1])).WithTitle($"School {i}")).ToArray();
        var figure = Figure.Single(Panel.Create(layers)).WithLegendPlacement(placement);
        var layout = figure.Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token);

        CheckLabels(layout, _page);
        var area = layout.Panels[0].PlotArea;
        Assert.True(area.Height >= 240, $"The plot area is {area.Height} units high.");
        Assert.True(area.Width >= 240, $"The plot area is {area.Width} units wide.");
        var legend = Labels(layout, LabelRole.Legend);
        Assert.Equal(Enumerable.Range(1, 24).Select(i => $"School {i}"), legend.Select(label => label.Text));
        Assert.All(legend, label => Assert.True(placement == LegendPlacement.Below ? label.Box.Y > area.Bottom : label.Box.X > area.Right));
    }

    [Theory]
    [InlineData(206, "aaaa bbb|cc|ddd e", 1, false)]
    [InlineData(120, "aaaa|bbb|cc|ddd|e", 2, false)]
    [InlineData(70, "aaaa bbb|cc|ddd e", 1, true)]
    public void NamesUseTheFirstShapeThatFits(double width, string expected, int lines, bool turned)
    {
        ArgumentNullException.ThrowIfNull(expected);

        // The names take 48, 12 and 30 units. One line needs (48 + 12) / 2 + 5 = 35 units for each category, so an axis of 105 units.
        var prepared = Figure.Single(Plots.Bars(["aaaa bbb", "cc", "ddd e"], [1, 2, 3])).Prepare(Token);
        var layout = Create(prepared, new(width, 200));
        var labels = Labels(layout, LabelRole.XTick);

        Assert.Equal(expected.Split('|').Order(), labels.Select(label => label.Text).Order());
        Assert.Equal(lines, labels.Select(label => label.Box.Y).Distinct().Count());
        Assert.All(labels, label => Assert.Equal(turned, label.IsTurned));

        // The strip for the labels is as high as the lines, or as the longest name when it is turned.
        Assert.Equal(200 - 8 - (turned ? 48 : 10 * lines) - 9, layout.Panels[0].PlotArea.Bottom, Tolerance);
        CheckLabels(layout, new(width, 200));
    }

    [Fact]
    public void ATurnedNameReadsUpwardAndEndsAtItsTick()
    {
        var layout = Create(Figure.Single(Plots.Bars(["aaaaaaaaaa", "bbbbb"], [1, 2])).Prepare(Token), new(80, 200));
        var labels = Labels(layout, LabelRole.XTick);
        var (panel, top) = (layout.Panels[0], layout.Panels[0].PlotArea.Bottom + 9);

        for (var i = 0; i < 2; i++)
        {
            var (label, length) = (labels[i], i == 0 ? 60 : 30);
            var center = panel.PlotArea.X + (panel.PlotArea.Width * (i + 0.5) / 2);
            Assert.True(label.IsTurned);
            Assert.Equal(center - 5, label.Box.X, Tolerance);
            Assert.Equal(top, label.Box.Y, Tolerance);
            Assert.Equal((10, length), (label.Box.Width, label.Box.Height));
            Assert.Equal(center + 3, label.Baseline.X, Tolerance);
            Assert.Equal(top + length, label.Baseline.Y, Tolerance);
        }
    }

    [Fact]
    public void ReversedNamesStayUnderTheirOwnBars()
    {
        var panel = Plots.Bars(["aaaa bbb", "cccc ddd", "eeee fff"], [1, 2, 3]);
        var forward = Create(Figure.Single(panel).Prepare(Token), new(130, 200));
        var reversed = Create(Figure.Single(panel.WithX(Axis.Category().Reverse())).Prepare(Token), new(130, 200));

        Assert.Equal(["aaaa bbb", "cccc ddd", "eeee fff"], NamesByPlace(forward));
        Assert.Equal(["eeee fff", "cccc ddd", "aaaa bbb"], NamesByPlace(reversed));
        Assert.Equal(6, Labels(forward, LabelRole.XTick).Length);
    }

    [Fact]
    public void ANameThatFitsInNoShapeIsNamedWithItsNeed()
    {
        // A turned name of 120 units needs a page of 120 + 16 for the padding, 9 for the tick and some room for the vertical axis.
        var word = new string('w', 20);
        var fault = Assert.Single(Fail(Figure.Single(Plots.Bars([word, "b"], [1, 2])), new(100, 140)));
        Assert.Equal("x", fault.Channel);
        Assert.StartsWith(
            $"The category '{word}' on the x axis of panel 'panel-1' needs 120 units of height to read upward, but the page of 100 by 140 leaves ",
            fault.Message, StringComparison.Ordinal);

        // Too many names for the width, even when each takes only the height of a line.
        var many = Enumerable.Range(10, 30).Select(i => $"n{i}").ToArray();
        fault = Assert.Single(Fail(Figure.Single(Plots.Bars(many, Enumerable.Range(1, 30).ToArray())), new(200, 200)));
        Assert.StartsWith(
            "The x axis of panel 'panel-1' needs 300 units of width to show 30 tick labels that read upward, but the page of 200 by 200 leaves ",
            fault.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, LegendPlacement.Below)]
    [InlineData(false, LegendPlacement.Right)]
    [InlineData(true, LegendPlacement.Below)]
    [InlineData(true, LegendPlacement.Right)]
    public void AWordWiderThanThePageIsNamed(bool shared, LegendPlacement placement)
    {
        var word = new string('w', 120);
        var line = Panel.Create(Mark.Line(Column.Copy([1, 2]), Column.Copy([3, 4])).WithTitle(word));
        var figure = (shared ? Figure.Grid(1, 2, line, line).WithSharedLegend() : Figure.Single(line)).WithLegendPlacement(placement);

        // The sample takes 24 units and the gap after it 4.
        var fault = Assert.Single(Fail(figure, _page), fault => fault.Channel == "legend");
        Assert.Contains("'wwww", fault.Message, StringComparison.Ordinal);
        Assert.Contains("needs 720 units of width, but the page of 640 by 480 leaves 596.", fault.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLegendBelowFillsItsRowsFromLeftToRight()
    {
        // Each column has a sample of 24, a gap of 4 and its widest entry, with 16 between columns. So three columns take
        // 28 + 30 + 16 + 28 + 18 + 16 + 28 + 12 = 176 units, which the page of 192 leaves, and four columns take more.
        var figure = Titled("aaaaa", "b", "cc", "dd", "eee", "f");
        var layout = Create(figure.Prepare(Token), new(192, 200));
        var legend = Labels(layout, LabelRole.Legend);

        Assert.Equal(["aaaaa", "b", "cc", "dd", "eee", "f"], legend.Select(label => label.Text));
        Assert.Equal([36, 110, 172, 36, 110, 172], legend.Select(label => label.Box.X));
        Assert.Equal([168, 168, 168, 182, 182, 182], legend.Select(label => label.Box.Y));

        // One unit less leaves room for two columns.
        var narrower = Labels(Create(figure.Prepare(Token), new(191, 200)), LabelRole.Legend);
        Assert.Equal([36, 110, 36, 110, 36, 110], narrower.Select(label => label.Box.X));
    }

    [Fact]
    public void TheLegendOnTheRightStartsBesideThePlotAndUsesASecondColumnWhenItMust()
    {
        var figure = Titled("aaaaa", "b", "cc", "dd", "eee", "f").WithLegendPlacement(LegendPlacement.Right);
        var layout = Create(figure.Prepare(Token), new(300, 200));
        var legend = Labels(layout, LabelRole.Legend);
        var area = layout.Panels[0].PlotArea;

        Assert.All(legend, label => Assert.Equal(300 - 8 - 30, label.Box.X, Tolerance));
        Assert.Equal(Enumerable.Range(0, 6).Select(i => area.Y + (14 * i)), legend.Select(label => label.Box.Y));
        Assert.True(area.Right + 12 <= 300 - 8 - 58 + Tolerance);

        // Six rows take 80 units and three rows take 38. The page leaves 64.
        var low = Labels(Create(figure.Prepare(Token), new(300, 80)), LabelRole.Legend);
        Assert.Equal(2, low.Select(label => label.Box.X).Distinct().Count());
    }

    [Fact]
    public void ALongLegendEntryBreaksAtSpaces()
    {
        // The page leaves 200 - 16 - 28 = 156 units, or 26 characters, for an entry.
        var layout = Create(Titled("Pupils who started in the first term", "Others").Prepare(Token), new(200, 200));
        Assert.Equal(["Pupils who started", "in the first term", "Others"], Labels(layout, LabelRole.Legend).Select(label => label.Text));
        CheckLabels(layout, new(200, 200));
    }

    [Fact]
    public void AWideLegendBreaksWhenItWouldTakeMostOfThePage()
    {
        // Each entry fits the page on one line, but 24 rows would leave no room for the plot.
        var titles = Enumerable.Range(10, 24).Select(i => $"Pupils of the school with the number {i} in the region of the north").ToArray();
        var layout = Titled(titles).Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token);
        Assert.True(layout.Panels[0].PlotArea.Height > 50);
        Assert.True(Labels(layout, LabelRole.Legend).Length > 24);
        CheckLabels(layout, _page);
    }

    [Fact]
    public void AnEntryInASingleColumnBreaksOnlyIfItMust()
    {
        // The page leaves 156 units for an entry. Only the first is longer.
        string[] titles = ["Average income before taxes", "Average monthly income"];
        foreach (var height in new[] { 116, 300 })
        {
            var page = new SizeD(200, height);
            var layout = Titled(titles).Prepare(Token).Layout(page, _style, CultureInfo.InvariantCulture, Token);
            Assert.Equal(["Average income", "before taxes", "Average monthly income"], Labels(layout, LabelRole.Legend).Select(label => label.Text));
            CheckLabels(layout, page);
        }
    }

    [Fact]
    public void ALegendOnTheRightCanLeaveOutTheSpacesAroundATitle()
    {
        var title = "School" + new string(' ', 20);
        var prepared = Titled(title).WithLegendPlacement(LegendPlacement.Right).Prepare(Token);

        // The title takes 156 units with its spaces, which is all that the page of 200 leaves for it.
        Assert.Equal("School", Assert.Single(Labels(Create(prepared, new(199, 200)), LabelRole.Legend)).Text);
        Assert.Equal("School", Assert.Single(Labels(Create(prepared, new(200, 200)), LabelRole.Legend)).Text);
        Assert.Equal(title, Assert.Single(Labels(Create(prepared, new(500, 200)), LabelRole.Legend)).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALegendOnTheRightIsOutsideTheColorBar(bool shared)
    {
        var points = Mark.Points(Column.Copy([0, 1, 2]), Column.Copy([3, 1, 2])).WithColorValues(Column.Copy([0, 50, 100])).WithTitle("Schools");
        var panel = Panel.Create(points);
        var figure = shared ? Figure.Grid(1, 2, panel, panel).WithSharedColorScale().WithSharedLegend() : Figure.Single(panel);
        var layout = figure.WithLegendPlacement(LegendPlacement.Right).Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token);

        CheckLabels(layout, _page);
        var bar = Labels(layout, LabelRole.ColorTick);
        var legend = Assert.Single(Labels(layout, LabelRole.Legend));
        Assert.NotEmpty(bar);
        Assert.All(bar, label => Assert.True(label.Box.X > layout.Panels[^1].PlotArea.Right));

        // The sample is to the left of the text.
        Assert.All(bar, label => Assert.True(label.Box.Right < legend.Box.X - 12));
    }

    [Fact]
    public void ATextInThePlotCannotReachOverALegendOnTheRight()
    {
        // The text is 120 units long and starts near the right end of the plot area.
        var line = Mark.Line(Column.Copy([0, 1]), Column.Copy([0, 1])).WithTitle("Schools");
        var label = Mark.Text(Column.Copy([1]), Column.Copy([1]), Column.Copy([new string('w', 20)])).WithTextPlacement(TextPlacement.Right);
        var figure = Figure.Single(Panel.Create(line, label)).WithLegendPlacement(LegendPlacement.Right);
        Assert.Null(FigureLayout.Create(figure.Prepare(Token), _page, _text, out var faults, Token));
        Assert.Contains("past the right edge of the space beside the legend", Assert.Single(faults).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALegendOnTheRightUsesTheFewestColumnsThatFit()
    {
        // Two columns need 3 rows and 252 units. Three columns are narrower, because the two long titles share one.
        var figure = Titled("ABCDEFGHIJKLMNO", "a", "b", "abcdefghijklmno", "c", "d").WithLegendPlacement(LegendPlacement.Right);
        var legend = Labels(Create(figure.Prepare(Token), new(640, 80)), LabelRole.Legend);
        Assert.Equal(2, legend.Select(label => label.Box.X).Distinct().Count());

        // On a narrow page the plot needs the width.
        legend = Labels(Create(figure.Prepare(Token), new(300, 80)), LabelRole.Legend);
        Assert.Equal(3, legend.Select(label => label.Box.X).Distinct().Count());
    }

    [Theory]
    [InlineData(false, 61, 64)]
    [InlineData(true, 130, 136)]
    public void ShortNamesTurnWhenOneLineIsTooHigh(bool grid, double narrow, double wide)
    {
        // A turned letter is lower than a line of text, so it leaves more height for the vertical axis.
        var panel = Plots.Bars(["A", "B"], [1, 2]);
        var prepared = (grid ? Figure.Grid(1, 2, panel, panel).WithSharedX() : Figure.Single(panel)).Prepare(Token);
        foreach (var page in new SizeD[] { new(narrow, 58), new(wide, 58), new(4 * wide, 58) })
        {
            var layout = prepared.Layout(page, _style, CultureInfo.InvariantCulture, Token);
            Assert.All(Labels(layout, LabelRole.XTick), label => Assert.True(label.IsTurned));
            CheckLabels(layout, page);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AVerticalAxisThatFitsInNoShapeIsNamed(bool grid)
    {
        foreach (var names in new string[][] { ["A", "B"], ["Northern", "Southern"] })
        {
            var panel = Plots.Bars(names, [1, 2]);
            var faults = Fail(grid ? Figure.Grid(1, 2, panel, panel).WithSharedX() : Figure.Single(panel), new(500, 30));
            Assert.Equal(grid ? 2 : 1, faults.Length);
            Assert.All(faults, fault => Assert.Equal("y", fault.Channel));
            Assert.All(faults, fault => Assert.StartsWith("The y axis of panel", fault.Message, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("North East", "North  East")]
    [InlineData("North East", "North East ")]
    public void NamesThatDifferOnlyInTheirSpacesDoNotBreak(string first, string second)
    {
        // A break would hide the difference, even if only one of the names has a break.
        var prepared = Figure.Single(Plots.Bars([first, second], [1, 2])).Prepare(Token);
        var turned = 0;
        for (var width = 100; width <= 260; width++)
        {
            var labels = Labels(prepared.Layout(new(width, 200), _style, CultureInfo.InvariantCulture, Token), LabelRole.XTick);
            Assert.Equal([first, second], labels.Select(label => label.Text));
            turned += labels[0].IsTurned ? 1 : 0;
        }

        Assert.InRange(turned, 1, 160);
    }

    [Theory]
    [InlineData(LegendPlacement.Below)]
    [InlineData(LegendPlacement.Right)]
    public void ALargerPageIsNeverRefusedAndNoLabelsOverlap(LegendPlacement placement)
    {
        var random = new Philox(7);
        var (drawn, refused, turned, broken) = (0, 0, 0, 0);
        for (var i = 0; i < 40; i++)
        {
            // Some figures have only one-letter names, which are lower when they turn. Some titles have spaces around them.
            var brief = i % 4 == 0;
            var names = Enumerable.Range(0, 1 + random.NextInt32(6)).Select(item => $"{(char)('a' + item)}{(brief ? "" : Words())}").ToArray();
            var heights = names.Select((_, item) => item + 1).ToArray();
            var layers = Enumerable.Range(0, random.NextInt32(6)).Select(item =>
                Mark.Bars(Column.Copy(names), Column.Copy(heights)).WithTitle($"{item}{Words()}{new string(' ', random.NextInt32(3) * random.NextInt32(12))}")).Prepend(Mark.Bars(Column.Copy(names), Column.Copy(heights)));
            var prepared = Figure.Single(Panel.Create([.. layers])).WithLegendPlacement(placement).Prepare(Token);
            var before = new bool[30];
            for (var width = 50; width <= 400; width += 10)
            {
                var fits = false;
                for (var row = 0; row < before.Length; row++)
                {
                    var page = new SizeD(width, 36 + (9 * row));
                    var layout = FigureLayout.Create(prepared, page, _text, out var faults, Token);
                    Assert.False(layout is null && (fits || before[row]), $"Figure {i} is refused on a page of {page}, but not on a smaller one.");
                    before[row] = fits = layout is not null;
                    if (layout is null)
                    {
                        Assert.NotEmpty(faults);
                        refused++;
                        continue;
                    }

                    CheckLabels(layout, page);
                    Assert.Equal(names, NamesByPlace(layout));
                    drawn++;
                    turned += Labels(layout, LabelRole.XTick)[0].IsTurned ? 1 : 0;
                    broken += Labels(layout, LabelRole.XTick).Length > names.Length ? 1 : 0;
                }
            }
        }

        Assert.All([drawn, refused, turned, broken], count => Assert.True(count > 100, $"Only {count} pages."));

        string Words() => string.Concat(Enumerable.Range(0, random.NextInt32(5)).Select(_ => " " + new string('x', 1 + random.NextInt32(8))));
    }

    [Theory]
    [InlineData(LegendPlacement.Below)]
    [InlineData(LegendPlacement.Right)]
    public void SharedAxesStayAlignedWhenOnePanelHasTurnedNamesOrAWideLegend(LegendPlacement placement)
    {
        var names = Enumerable.Range(10, 10).Select(i => $"Measurement_{i}").ToArray();
        var turned = Plots.Bars(names, Enumerable.Range(1, 10).ToArray());
        var numeric = Panel.Create(Mark.Line(Column.Copy([0, 1]), Column.Copy([2, 9])).WithTitle("Expected score in each of the years"));
        var brief = Plots.Bars(["A", "B"], [3, 4]);
        var layout = Figure.Grid(1, 3, turned, numeric, brief).WithSharedY().WithLegendPlacement(placement).Prepare(Token)
            .Layout(_page, _style, CultureInfo.InvariantCulture, Token);

        CheckLabels(layout, _page);
        Assert.Equal(10, layout.Labels.Count(label => label.Role == LabelRole.XTick && label.IsTurned));
        Assert.All(layout.Panels, panel => Assert.Equal(layout.Panels[0].PlotArea.Y, panel.PlotArea.Y, Tolerance));
        Assert.All(layout.Panels, panel => Assert.Equal(layout.Panels[0].PlotArea.Height, panel.PlotArea.Height, Tolerance));

        // Two panels with the same names in one column keep the same width, although only one has a legend.
        var titled = Panel.Create(Mark.Bars(Column.Copy(names), Column.Copy([.. Enumerable.Range(1, 10)])).WithTitle("First year"));
        var column = Figure.Grid(2, 1, titled, turned).WithSharedX().WithLegendPlacement(placement).Prepare(Token)
            .Layout(new(400, 480), _style, CultureInfo.InvariantCulture, Token);
        CheckLabels(column, new(400, 480));
        Assert.Equal(20, column.Labels.Count(label => label.Role == LabelRole.XTick && label.IsTurned));
        Assert.Equal(column.Panels[0].PlotArea.X, column.Panels[1].PlotArea.X, Tolerance);
        Assert.Equal(column.Panels[0].PlotArea.Width, column.Panels[1].PlotArea.Width, Tolerance);
    }

    [Theory]
    [InlineData(LegendPlacement.Below)]
    [InlineData(LegendPlacement.Right)]
    public void NoLabelsOverlapInAGridOfAnySize(LegendPlacement placement)
    {
        var names = new[] { "North region", "South", "East and west coast" };
        var bars = Mark.Bars(Column.Copy(names), Column.Copy([1, 2, 3]));
        var first = Panel.Create(bars.WithTitle("Pupils seen in the first year"), bars.WithTitle("Others").WithKey("others"));
        var second = Panel.Create(bars.WithTitle("Pupils seen in the first year"));
        var grid = Figure.Grid(2, 2, first, second, second);
        var before = new bool[12];
        var drawn = 0;
        foreach (var prepared in new[] { grid, grid.WithSharedX(), grid.WithSharedX(AxisSharing.Column).WithSharedY().WithSharedLegend() }
            .Select(figure => figure.WithLegendPlacement(placement).Prepare()))
        {
            Array.Clear(before);
            for (var width = 120; width <= 700; width += 20)
            {
                var fits = false;
                for (var row = 0; row < before.Length; row++)
                {
                    var page = new SizeD(width, 120 + (40 * row));
                    var layout = FigureLayout.Create(prepared, page, _text, out _, Token);
                    Assert.False(layout is null && (fits || before[row]), $"A page of {page} is refused, but a smaller one is not.");
                    before[row] = fits = layout is not null;
                    if (layout is not null)
                    {
                        CheckLabels(layout, page);
                        drawn++;
                    }
                }
            }
        }

        Assert.True(drawn > 300, $"Only {drawn} pages.");
    }

    [Theory]
    [InlineData(LegendPlacement.Below)]
    [InlineData(LegendPlacement.Right)]
    public void ASharedLegendFollowsTheSameRules(LegendPlacement placement)
    {
        var panels = Enumerable.Range(0, 4).Select(panel => Panel.Create([.. Enumerable.Range(1, 6).Select(i =>
            Mark.Line(Column.Copy([0, 1]), Column.Copy([i, panel])).WithTitle($"Schools in region {(panel * 6) + i}"))])).ToArray();
        var layout = Figure.Grid(2, 2, panels).WithSharedLegend().WithLegendPlacement(placement).WithTitle("Scores").Prepare(Token)
            .Layout(_page, _style, CultureInfo.InvariantCulture, Token);

        CheckLabels(layout, _page);
        var legend = Labels(layout, LabelRole.Legend);
        Assert.Equal(24, legend.Length);
        var (right, bottom) = (layout.Panels.Max(panel => panel.Bounds.Right), layout.Panels.Max(panel => panel.Bounds.Bottom));
        Assert.All(legend, label => Assert.True(placement == LegendPlacement.Below ? label.Box.Y >= bottom : label.Box.X >= right));
        Assert.Equal(placement == LegendPlacement.Below ? 3 : 1, legend.Select(label => label.Box.X).Distinct().Count());
    }

    [Fact]
    public void ThePlacementIsPartOfTheFigureAndStartsBelow()
    {
        var figure = Titled("First", "Second");
        var right = figure.WithLegendPlacement(LegendPlacement.Right);

        Assert.Equal(figure, figure.WithLegendPlacement(LegendPlacement.Below));
        Assert.NotEqual(figure, right);
        Assert.Equal(figure, right.WithLegendPlacement(LegendPlacement.Below));
        Assert.Equal(figure.Prepare(Token).Summary, right.Prepare(Token).Summary);
        Assert.Throws<ArgumentOutOfRangeException>(() => figure.WithLegendPlacement((LegendPlacement)42));

        // Without a legend the placement changes nothing on the page.
        Assert.Equal(
            Write(figure.WithLegend(false).Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token)),
            Write(right.WithLegend(false).Prepare(Token).Layout(_page, _style, CultureInfo.InvariantCulture, Token)));
    }

    [Theory]
    [InlineData(LegendPlacement.Below)]
    [InlineData(LegendPlacement.Right)]
    public void BothLanguagesGiveTheSameFigure(LegendPlacement placement)
    {
        int[] heights = [5, 3, 6, 2, 7, 4, 1, 8];
        var title = "Mean gain on each measure between the first and the last week";
        var csharp = Figure.Single(Panel.Create(Mark.Bars(Column.Copy(_names), Column.Copy(heights)).WithTitle(title))).WithLegendPlacement(placement);
        var layer = FSharp.Mark.withTitle(title, FSharp.Mark.bars(_names, heights));
        var fsharp = FSharp.Figure.withLegendPlacement(placement, FSharp.Figure.single(FSharp.Panel.create([layer])));

        Assert.Equal(csharp, fsharp);
        var (first, second) = (csharp.Prepare(Token), fsharp.Prepare(Token));
        Assert.Equal(first.Summary, second.Summary);
        Assert.Equal(TableEmitter.Write(first), TableEmitter.Write(second));
        Assert.Equal(
            Write(first.Layout(_page, _style, CultureInfo.InvariantCulture, Token)),
            Write(second.Layout(_page, _style, CultureInfo.InvariantCulture, Token)));
    }

    private static Figure Titled(params string[] titles) => Figure.Single(Panel.Create([.. titles.Select((title, i) =>
        Mark.Line(Column.Copy([0, 1]), Column.Copy([i, i + 1])).WithTitle(title))]));

    private static PlotLayout Create(PreparedFigure figure, SizeD page)
    {
        var layout = FigureLayout.Create(figure, page, _text, out var faults, Token);
        Assert.True(layout is not null, string.Join('\n', faults.Select(fault => fault.Message)));
        return layout;
    }

    private static ImmutableArray<PlotDiagnostic> Fail(Figure figure, SizeD size)
    {
        Assert.Null(FigureLayout.Create(figure.Prepare(), size, _text, out var faults, Token));
        Assert.All(faults, fault => Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, fault.Code));
        return faults;
    }

    private static PlacedLabel[] Labels(PlotLayout layout, LabelRole role) => [.. layout.Labels.Where(label => label.Role == role)];

    /// <summary>Joins the lines with the same center, from left to right.</summary>
    private static IEnumerable<string> NamesByPlace(PlotLayout layout) => Labels(layout, LabelRole.XTick)
        .GroupBy(label => Math.Round(label.Box.X + (label.Box.Width / 2), 6)).OrderBy(group => group.Key)
        .Select(group => string.Join(' ', group.OrderBy(label => label.Box.Y).Select(label => label.Text)));

    private static byte[] Write(PlotLayout layout)
    {
        using var stream = new MemoryStream();
        layout.WriteSvg(stream);
        return stream.ToArray();
    }

    /// <summary>Checks that every label is on the page and that no two of them overlap each other or a plot area.</summary>
    private static void CheckLabels(PlotLayout layout, SizeD page)
    {
        var boxes = layout.Labels.Select(label => label.Box).Concat(layout.Panels.Select(panel => panel.PlotArea)).ToArray();
        for (var i = 0; i < boxes.Length; i++)
        {
            var box = boxes[i];
            Assert.True(
                box.X >= -Tolerance && box.Y >= -Tolerance && box.Right <= page.Width + Tolerance && box.Bottom <= page.Height + Tolerance,
                $"{box} leaves a page of {page}.");
            foreach (var other in boxes.AsSpan(0, i))
            {
                var width = Math.Min(box.Right, other.Right) - Math.Max(box.X, other.X);
                var height = Math.Min(box.Bottom, other.Bottom) - Math.Max(box.Y, other.Y);
                Assert.False(width > 0.001 && height > 0.001, $"{box} and {other} overlap on a page of {page}.");
            }
        }
    }
}
