// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.Drawing;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Plot.Tests;

/// <summary>Checks the marker, dashes and fill pattern that a caller chooses in place of those of the series.</summary>
public class ExplicitStyleTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly Column<int> _x = Column.Copy([0, 4]);
    private static readonly Column<int> _y = Column.Copy([1, 3]);
    private static readonly Layer _points = Mark.Points(_x, _y);
    private static readonly Layer _line = Mark.Line(_x, _y);
    private static readonly Layer _boxes = Mark.Rectangles([0, 2], [1, 4], [0, 1], [2, 3]);

    public static TheoryData<string, bool, bool, bool> Marks => new()
    {
        // The name of a mark, and whether it has points, a stroke and a pattern.
        { "points", true, false, false },
        { "residuals", true, false, false },
        { "Q-Q plot", true, false, false },
        { "line", false, true, false },
        { "step", false, true, false },
        { "fitted line", false, true, false },
        { "function", false, true, false },
        { "contours", false, true, false },
        { "ECDF", false, true, false },
        { "range x", false, true, false },
        { "range y", false, true, false },
        { "rule x", false, true, false },
        { "rule y", false, true, false },
        { "box plot", true, true, false },
        { "bars", false, false, true },
        { "counts", false, false, true },
        { "histogram", false, false, true },
        { "rectangles", false, false, true },
        { "band", false, false, false },
        { "area", false, false, false },
    };

    [Theory]
    [MemberData(nameof(Marks))]
    public void AMarkRejectsASettingThatItCannotUse(string name, bool points, bool stroke, bool pattern)
    {
        var layer = Make(name);
        Check(points, () => layer.WithMarker(MarkerShape.Cross));
        Check(points, () => layer.WithMarkerSize(8));
        Check(stroke, () => layer.WithDashes(LineDashes.Dotted));
        Check(stroke, () => layer.WithLineWidth(3));
        Check(pattern, () => layer.WithFillPattern(FillPattern.Dots));

        void Check(bool supported, Func<Layer> set)
        {
            if (supported)
            {
                Assert.NotEqual(layer, set());
            }
            else
            {
                Assert.Throws<InvalidOperationException>(set);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void AnExplicitStyleDrawsTheMarkAndItsSampleAsTheDefaultOfAnotherPlace(string name, bool points, bool stroke, bool pattern)
    {
        // The color hides the place of the layer. Every place, with every choice, must then look like the default of the choice.
        var layer = Make(name).WithColor(Colors.Teal);
        var looks = new HashSet<string>();
        for (var style = 0; style < 6; style++)
        {
            var expected = Draw(style, layer);
            looks.Add(expected);
            var chosen = layer;
            chosen = points ? chosen.WithMarker((MarkerShape)style) : chosen;
            chosen = stroke ? chosen.WithDashes((LineDashes)style) : chosen;
            chosen = pattern ? chosen.WithFillPattern((FillPattern)style) : chosen;
            for (var place = 0; (points || stroke || pattern) && place < 6; place++)
            {
                Assert.Equal(expected, Draw(place, chosen));
            }
        }

        Assert.Equal(points || stroke || pattern ? 6 : 1, looks.Count);

        string Draw(int place, Layer layer) => SvgFile.Write(FixedTextLayout.Create(
            SeriesPlace.Prepare(place, layer, name is "box plot" or "bars" or "counts", legend: true)).Picture);
    }

    [Theory]
    [InlineData(PlotTheme.Light)]
    [InlineData(PlotTheme.Dark)]
    public void RectanglesWithAPlainFillDrawNoPattern(PlotTheme theme)
    {
        // Every series but the first has a pattern by default.
        for (var place = 1; place < 6; place++)
        {
            Assert.NotEmpty(Clips(Draw(place, _boxes)));
            var plain = Draw(place, _boxes.WithFillPattern(FillPattern.Plain));
            Assert.Empty(Clips(plain));
            Assert.Single(plain.Descendants(), e => e.Attribute("stroke") is not null); // Only the axes.
        }

        static IEnumerable<XElement> Clips(XDocument page) => page.Descendants().Where(e => e.Name.LocalName == "clipPath");

        XDocument Draw(int place, Layer layer) =>
            XDocument.Parse(SvgFile.Write(FixedTextLayout.Create(SeriesPlace.Prepare(place, layer, theme: theme)).Picture));
    }

    [Theory]
    [InlineData(PlotTheme.Light, "#000000")]
    [InlineData(PlotTheme.Dark, "#ffffff")]
    public void DashesOfAnUntitledRuleKeepItsColorAndTheStylesAfterIt(PlotTheme theme, string ink)
    {
        var rule = Mark.RuleY(2);
        var page = Read(Panel.Create(rule.WithDashes(LineDashes.Dashed), _line), theme);
        var drawn = Assert.Single(page.Descendants(), e => e.Attribute("stroke-dasharray") is not null);
        Assert.Equal((ink, "6 4"), (drawn.Attribute("stroke")!.Value, drawn.Attribute("stroke-dasharray")!.Value));

        // Without the dashes, the page is that of a plain rule.
        drawn.Attribute("stroke-dasharray")!.Remove();
        Assert.Equal(Read(Panel.Create(rule, _line), theme).ToString(), page.ToString());
        Assert.Equal(Write(Panel.Create(rule, _line)), Write(Panel.Create(rule.WithDashes(LineDashes.Solid), _line)));
    }

    [Fact]
    public void ASettingLeavesTheOriginalUnchangedAndCountsInEquality()
    {
        var points = _points.WithTitle("Series").WithKey("data");
        var before = Write(Panel.Create(points));
        Layer[] changed =
        [
            points.WithMarker(MarkerShape.Disc), points.WithMarker(MarkerShape.Square), points.WithMarkerSize(6), points.WithMarkerSize(9),
        ];
        Assert.Equal(before, Write(Panel.Create(points)));
        Assert.Equal(5, changed.Append(points).Distinct().Count());
        Assert.Equal(changed[1], points.WithMarker(MarkerShape.Cross).WithMarker(MarkerShape.Square));
        Assert.Equal(changed[1].GetHashCode(), points.WithMarker(MarkerShape.Square).GetHashCode());

        // An explicit default is a choice, so it counts, but it draws the same bytes.
        Assert.Equal(before, Write(Panel.Create(changed[0])));
        Assert.Equal(before, Write(Panel.Create(changed[2])));

        Assert.NotEqual(_line, _line.WithDashes(LineDashes.Solid));
        Assert.NotEqual(_line.WithDashes(LineDashes.Dotted), _line.WithDashes(LineDashes.Solid));
        Assert.Equal(_line.WithDashes(LineDashes.Dotted), _line.WithDashes(LineDashes.Dotted));
        Assert.NotEqual(_boxes, _boxes.WithFillPattern(FillPattern.Plain));
        Assert.NotEqual(_boxes.WithFillPattern(FillPattern.Dots), _boxes.WithFillPattern(FillPattern.Plain));
        Assert.Equal(_boxes.WithFillPattern(FillPattern.Dots), _boxes.WithFillPattern(FillPattern.Dots));

        // The other settings and the title keep the choice.
        var styled = _points.WithMarker(MarkerShape.Cross).WithMarkerSize(9);
        Assert.Equal(
            styled.WithTitle("A").WithKey("b").WithOpacity(0.5).WithColor(Colors.Red),
            _points.WithColor(Colors.Red).WithOpacity(0.5).WithKey("b").WithTitle("A").WithMarkerSize(9).WithMarker(MarkerShape.Cross));
    }

    [Fact]
    public void UnknownNamesAndSizesOutOfRangeAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>("shape", () => _points.WithMarker((MarkerShape)6));
        Assert.Throws<ArgumentOutOfRangeException>("shape", () => _points.WithMarker((MarkerShape)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>("dashes", () => _line.WithDashes((LineDashes)6));
        Assert.Throws<ArgumentOutOfRangeException>("pattern", () => _boxes.WithFillPattern((FillPattern)6));
        foreach (var diameter in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1, 0, 16.01 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("diameter", () => _points.WithMarkerSize(diameter));
        }
    }

    [Fact]
    public void ALineAndItsPointsShareASampleWhateverEachChooses()
    {
        // Points have no dashes and a line has no marker, so neither can repeat the choice of the other.
        var line = _line.WithTitle("Measured").WithDashes(LineDashes.LongDashed);
        var points = _points.WithTitle("Measured").WithMarker(MarkerShape.Diamond).WithMarkerSize(10);
        foreach (var panel in new[] { Panel.Create(line, points), Panel.Create(points, line) })
        {
            var entry = Assert.Single(LegendEntry.Group(Figure.Single(panel).Prepare(Token).Panels[0].Layers));
            Assert.Equal(LineDashes.LongDashed, PanelPainter.Dashes(entry.Lined!));
            Assert.Equal(MarkerShape.Diamond, PanelPainter.Shape(entry.Pointed!));
            Assert.Equal(10, PanelPainter.MarkerSize(entry.Pointed!));

            // The mark and its sample draw the same dashes and the same symbol. The large marker divides the line of the sample.
            var page = Read(panel, PlotTheme.Light);
            Assert.Equal(3, page.Descendants().Count(e => e.Attribute("stroke-dasharray")?.Value == "14 5"));
            Assert.Single(Symbols(page).Distinct());
        }

        // Another marker or size needs another row. A choice that looks like the default does not.
        Assert.Equal(2, CountRows(points, points.WithMarker(MarkerShape.Cross)));
        Assert.Equal(2, CountRows(points, points.WithMarkerSize(9)));
        Assert.Equal(2, CountRows(line, line.WithDashes(LineDashes.Solid)));
        Assert.Equal(2, CountRows(_boxes.WithTitle("A"), _boxes.WithTitle("A").WithFillPattern(FillPattern.Dots)));
        Assert.Equal(1, CountRows(_points.WithTitle("A"), _points.WithTitle("A").WithMarker(MarkerShape.Disc).WithMarkerSize(6)));

        static int CountRows(params Layer[] layers) =>
            FixedTextLayout.Create(Figure.Single(Panel.Create(layers)).Prepare()).Labels.Count(label => label.Role == LabelRole.Legend);
    }

    [Fact]
    public void ASharedLegendUsesTheExplicitStylesOfItsMarks()
    {
        Layer[] series =
        [
            _boxes.WithTitle("Measured").WithFillPattern(FillPattern.CrossedLines),
            _line.WithTitle("Measured").WithDashes(LineDashes.DashDot),
            _points.WithTitle("Measured").WithMarker(MarkerShape.Triangle).WithMarkerSize(12),
        ];
        var other = _line.WithTitle("Other").WithDashes(LineDashes.Solid);
        var figure = Figure.Grid(1, 3, Panel.Create([other, .. series]), Panel.Create(series[2]), Panel.Create(series[1], series[0]))
            .WithSharedLegend();
        var layout = FixedTextLayout.Create(figure.Prepare(Token));
        Assert.Empty(layout.Diagnostics);
        Assert.Equal(["Other", "Measured"], layout.Labels.Where(label => label.Role == LabelRole.Legend).Select(label => label.Text));

        // Two lines and the two halves of their sample, then two layers of points and their sample.
        var page = XDocument.Parse(SvgFile.Write(layout.Picture));
        Assert.Equal(4, page.Descendants().Count(e => e.Attribute("stroke-dasharray")?.Value == "8 4 1 4"));
        var symbols = Symbols(page).ToArray();
        Assert.Equal(5, symbols.Length); // Two points in each of two panels, and one sample.
        Assert.Single(symbols.Distinct());

        // A pattern has a clip for each box: two in each of two panels, and one for the sample.
        Assert.Equal(CountClips(FillPattern.Plain) + 5, CountClips(FillPattern.CrossedLines));

        int CountClips(FillPattern pattern)
        {
            var boxes = Panel.Create(series[0].WithFillPattern(pattern));
            var grid = Figure.Grid(1, 2, boxes, boxes).WithSharedLegend();
            return XDocument.Parse(SvgFile.Write(FixedTextLayout.Create(grid.Prepare()).Picture))
                .Descendants().Count(e => e.Attribute("clip-path") is not null);
        }
    }

    [Fact]
    public void ALineOfAnyWidthSharesASampleWithMarksThatHaveNoWidth()
    {
        // Points, bars and bands reject a line width, so they cannot repeat it.
        var line = _line.WithTitle("Measured").WithLineWidth(5);
        Layer[] others = [_points.WithTitle("Measured"), _boxes.WithTitle("Measured"), Make("band").WithTitle("Measured")];
        foreach (var other in others)
        {
            foreach (var panel in new[] { Panel.Create(line, other), Panel.Create(other, line) })
            {
                var entry = Assert.Single(LegendEntry.Group(Figure.Single(panel).Prepare(Token).Panels[0].Layers));
                Assert.Equal(5, entry.Lined!.Style.LineWidth);
            }

            // The sample has the width of the line, wherever the line is.
            var layout = FixedTextLayout.Create(Figure.Grid(1, 2, Panel.Create(other), Panel.Create(line)).WithSharedLegend().Prepare(Token));
            Assert.Single(layout.Labels, label => label.Role == LabelRole.Legend);
            var strokes = XDocument.Parse(SvgFile.Write(layout.Picture)).Descendants().Where(e => e.Attribute("stroke-width")?.Value == "5");
            Assert.Equal(2, strokes.Count());
        }

        // Two lines of different widths still need a sample each. A shared legend, with one for each series, refuses them.
        var thin = _line.WithTitle("Measured").WithLineWidth(1);
        Assert.Equal(2, LegendEntry.Group(Figure.Single(Panel.Create(line, others[0], thin)).Prepare(Token).Panels[0].Layers).Length);
        Assert.False(Figure.Grid(1, 3, Panel.Create(others[0]), Panel.Create(line), Panel.Create(thin)).WithSharedLegend().TryPrepare(out _, out var faults));
        Assert.Contains("'panel-2' and 'panel-3'", Assert.Single(faults).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PointsShareTheRowOfTheFirstOfTwoLines()
    {
        var points = _points.WithTitle("Measured");
        var (wide, thin) = (_line.WithTitle("Measured").WithLineWidth(5), _line.WithTitle("Measured").WithLineWidth(1));
        Check([wide, thin, points], 5);
        Check([wide, points, thin], 5);
        Check([points, wide, thin], 5);
        Check([thin, wide, points], 1);
        Check([points, thin, wide], 1);

        static void Check(Layer[] layers, double width)
        {
            var entries = LegendEntry.Group(Figure.Single(Panel.Create(layers)).Prepare().Panels[0].Layers);
            Assert.Equal(2, entries.Length);
            Assert.Equal(width, Assert.Single(entries, entry => entry.Pointed is not null).Lined!.Style.LineWidth);
        }
    }

    [Fact]
    public void OnlyALargeMarkerWidensTheSampleOfASolidLine()
    {
        var points = _points.WithTitle("Measured");
        Assert.Equal(24, Find(_line).MinimumWidth);
        Assert.Equal(24, Find(_line, 3).MinimumWidth);
        Assert.Equal(43, Find(_line, 16).MinimumWidth); // The disc and its outline are 19 units wide.
        Assert.Equal(33, Find(_line.WithDashes(LineDashes.Dashed)).MinimumWidth); // The disc and its outline are 9 units wide.

        LegendEntry Find(Layer line, double diameter = 6)
        {
            var panel = Panel.Create(line.WithTitle("Measured"), points.WithMarkerSize(diameter));
            return Assert.Single(LegendEntry.Group(Figure.Single(panel).Prepare().Panels[0].Layers));
        }
    }

    [Fact]
    public void EachPartOfASampleComesFromALayerThatCanUseIt()
    {
        // The first layer of each series cannot use the setting of the second, so its place would give another look.
        var boxes = _boxes.WithTitle("Series");
        var line = _line.WithTitle("Series");
        Check(line, boxes.WithFillPattern(FillPattern.Dots), entry => PanelPainter.Pattern(entry.Patterned!) == FillPattern.Dots);
        var page = Read(Panel.Create(line, boxes.WithFillPattern(FillPattern.Dots)), PlotTheme.Light);

        // Dots are dashes of no length. There are two boxes, and the line divides the fill of the sample in two.
        Assert.Equal(4, page.Descendants().Count(e => e.Attribute("stroke-dasharray")?.Value.StartsWith("0 ", StringComparison.Ordinal) == true));
        Check(boxes, line.WithDashes(LineDashes.Dotted), entry => PanelPainter.Dashes(entry.Lined!) == LineDashes.Dotted);
        Check(line, _points.WithTitle("Series").WithMarker(MarkerShape.Cross), entry => PanelPainter.Shape(entry.Pointed!) == MarkerShape.Cross);

        static void Check(Layer first, Layer second, Func<LegendEntry, bool> matches) =>
            Assert.True(matches(Assert.Single(LegendEntry.Group(Figure.Single(Panel.Create(first, second)).Prepare().Panels[0].Layers))));
    }

    [Fact]
    public void AStyleWritesItsChoicesAsText()
    {
        var style = _points.WithMarker(MarkerShape.Cross).WithMarkerSize(9).Style;
        Assert.Contains("Marker = Cross, MarkerSize = 9", style.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ASharedLegendReportsTwoMarksOfASeriesThatDisagree()
    {
        var line = _line.WithTitle("Measured");
        var points = _points.WithTitle("Measured").WithMarker(MarkerShape.Triangle);
        var boxes = _boxes.WithTitle("Measured").WithFillPattern(FillPattern.Dots);

        // The first layer of the series has no marker, so the second panel sets it.
        CheckConflict([line], [points], [points.WithMarker(MarkerShape.Cross)]);
        CheckConflict([line], [points], [points.WithMarkerSize(9)]);
        CheckConflict([points], [line], [line.WithDashes(LineDashes.Dotted)]);
        CheckConflict([line], [boxes], [boxes.WithFillPattern(FillPattern.Plain)]);

        // A size of 6 is the default, and says the same.
        Assert.True(Figure.Grid(1, 2, Panel.Create(points), Panel.Create(points.WithMarkerSize(6))).WithSharedLegend().TryPrepare(out _, out _));

        // So does an explicit style that is the default of the series. The default of the second series is dashed.
        CheckAgreement(line, line.WithDashes(LineDashes.Solid), line.WithDashes(LineDashes.Dashed));
        CheckAgreement(_points.WithTitle("Measured"), _points.WithTitle("Measured").WithMarker(MarkerShape.Disc), points);
        CheckAgreement(_boxes.WithTitle("Measured"), boxes.WithFillPattern(FillPattern.Plain), boxes);
        var before = _line.WithTitle("Before");
        Assert.True(CanShare(Panel.Create(before, line), Panel.Create(line.WithDashes(LineDashes.Dashed))));
        Assert.False(CanShare(Panel.Create(before, line), Panel.Create(line.WithDashes(LineDashes.Solid))));

        // An untitled layer changes the color of the series after it, but not its default style.
        Assert.True(CanShare(Panel.Create(_line, line), Panel.Create(line.WithDashes(LineDashes.Solid))));
        Assert.False(CanShare(Panel.Create(_line, line), Panel.Create(line.WithDashes(LineDashes.Dashed))));

        static void CheckAgreement(Layer plain, Layer same, Layer other)
        {
            Assert.True(CanShare(Panel.Create(plain), Panel.Create(same)));
            Assert.True(CanShare(Panel.Create(same), Panel.Create(plain)));
            Assert.False(CanShare(Panel.Create(plain), Panel.Create(other)));
        }

        static bool CanShare(Panel left, Panel right) => Figure.Grid(1, 2, left, right).WithSharedLegend().TryPrepare(out _, out _);

        static void CheckConflict(Layer[] first, Layer[] second, Layer[] third)
        {
            var grid = Figure.Grid(1, 3, Panel.Create(first), Panel.Create(second), Panel.Create(third));
            Assert.True(grid.TryPrepare(out _, out _));
            Assert.False(grid.WithSharedLegend().TryPrepare(out _, out var faults));
            var fault = Assert.Single(faults);
            Assert.Equal((PlotDiagnosticCode.InvalidData, "panel-3", "legend"), (fault.Code, fault.Panel, fault.Channel));
            Assert.Contains("'panel-2' and 'panel-3'", fault.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ExplicitStylesDecideWhichSeriesLookAlike()
    {
        // The same explicit style is reported, even on series whose defaults differ and whose colors do.
        CheckAlike(_points.WithMarker(MarkerShape.Cross), _points.WithMarker(MarkerShape.Cross));
        CheckAlike(_line.WithDashes(LineDashes.Dotted), _line.WithDashes(LineDashes.Dotted));
        CheckAlike(_boxes.WithFillPattern(FillPattern.Plain), _boxes.WithFillPattern(FillPattern.Plain));

        // So is an explicit style that repeats the default of another series.
        CheckAlike(_points, _points.WithMarker(MarkerShape.Disc));
        CheckAlike(_line.WithDashes(LineDashes.Dashed), _line);

        // A size or a width is too weak a difference to count.
        CheckAlike(_points.WithMarker(MarkerShape.Cross).WithMarkerSize(3), _points.WithMarker(MarkerShape.Cross).WithMarkerSize(4));
        CheckAlike(_line.WithDashes(LineDashes.Solid).WithLineWidth(3), _line.WithDashes(LineDashes.Solid));

        // A difference in one setting alone is enough.
        Assert.Empty(Report(_points.WithMarker(MarkerShape.Cross), _points.WithMarker(MarkerShape.Square)));
        Assert.Empty(Report(_line.WithDashes(LineDashes.Solid), _line.WithDashes(LineDashes.Dotted)));
        Assert.Empty(Report(_boxes.WithFillPattern(FillPattern.Plain), _boxes.WithFillPattern(FillPattern.Dots)));

        // The seventh line has the dashes of the second by default. A choice for the second moves the report to the fifth.
        var lines = Enumerable.Repeat(_line, 7).ToArray();
        Assert.Contains("'Series 6' looks like 'Series 1'", Assert.Single(Report(lines)).Message, StringComparison.Ordinal);
        lines[1] = _line.WithDashes(LineDashes.DashDot);
        lines[4] = _line.WithDashes(LineDashes.Dashed);
        Assert.Contains("'Series 6' looks like 'Series 4'", Assert.Single(Report(lines)).Message, StringComparison.Ordinal);

        static void CheckAlike(Layer first, Layer second)
        {
            var problem = Assert.Single(Report(first, second));
            Assert.Equal(PlotDiagnosticCode.IndistinctSeries, problem.Code);
            Assert.Contains("'Series 1' looks like 'Series 0'", problem.Message, StringComparison.Ordinal);
        }

        static IEnumerable<PlotDiagnostic> Report(params Layer[] layers)
        {
            var panel = Panel.Create([.. layers.Select((layer, i) => layer.WithTitle($"Series {i}"))]);
            Assert.NotNull(FigureLayout.Create(
                Figure.Single(panel).Prepare(), new(1200, 800), new FixedTextMeasurer(), out var diagnostics,
                TestContext.Current.CancellationToken));
            return diagnostics;
        }
    }

    [Fact]
    public void CapsAndCrossbarsStaySolid()
    {
        foreach (var layer in new[] { Mark.RangeY([1, 2], [1, 2], [3, 4], caps: true), Make("box plot") })
        {
            var page = Read(Panel.Create(layer.WithColor(Colors.Red).WithDashes(LineDashes.Dotted)), PlotTheme.Light);
            var strokes = page.Descendants().Where(e => e.Attribute("stroke")?.Value == "#ff0000")
                .Select(e => e.Attribute("stroke-dasharray")?.Value);
            Assert.Equal(["1 4", null], strokes);
        }
    }

    [Fact]
    public void ALegendRowHoldsTheLargestMarker()
    {
        var points = _points.WithMarkerSize(16);
        var entries = LegendEntry.Group(
            Figure.Single(Panel.Create(points.WithTitle("A"), points.WithTitle("B").WithMarker(MarkerShape.Triangle))).Prepare(Token).Panels[0].Layers);
        Assert.All(entries, entry =>
        {
            var reach = Marker.Create(PanelPainter.Shape(entry.Pointed!), 16).Reach;
            Assert.True(entry.MinimumHeight >= 2 * (reach + Marker.OutlineWidth));
        });

        // A small marker leaves the height to a line that is wider.
        var small = Panel.Create(Make("box plot").WithTitle("A").WithMarkerSize(0.5).WithLineWidth(8));
        Assert.Equal(8, Assert.Single(LegendEntry.Group(Figure.Single(small).Prepare(Token).Panels[0].Layers)).MinimumHeight);
    }

    private static Layer Make(string name)
    {
        return name switch
        {
            "points" => _points,
            "residuals" => Mark.Residuals([1.0, 2.0], [0.5, -0.5]),
            "Q-Q plot" => Mark.QqPlot([1.0, 2.0, 4.0], new NormalDistribution(0, 1)),
            "line" => _line,
            "step" => Mark.Step(_x, _y, StepPosition.End),
            "fitted line" => Mark.FittedLine(LinearRegression.Fit([0, 1, 2], [2.0, 3.0, 5.0]), new Range<int>(0, 2)),
            "function" => Mark.Function(x => x * x, new Range<double>(0, 2), 5),
            "contours" => Mark.Contours((x, y) => x + y, new(0, 2), new(0, 2), 3, 3, [1.5]),
            "ECDF" => Mark.Ecdf([1, 2, 2, 3]),
            "range x" => Mark.RangeX([1, 2], [1, 2], [3, 4], caps: true),
            "range y" => Mark.RangeY([1, 2], [1, 2], [3, 4], caps: false),
            "rule x" => Mark.RuleX(2),
            "rule y" => Mark.RuleY(2),
            "box plot" => Mark.BoxPlot([1, 2, 3, 4, 20]),
            "bars" => Mark.Bars(["a", "b"], [1, 2]),
            "counts" => Mark.Counts(Column.Copy(["a", "b", "b"])),
            "histogram" => Mark.Histogram<int>([0, 1, 1], Bins.Edges<int>([0, 1, 2]), HistogramScale.Count),
            "rectangles" => _boxes,
            "band" => Mark.Band([1, 2], [1, 2], [3, 4]),
            "area" => Mark.Area([1, 2], [1, 2], 0),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    /// <summary>Reads the outline of each point on a page. Two layers can define the same outline under two names.</summary>
    private static IEnumerable<string> Symbols(XDocument page)
    {
        var outlines = page.Descendants().Where(e => e.Attribute("id") is not null)
            .ToDictionary(e => $"#{e.Attribute("id")!.Value}", e => e.DescendantsAndSelf().First(child => child.Attribute("d") is not null).Attribute("d")!.Value);
        return page.Descendants().Where(e => e.Name.LocalName == "use" && e.Attribute("x") is not null)
            .Select(e => outlines[e.Attribute(XName.Get("href", "http://www.w3.org/1999/xlink"))!.Value]);
    }

    private static string Write(Panel panel) => SvgFile.Write(FixedTextLayout.Create(Figure.Single(panel).Prepare()).Picture);

    private static XDocument Read(Panel panel, PlotTheme theme) =>
        XDocument.Parse(SvgFile.Write(FixedTextLayout.Create(Figure.Single(panel).WithTheme(theme).Prepare()).Picture));
}
