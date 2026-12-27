// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Statistics;
using Axiotypic.Plot.Svg;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;
using Gallery = Axiotypic.Plot.FSharp.Tests.Gallery;

namespace Axiotypic.Plot.Tests;

public class GalleryTests
{
    [Fact]
    public void FittedLine()
    {
        int[] x = [0, 1, 10];
        double[] y = [10, -7, 22];
        var domain = new Range<int>(0, 10);
        var panel = Plots.Points(x, y)
            .Add(Mark.FittedLine(LinearRegression.Fit(x, y), domain).WithTitle("Least squares"))
            .WithX(Axis.Linear(domain).WithTitle("Dose"))
            .WithY(Axis.Linear().WithTitle("Response"));
        var figure = Figure.Single(panel).WithTitle("Response by dose");
        Array.Clear(x);
        Array.Clear(y);

        Compare("fitted-line", figure, Gallery.fit());
    }

    [Fact]
    public void OrderedCounts()
    {
        var stages = CategorySet.CreateOrdered(40, 10, 70);
        var answers = Series.Create([70, 40, 70], "stage", stages);
        var figure = Figure.Single(Plots.Counts(answers)).WithTitle("Responses by stage");

        Compare("stages", figure, Gallery.stages());
    }

    [Fact]
    public void Histogram()
    {
        double[] values = [0, 1, 1, 2, 4];
        double[] edges = [0, 1, 4];
        var layer = Mark.Histogram(values, Bins.Edges(edges), HistogramScale.Density);

        Compare("histogram", Figure.Single(Panel.Create(layer)), Gallery.histogram());
    }

    [Fact]
    public void RulesAndRectangles()
    {
        var boxes = Mark.Rectangles([0, 1], [1, 3], [-1, 0], [2, 1]);
        var panel = Panel.Create(boxes, Mark.RuleX(2), Mark.RuleY(0));

        Compare("intervals", Figure.Single(panel), Gallery.intervals());
    }

    [Fact]
    public void DecimalSecondsAndLargeIntegers()
    {
        var panel = Plots.Line([1L << 53, (1L << 53) + 1], [1m, 1.0000000000000001m]).WithX(Axis.Linear().Reverse());

        Compare("precise", Figure.Single(panel), Gallery.precise());
    }

    [Fact]
    public void MaskAndOption()
    {
        ReadOnlySpan<int> x = [1, 2, 3];
        var panel = Plots.Line(Column.Copy(x), Column.Copy([3.0, 0, 5], [true, false, true]));

        Compare("gap", Figure.Single(panel), Gallery.gap());
    }

    [Fact]
    public void NoCompleteRows()
    {
        var panel = Plots.Points(Column.Copy([1]), Column.FromNullable<double>([null]));

        Compare("empty", Figure.Single(panel), Gallery.empty());
    }

    [Fact]
    public void MeasuredLimits()
    {
        var panel = Plots.Line([0.0, 1], [1.0, 3])
            .WithX(Axis.Linear().WithTitle("Time (s)"))
            .WithY(Axis.Linear(new Range<double>(0, 4)).WithTitle("Distance (m)"));

        Compare("measured", Figure.Single(panel), Gallery.measured());
    }

    [Fact]
    public void FrameAndTensor()
    {
        var source = Source.FromFrame(new DataFrame([new Series<double>([2, 4]).WithName("dose")]));
        var values = new ReadOnlyTensorSpan<double>([3, 7, 5, 9], [2], [2]);
        var panel = Plots.Points(source.Column<double>("dose"), Column.FromTensor(values));

        Compare("frame", Figure.Single(panel), Gallery.frame());
    }

    [Fact]
    public void SharedLegend()
    {
        string[] regions = ["West", "East"];
        var panel = Panel.Create(
                Mark.Bars(regions, [2, 3]).WithTitle("Sales"),
                Mark.Points(Column.Copy(regions), Column.Copy([1, 2])).WithTitle("Sales"))
            .WithX(Axis.Category());
        var figure = Figure.Single(panel).WithTheme(PlotTheme.Dark).WithDescription("Sales by region");

        Compare("shared", figure, Gallery.shared());
    }

    [Fact]
    public void BothLanguagesReportTheSameDeclinedAndReplacedLabel()
    {
        var first = Figure.Single(Plots.Line(Column.Copy([1, 2, 3]), Column.FromNullable<double>([3, null, 5]))).WithTitle("a漢");
        var second = FSharp.Figure.withTitle("a漢", Gallery.gap());
        using var output = new MemoryStream();
        var left = Assert.Throws<PlotException>(() => PlotSvg.Write(first, output));
        var right = Assert.Throws<PlotException>(() => Gallery.write(second));
        Assert.Equal(0, output.Length);
        Assert.Equal(left.Diagnostics.Select(Describe), right.Diagnostics.Select(Describe));

        var style = new TextStyle(DejaVuSans.Regular, 12) { UnsupportedText = UnsupportedText.Replace };
        var a = first.Prepare().Layout(new(640, 480), style, CultureInfo.InvariantCulture);
        var b = second.Prepare().Layout(new(640, 480), style, CultureInfo.InvariantCulture);
        Assert.Equal(a.Diagnostics.Select(Describe), b.Diagnostics.Select(Describe));
        Assert.Equal(SvgFile.Write(a.Picture), SvgFile.Write(b.Picture));

        static (PlotDiagnosticCode, string?, int?, int?) Describe(PlotDiagnostic diagnostic)
        {
            return (diagnostic.Code, diagnostic.Label, diagnostic.Text?.Start, diagnostic.Text?.Length);
        }
    }

    private static void Compare(string name, Figure csharp, Figure fsharp)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ExpectedText", $"{name}.txt");
        var expected = File.ReadAllText(path).ReplaceLineEndings("\n");
        var first = csharp.Prepare();
        var second = fsharp.Prepare();
        Assert.Equal(expected, TableEmitter.Write(first));
        Assert.Equal(expected, TableEmitter.Write(second));
        Assert.Equal(first.Summary, second.Summary);

        var size = new SizeD(1200, 800);
        var style = new TextStyle(DejaVuSans.Regular, 12);
        var left = first.Layout(size, style, CultureInfo.InvariantCulture);
        var right = second.Layout(size, style, CultureInfo.InvariantCulture);
        Assert.Equal<PlacedLabel>(left.Labels, right.Labels);
        Assert.Equal(left.Diagnostics.Select(d => d.Code), right.Diagnostics.Select(d => d.Code));
        Assert.Equal(SvgFile.Write(left.Picture), SvgFile.Write(right.Picture));

        // Exchange figures across the language boundary and use the style-free writer in both directions.
        using var output = new MemoryStream();
        PlotSvg.Write(fsharp, output);
        Assert.Equal(Gallery.write(csharp), output.ToArray());
    }
}
