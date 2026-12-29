// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class CountAxisTests
{
    // On this page the usual step for a few observations is 0.5.
    private static readonly SizeD _page = new(640, 480);

    // This one has room for only four intervals.
    private static readonly SizeD _small = new(320, 240);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void SmallCountsHaveATickAtEachWholeNumber()
    {
        var counts = Mark.Counts(Column.Copy(["A", "A", "B"]));
        var histogram = Mark.Histogram([0, 0, 1], Bins.Edges([0, 1, 2]), HistogramScale.Count);

        Assert.Equal("0 1 2", YTicks(Panel.Create(counts)));
        Assert.Equal("0 1 2", YTicks(Panel.Create(histogram)));
        Assert.Equal("0 1 2", YTicks(Panel.Create(histogram).WithY(Axis.Linear().Reverse())));

        // Without a margin, half of a count would be the usual step on a small page too.
        Assert.Equal("0 1 2", YTicks(Panel.Create(counts).WithY(Axis.Linear().WithMargin(0)), _small));
    }

    [Fact]
    public void SharedCountsUseChosenTicksUntilTheCallerRestoresAutomaticTicks()
    {
        var counts = Panel.Create(Mark.Counts(Column.Copy(["A", "A", "B"])));
        var chosen = Axis.Linear().WithTicks([0.5, 1.5], ["low", "high"]);

        Assert.Equal("low high low high", Read(chosen));
        Assert.Empty(Read(chosen.WithTicks<int>([])));
        Assert.Equal("0 1 2 0 1 2", Read(chosen.WithAutomaticTicks()));

        string Read(Axis axis) => YTicks(Figure.Grid(1, 2, counts, counts.WithY(axis)).WithSharedY(), _page);
    }

    [Fact]
    public void LargeCountsKeepTheUsualSpacing()
    {
        var values = Enumerable.Repeat("A", 1200).Concat(Enumerable.Repeat("B", 3400)).ToArray();

        var counts = YTicks(Panel.Create(Mark.Counts(Column.Copy(values))));

        Assert.Equal("0 1000 2000 3000", counts);
        Assert.Equal(YTicks(Plots.Bars(["A", "B"], [1200, 3400])), counts);
    }

    [Theory]
    [InlineData(0, 1, "0 1")]
    [InlineData(0, 2.5, "0 1 2")]
    [InlineData(0.5, 3.2, "1 2 3")]
    [InlineData(0, 10, "0 5 10")] // The usual step would be 2.5.
    [InlineData(0, 0.5, "0")]
    [InlineData(0.2, 0.8, "")]
    public void ExplicitLimitsKeepOnlyTheWholeNumbersInside(double start, double end, string expected)
    {
        var axis = Axis.Linear(new Range<double>(start, end));

        Assert.Equal(expected, YTicks(Panel.Create(Mark.Counts(Column.Copy(["A", "A", "B"]))).WithY(axis), _small));
    }

    [Fact]
    public void AnotherKindOfLayerOnTheAxisKeepsDecimalTicks()
    {
        var bins = Bins.Edges([0, 1, 2]);
        var counts = Mark.Histogram([0, 0, 1], bins, HistogramScale.Count);
        var decimals = Mark.Line(Column.Copy([0, 2]), Column.Copy([0.5, 1.5]));

        Assert.Equal("0.0 0.5 1.0 1.5 2.0", YTicks(Panel.Create(counts, decimals)));
        Assert.Equal("0.0 0.5 1.0 1.5 2.0", YTicks(Panel.Create(decimals, counts)));
        Assert.Equal("0.0 0.5 1.0 1.5 2.0", YTicks(Panel.Create(counts, Mark.RuleY(1.5))));

        // A vertical rule is not on this axis.
        Assert.Equal("0 1 2", YTicks(Panel.Create(counts, Mark.RuleX(0.5))));
    }

    [Fact]
    public void DensitiesSharesAndIntegerColumnsKeepDecimalTicks()
    {
        var density = Mark.Histogram([0, 0, 1], Bins.Edges([0, 1, 2]), HistogramScale.Density);

        Assert.Contains(".", YTicks(Panel.Create(density)), StringComparison.Ordinal);
        Assert.Contains(".", YTicks(Panel.Create(Mark.Ecdf([1, 2, 3]))), StringComparison.Ordinal);
        Assert.Equal("0.0 0.5 1.0 1.5 2.0", YTicks(Plots.Bars(["A", "B"], [2, 1])));
    }

    [Theory]
    [InlineData(BarLayout.Grouped, "0 1 2")]
    [InlineData(BarLayout.Stacked, "0 1 2 3")]
    public void SeveralCountLayersKeepWholeNumbers(BarLayout layout, string expected)
    {
        var first = Mark.Counts(Column.Copy(["A", "A", "B"]));
        var second = Mark.Counts(Column.Copy(["A", "B", "B"]));

        Assert.Equal(expected, YTicks(Panel.Create(first, second).WithBarLayout(layout)));
    }

    [Fact]
    public void ASquareRootAxisOfCountsHasWholeNumbers()
    {
        var counts = Panel.Create(Mark.Counts(Column.Copy([.. Enumerable.Repeat("A", 9), "B"])));
        Assert.Equal("0 1 4 9", YTicks(counts.WithY(Axis.SquareRoot())));

        // No whole number between 2 and 3.5 has a whole root, and only 1 is between 0.5 and 1.5.
        Assert.Equal("2 3", YTicks(counts.WithY(Axis.SquareRoot(new Range<double>(2, 3.5)))));
        Assert.Equal("1", YTicks(counts.WithY(Axis.SquareRoot(new Range<double>(0.5, 1.5)))));
    }

    [Fact]
    public void ALogarithmicAxisOfNoCountsHasWholeNumbers()
    {
        // Counts stand on zero, which this axis cannot show. Only a layer without rows gets as far as the ticks.
        var panel = Panel.Create(Mark.Counts(Column.Copy(Array.Empty<string>())));

        Assert.Equal("1 10 100", YTicks(panel.WithY(Axis.Log10(new Range<double>(0.01, 100)))));
    }

    [Fact]
    public void PanelsThatShareAnAxisHaveWholeNumbersOnlyWhenAllShowCounts()
    {
        var bins = Bins.Edges([0, 1, 2]);
        var counts = Panel.Create(Mark.Histogram([0, 0, 1], bins, HistogramScale.Count));
        var line = Plots.Line([0, 2], [0.5, 1.5]);

        Assert.Equal("0 1 2 0 1 2", Read(counts, counts, shared: true));
        Assert.Equal("0 1 2 0 1 2", Read(counts, Panel.Create(), shared: true));
        Assert.Equal("0.0 0.5 1.0 1.5 2.0 0.0 0.5 1.0 1.5 2.0", Read(counts, line, shared: true));
        Assert.StartsWith("0 1 2 0.", Read(counts, line, shared: false), StringComparison.Ordinal);

        static string Read(Panel left, Panel right, bool shared)
        {
            var figure = Figure.Grid(1, 2, left, right);
            return YTicks(shared ? figure.WithSharedY() : figure, new(640, 480));
        }
    }

    [Fact]
    public void WholeTicksCoverEveryRangeWithoutAFraction()
    {
        foreach (var kind in new[] { ScaleKind.Linear, ScaleKind.SquareRoot })
        {
            for (var tenths = 1; tenths <= 150; tenths++)
            {
                foreach (var start in new[] { 0m, 0.3m, 7m })
                {
                    var domain = new PreparedDomain(ExactNumber.FromDecimal(start), ExactNumber.FromDecimal(start + (tenths / 10m)));
                    var inside = (int)(decimal.Floor(start + (tenths / 10m)) - decimal.Ceiling(start)) + 1;
                    for (var intervals = 1; intervals <= 10; intervals++)
                    {
                        Check(Ticks.Choose(domain, intervals, kind, wholeNumbers: true), inside);
                    }

                    Assert.All(Ticks.ListSparse(domain, kind, wholeNumbers: true), ticks => Check(ticks, inside));
                }
            }
        }

        static void Check(IReadOnlyList<Tick> ticks, int inside)
        {
            Assert.InRange(ticks.Count, Math.Min(inside, 2), Math.Min(inside, 11));
            Assert.All(ticks, tick => Assert.Equal(ExactNumber.FromInteger(tick.Value.RoundToInteger()), tick.Value));
            Assert.All(ticks, tick => Assert.InRange(tick.Fraction, 0, 1));
        }
    }

    private static string YTicks(Panel panel, SizeD? size = null) => YTicks(Figure.Single(panel), size ?? _page);

    private static string YTicks(Figure figure, SizeD size)
    {
        var layout = figure.Prepare().Layout(size, new TextStyle(DejaVuSans.Regular, 12), CultureInfo.InvariantCulture, Token);
        return string.Join(' ', layout.Labels.Where(label => label.Role == LabelRole.YTick).Select(label => label.Text));
    }
}
