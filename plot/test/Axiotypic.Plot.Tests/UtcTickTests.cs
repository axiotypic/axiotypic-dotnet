// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Plot.Raster;

namespace Axiotypic.Plot.Tests;

public class UtcTickTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly DateTimeOffset _january = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _february = _january.AddMonths(1);
    private static readonly DateTimeOffset _march = _january.AddMonths(2);
    private static readonly SizeD _page = new(960, 480);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChosenMonthsUseElapsedUtcTimeAndKeepTheOriginalOffsets(bool reverse)
    {
        var local = _february.ToOffset(TimeSpan.FromHours(-7));
        var layer = Mark.RangeY([_january, local, _march], [1, 2, 3], [2, 3, 4], caps: false).WithKey("forecast");
        var panel = Panel.Create(layer);
        var axis = Axis.Utc(_january, _march);
        var chosen = axis.WithUtcTicks([_january, local, _march]);
        var original = Figure.Single(panel.WithX(axis)).Prepare(Token);
        var prepared = Figure.Single(panel.WithX(chosen)).Prepare(Token);
        Assert.Equal(original.Summary, prepared.Summary);
        Assert.True(local.EqualsExact(prepared.GetTable("forecast").Values<DateTimeOffset>("position")[1]));

        var layout = Draw(panel.WithX(reverse ? chosen.Reverse() : chosen));
        var labels = layout.Labels.Where(label => label.Role == LabelRole.XTick).ToArray();
        Assert.Equal(["Jan 2024", "Feb 2024", "Mar 2024"], labels.Select(label => label.Text));
        var centers = labels.Select(label => label.Box.X + (label.Box.Width / 2)).ToArray();
        var scale = layout.Panels[0].X!;
        Assert.Equal(scale.ToPosition(_january), centers[0], 10);
        Assert.Equal(scale.ToPosition(_february), centers[1], 10);
        Assert.Equal(scale.ToPosition(_march), centers[2], 10);
        Assert.Equal(31d / 29, (centers[1] - centers[0]) / (centers[2] - centers[1]), 1e-12);
    }

    [Fact]
    public void InstantsMustIncreaseAfterConversionToUtc()
    {
        var first = _january.ToOffset(TimeSpan.FromHours(8));
        var next = _january.AddHours(1).ToOffset(TimeSpan.FromHours(-3));
        var axis = Axis.Utc();
        Assert.Equal(axis.WithUtcTicks([_january, _january.AddHours(1)]), axis.WithUtcTicks([first, next]));
        Assert.Throws<ArgumentException>("values", () => axis.WithUtcTicks([first, _january]));
        Assert.Throws<ArgumentException>("values", () => axis.WithUtcTicks([next, first]));
        var local = DateTime.SpecifyKind(_january.UtcDateTime, DateTimeKind.Local);
        Assert.Throws<ArgumentException>("values", () => axis.WithUtcTicks([local]));
        Assert.Throws<ArgumentException>("values", () => axis.WithUtcTicks([_january.Date]));
        Assert.Throws<ArgumentException>("values", () => axis.WithUtcTicks<int>([]));
    }

    [Fact]
    public void LiteralLabelsAreCopiedAndMatchedToTheRightInstantAfterClipping()
    {
        DateTimeOffset[] dates = [_january.AddDays(-1), _january, _february, _march, _march.AddDays(1)];
        string[] names = ["before", "a.b", "mid-point", "last", "after"];
        var original = Axis.Utc(_january, _march);
        var x = original.WithUtcTicks(dates, names);
        var equivalent = original.WithUtcTicks(dates.Select(date => new DateTime64(date)).ToArray(), names);
        var hash = x.GetHashCode();
        dates[1] = _march;
        names[2] = "changed";
        Assert.Equal(equivalent, x);
        Assert.Equal(hash, equivalent.GetHashCode());
        Assert.Equal(hash, x.GetHashCode());

        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NegativeSign = "−";
        var panel = Plots.Points([_january, _march], [1, 2]);
        var layout = Draw(panel.WithX(x.WithTitle("Date").WithMargin(0).Reverse()), culture);
        Assert.Equal(["a.b", "mid-point", "last"], Labels(layout));
        Assert.Equal(original, x.WithAutomaticTicks());
        Assert.Equal(SvgFile.Write(Draw(panel.WithX(original)).Picture),
            SvgFile.Write(Draw(panel.WithX(x.WithAutomaticTicks())).Picture));
    }

    [Fact]
    public void EmptyOrOffPageTicksNeverSupplyLimits()
    {
        var panel = Plots.Line([_january, _march], [0, 1]);
        var axis = Axis.Utc().WithMargin(0);
        Assert.Equal(axis.WithUtcTicks<DateTimeOffset>([]), axis.WithUtcTicks<DateTimeOffset>([], []));
        foreach (var x in new[] { axis.WithUtcTicks<DateTimeOffset>([]), axis.WithUtcTicks([_march.AddTicks(1)]) })
        {
            var layout = Draw(panel.WithX(x));
            Assert.Empty(Labels(layout));
            Assert.Equal(Draw(panel.WithX(axis)).Panels[0].X!.Domain, layout.Panels[0].X!.Domain);
        }

        var single = axis.WithUtcTicks([_january.AddDays(-1), _february, _march.AddDays(1)]);
        Assert.Equal(["1 Feb 2024"], Labels(Draw(panel.WithX(single))));
        var empty = Draw(Panel.Create().WithX(single));
        Assert.Null(empty.Panels[0].X);
        Assert.Empty(Labels(empty));
    }

    [Fact]
    public void GeneratedClockLabelsRetainTheFinestRequestedFraction()
    {
        var midnight = _january.UtcDateTime;
        var first = midnight.AddTicks(-1);
        var last = midnight.AddTicks(1);
        var axis = Axis.Utc(first, last).WithUtcTicks([first, midnight, last]);
        var layout = Draw(Plots.Line([first, last], [1, 2]).WithX(axis));
        Assert.Equal(["31 Dec 2023 23:59:59.9999999", "1 Jan 2024 00:00:00.0000000", "1 Jan 2024 00:00:00.0000001"], Labels(layout));
        Assert.Empty(layout.Diagnostics);

        var noon = midnight.AddHours(12);
        var panel = Plots.Points([noon, noon.AddMinutes(3)], [1, 2]);
        var x = Axis.Utc().WithUtcTicks([noon.AddMilliseconds(120), noon.AddMinutes(1), noon.AddMinutes(3).AddMilliseconds(5)]);
        Assert.Equal(["12:00:00.120", "12:01:00.000", "12:03:00.005"], Labels(Draw(panel.WithX(x))));
    }

    [Fact]
    public void OnlyVisibleInstantsDetermineTheCalendarLabels()
    {
        var nextYear = _january.AddYears(1);
        var axis = Axis.Utc(_january, nextYear);
        var panel = Plots.Points([_january, nextYear], [1, 2]);
        var years = axis.WithUtcTicks([_january.AddTicks(-1), _january, nextYear, nextYear.AddTicks(1)]);
        Assert.Equal(["2024", "2025"], Labels(Draw(panel.WithX(years))));

        var dates = axis.WithUtcTicks([_january, _march.AddDays(-1), nextYear]);
        Assert.Equal(["1 Jan 2024", "29 Feb 2024", "1 Jan 2025"], Labels(Draw(panel.WithX(dates))));
    }

    [Fact]
    public void CalendarNamesUseTheLayoutCultureAndStayDistinct()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        var months = culture.DateTimeFormat.AbbreviatedMonthNames;
        months[0] = "JAN";
        culture.DateTimeFormat.AbbreviatedMonthNames = months;
        var axis = Axis.Utc().WithUtcTicks([_january, _february]);
        var panel = Plots.Points([_january, _february], [0, 1]).WithX(axis);
        Assert.Equal(["JAN 2024", "Feb 2024"], Labels(Draw(panel, culture)));

        months[1] = "JAN";
        culture.DateTimeFormat.AbbreviatedMonthNames = months;
        Assert.Equal(["2024-01-01T00:00:00.0000000Z", "2024-02-01T00:00:00.0000000Z"], Labels(Draw(panel, culture)));
        Assert.Equal(["Jan 2024", "Feb 2024"], Labels(Draw(panel)));
    }

    [Fact]
    public void InvalidRequestsFailBeforeLayout()
    {
        var axis = Axis.Utc();
        Assert.Throws<ArgumentNullException>("values", () => axis.WithUtcTicks<DateTime>(null!));
        Assert.Throws<ArgumentNullException>("labels", () => axis.WithUtcTicks([_january], null!));
        Assert.Throws<ArgumentException>("labels", () => axis.WithUtcTicks([_january], []));
        Assert.Throws<ArgumentException>("labels", () => axis.WithUtcTicks([_january], [" "]));
        Assert.Throws<ArgumentException>("labels", () => axis.WithUtcTicks([_january, _february], ["a", "a"]));
        foreach (var other in new[] { Axis.Linear(), Axis.Category(), Axis.Log10(), Axis.SquareRoot() })
        {
            var figure = Figure.Single(Panel.Create().WithY(other.WithUtcTicks([_january])));
            Assert.False(figure.TryPrepare(out _, out var faults));
            var fault = Assert.Single(faults);
            Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, fault.Code);
            Assert.Equal("y", fault.Channel);
        }
    }

    [Fact]
    public void SharedRequestsCompareInstantsAndLabelsBeforeClipping()
    {
        var y = Axis.Utc(_january, _march);
        var ticks = y.WithUtcTicks([_january, _march], ["start", "end"]);
        var first = Plots.Points([1], [_january]).WithY(ticks);
        var second = Plots.Points([2], [_march]);
        var same = y.WithUtcTicks([_january.ToOffset(TimeSpan.FromHours(2)), _march], ["start", "end"]);
        foreach (var right in new[] { y, same })
        {
            var grid = Figure.Grid(1, 2, first, second.WithY(right)).WithSharedY();
            var layout = grid.Layout(_page, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture);
            Assert.Equal(["start", "end", "start", "end"],
                layout.Labels.Where(label => label.Role == LabelRole.YTick).Select(label => label.Text));
        }

        foreach (var other in new[]
        {
            y.WithUtcTicks([_january, _march], ["start", "finish"]),
            y.WithUtcTicks([_january, _march, _march.AddDays(1)], ["start", "end", "outside"]),
        })
        {
            var grid = Figure.Grid(1, 2, first, second.WithY(other)).WithSharedY();
            Assert.False(grid.TryPrepare(out _, out var faults));
            var fault = Assert.Single(faults);
            Assert.Equal(PlotDiagnosticCode.InvalidData, fault.Code);
            Assert.Equal("y", fault.Channel);
            Assert.Contains("panel-1", fault.Message, StringComparison.Ordinal);
            Assert.Contains("panel-2", fault.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SmallCellsNeverDropExplicitTicks()
    {
        var x = Axis.Utc().WithUtcTicks([_january, _february], ["start", new string('W', 100)]);
        var panel = Plots.Points([_january, _february], [0, 1]);
        var grid = Figure.Grid(1, 2, panel.WithX(x), panel.WithX(Axis.Utc())).WithSharedX();
        Assert.False(grid.Prepare(Token).TryLayout(_page, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture,
            TestContext.Current.CancellationToken, out _, out var faults));
        Assert.Contains(faults, fault => fault.Code == PlotDiagnosticCode.NotEnoughSpace && fault.Panel == "panel-1" && fault.Channel == "x");
    }

    [Fact]
    public void DistinctInstantsThatRoundToTheSameFractionReportPrecisionLoss()
    {
        var end = DateTimeOffset.MaxValue;
        var x = Axis.Utc(DateTimeOffset.MinValue, end).WithUtcTicks([end.AddTicks(-1), end]);
        var prepared = Figure.Single(Panel.Create().WithX(x)).Prepare(Token);
        Assert.False(prepared.TryLayout(_page, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture,
            TestContext.Current.CancellationToken, out _, out var faults));
        var fault = Assert.Single(faults);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, fault.Code);
        Assert.Equal("x", fault.Channel);
    }

    [Fact]
    public void PngUsesTheSameUtcLayout()
    {
        var x = Axis.Utc().WithUtcTicks([new DateTime64(_january), new DateTime64(_february), new DateTime64(_march)]);
        var figure = Figure.Single(Plots.Points([_january, _march], [0, 1]).WithX(x));
        var token = TestContext.Current.CancellationToken;
        using var direct = new MemoryStream();
        using var reused = new MemoryStream();
        figure.WritePng(direct, 0.5, token);
        figure.Layout(token).WritePng(reused, 0.5, token);
        Assert.Equal(direct.ToArray(), reused.ToArray());
    }

    private static string[] Labels(PlotLayout layout) =>
        [.. layout.Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text)];

    private static PlotLayout Draw(Panel panel, CultureInfo? culture = null) =>
        Figure.Single(panel).Prepare().Layout(_page, Figure.CreateDefaultTextStyle(12), culture ?? CultureInfo.InvariantCulture,
            TestContext.Current.CancellationToken);
}
