// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class UtcAxisTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly TextStyle _style = new(DejaVuSans.Regular, 12);
    private static readonly DateTimeOffset _february = new(2024, 2, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ARuleNamesItsUtcInstantInTheSummary()
    {
        var date = new DateTimeOffset(2025, 1, 1, 1, 0, 0, TimeSpan.FromHours(2));
        var panel = Panel.Create(Mark.RuleY(date)).WithY(Axis.Utc());
        Assert.Contains("horizontal rule at y = 2024-12-31T23:00:00.0000000Z", Figure.Single(panel).Prepare(Token).Summary,
            StringComparison.Ordinal);
    }

    [Fact]
    public void WeeksStartOnMonday()
    {
        // 3 January 2024 was a Wednesday.
        var start = new DateTimeOffset(2024, 1, 3, 0, 0, 0, TimeSpan.Zero);
        var domain = new PreparedDomain(ExactNumber.FromInteger(start.Ticks), ExactNumber.FromInteger(start.AddDays(35).Ticks));

        var weeks = UtcTicks.Choices(domain, 5, CultureInfo.InvariantCulture).First();
        Assert.Equal(["8 Jan 2024", "15 Jan 2024", "22 Jan 2024", "29 Jan 2024", "5 Feb 2024"], weeks.Select(tick => tick.Label));
        Assert.All(weeks.Select((tick, i) => (tick.Fraction, (5 + (7 * i)) / 35.0)), pair => Assert.Equal(pair.Item2, pair.Item1, 1e-15));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CalendarLabelsFollowMonthsAndPositionsFollowElapsedTime(bool reverse)
    {
        var a = _february;
        var b = a.AddMonths(1);
        var c = a.AddMonths(2);
        var same = a.ToOffset(TimeSpan.FromHours(-7));
        var axis = Axis.Utc().WithMargin(0);
        var layout = Draw(Plots.Points([a, same, b, c], [1, 2, 3, 4]).WithX(reverse ? axis.Reverse() : axis));
        var panel = layout.Panels[0];
        var x = panel.X!;
        Assert.Empty(layout.Diagnostics);
        Assert.Equal(["Feb 2024", "Mar 2024", "Apr 2024"], Labels(layout));
        Assert.Equal(x.ToPosition(a), x.ToPosition(same));
        Assert.Equal(reverse ? panel.PlotArea.Right : panel.PlotArea.X, x.ToPosition(a));
        Assert.Equal(reverse ? panel.PlotArea.X : panel.PlotArea.Right, x.ToPosition(c));
        Assert.Equal(29d / 31, (x.ToPosition(b) - x.ToPosition(a)) / (x.ToPosition(c) - x.ToPosition(b)), 1e-12);
        foreach (var date in new[] { a, b, c })
        {
            var roundTrip = x.FromPositionUtc(x.ToPosition(date));
            Assert.Equal(TimeSpan.Zero, roundTrip.Offset);
            Assert.InRange(Math.Abs(roundTrip.Ticks - date.Ticks), 0, 1);
        }
    }

    [Fact]
    public void FixedLimitsAcceptMixedTypesAndAdjacentTicksAcrossNewYear()
    {
        var start = new DateTime64(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var midnight = start.UtcDateTime;
        var left = midnight.AddTicks(-1);
        var right = midnight.AddTicks(1);
        var panel = Plots.Line([left, midnight, right], [1, 2, 3]).WithX(Axis.Utc(left, new DateTimeOffset(right)));
        var layout = Draw(panel);
        var x = layout.Panels[0].X!;
        Assert.Equal(x.ToPosition(midnight), x.ToPosition(start));
        Assert.Equal(new DateTimeOffset(left), x.FromPositionUtc(x.ToPosition(left)));
        Assert.Equal(new DateTimeOffset(right), x.FromPositionUtc(x.ToPosition(right)));
        Assert.Equal(["31 Dec 2024 23:59:59.9999999", "1 Jan 2025 00:00:00.0000000", "1 Jan 2025 00:00:00.0000001"], Labels(layout));
        Assert.Empty(layout.Diagnostics);
    }

    [Fact]
    public void MissingDatesBreakLinesAndTablesKeepTheOriginalOffsets()
    {
        var local = _february.ToOffset(TimeSpan.FromHours(9));
        var dates = Column.FromNullable<DateTimeOffset>([local, null, _february.AddDays(2)]);
        var values = Column.Copy([1, 2, 3]);
        var range = Mark.RangeY(dates, values, values, caps: false).WithKey("range");
        var panel = Panel.Create(Mark.Line(dates, values), range).WithX(Axis.Utc());
        var prepared = Figure.Single(panel).Prepare(Token);
        Assert.Equal([new RowRun(0, 1), new RowRun(2, 1)], prepared.Panels[0].Layers[0].Runs);
        var table = prepared.GetTable("range");
        Assert.Equal([1], table.OmittedRows);
        Assert.Equal([0, 2], table.SourceRows.Select(rows => Assert.Single(rows)));
        Assert.True(local.EqualsExact(table.Values<DateTimeOffset>("position")[0]));
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void WallTimesNeverUseTheMachineTimeZone(DateTimeKind kind)
    {
        var wall = DateTime.SpecifyKind(_february.UtcDateTime, kind);
        Assert.Throws<ArgumentException>(() => Axis.Utc(wall, _february.AddDays(1)));
        var panel = Plots.Points([_february.UtcDateTime, wall], [1, 2]).WithX(Axis.Utc());
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var diagnostics));
        var fault = Assert.Single(diagnostics);
        Assert.Equal(PlotDiagnosticCode.InvalidData, fault.Code);
        Assert.Equal(("panel-1", "layer-1", "x", (int?)1), (fault.Panel, fault.Layer, fault.Channel, fault.Row));
        var x = Draw(Plots.Points([_february], [1]).WithX(Axis.Utc())).Panels[0].X!;
        Assert.Throws<ArgumentException>(() => x.ToPosition(wall));
    }

    [Fact]
    public void EqualPositionsDoNotHideChangesToTheSourceTable()
    {
        var shifted = _february.ToOffset(TimeSpan.FromHours(2));
        var original = Forecast(_february);
        var changed = Forecast(shifted);
        Assert.Equal(original, Forecast(_february));
        Assert.NotEqual(original, changed);
        Assert.Equal(original.Prepare(Token).Summary, changed.Prepare(Token).Summary);
        Assert.True(shifted.EqualsExact(changed.Prepare(Token).GetTable("layer-1").Values<DateTimeOffset>("position")[0]));

        static Figure Forecast(DateTimeOffset value) =>
            Figure.Single(Panel.Create(Mark.RangeY([value], [1], [3], caps: false)).WithX(Axis.Utc()));
    }

    [Fact]
    public void AChangeOfKindCanInvalidateBothAPointAndARule()
    {
        var utc = _february.UtcDateTime;
        var wall = DateTime.SpecifyKind(utc, DateTimeKind.Unspecified);
        Assert.NotEqual(Mark.RuleX(utc), Mark.RuleX(wall));
        Assert.NotEqual(Mark.RuleY(utc), Mark.RuleY(wall));
        var valid = Figure.Single(Plots.Points([utc], [1]).WithX(Axis.Utc()));
        var invalid = Figure.Single(Plots.Points([wall], [1]).WithX(Axis.Utc()));
        Assert.True(valid.TryPrepare(out _, out _));
        Assert.False(invalid.TryPrepare(out _, out _));
        Assert.NotEqual(valid, invalid);
    }

    [Fact]
    public void TypesAndLimitsMustMatchTheAxis()
    {
        Assert.Throws<ArgumentException>(() => Axis.Utc(1, 2));
        Assert.Throws<ArgumentException>(() => Axis.Utc(_february, _february.ToOffset(TimeSpan.FromHours(5))));
        Assert.Throws<ArgumentException>(() => Axis.Utc(_february, _february.AddTicks(-1)));
        var panel = Plots.Line([1, 2], [1, 2]).WithX(Axis.Utc());
        Assert.False(Figure.Single(panel).TryPrepare(out _, out var diagnostics));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(diagnostics).Code);

        var place = Draw(Plots.Line([DateTime64.UnixEpoch, new DateTime64(1L)], [1, 2]).WithX(Axis.Utc().WithMargin(0))).Panels[0];
        Assert.Equal(DateTimeOffset.UnixEpoch.AddMilliseconds(1), place.X!.FromPositionUtc(place.PlotArea.Right));
        Assert.Throws<ArgumentException>(() => place.X.ToPosition(42));
        Assert.Throws<NotSupportedException>(() => place.X.FromPosition<double>(0));
        Assert.Throws<InvalidOperationException>(() => place.Y!.ToPosition(_february));
        Assert.Throws<InvalidOperationException>(() => place.Y!.FromPositionUtc(0));
    }

    [Fact]
    public void SingletonsAndNeighborsFitAtBothEndsOfTheCalendar()
    {
        foreach (var date in new[] { DateTimeOffset.MinValue, DateTimeOffset.MaxValue })
        {
            var other = date.AddTicks(date == DateTimeOffset.MinValue ? 1 : -1);
            var single = Draw(Plots.Points([date], [1]).WithX(Axis.Utc())).Panels[0].X!;
            Assert.Equal(date, single.FromPositionUtc(single.ToPosition(date)));
            var pair = Draw(Plots.Points([date, other], [1, 2]).WithX(Axis.Utc()));
            var x = pair.Panels[0].X!;
            Assert.Empty(pair.Diagnostics);
            Assert.NotEqual(x.ToPosition(date), x.ToPosition(other));
            Assert.Equal(other, x.FromPositionUtc(x.ToPosition(other)));
            Assert.Equal(2, Labels(pair).Distinct(StringComparer.Ordinal).Count());
        }
    }

    [Fact]
    public void LongSpansWarnWhenDistinctInstantsCollapse()
    {
        var dates = new[] { DateTimeOffset.MinValue, DateTimeOffset.MinValue.AddTicks(1), DateTimeOffset.MaxValue };
        var layout = Draw(Plots.Line(dates, [1, 2, 3]).WithX(Axis.Utc()));
        var warning = Assert.Single(layout.Diagnostics);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, warning.Code);
        Assert.Equal("x", warning.Channel);
    }

    [Fact]
    public void InverseRoundsTiesToEvenAndChecksTheCalendar()
    {
        var x = new PlotScale(new(ExactNumber.FromInteger(0), ExactNumber.FromInteger(2)), 0, 4, ScaleKind.Utc);
        Assert.Equal(0, x.FromPositionUtc(1).Ticks);
        Assert.Equal(2, x.FromPositionUtc(3).Ticks);
        var error = Assert.Throws<ArgumentOutOfRangeException>("position", () => x.FromPositionUtc(double.NaN));
        Assert.Equal(double.NaN, Assert.IsType<double>(error.ActualValue));
        Assert.Throws<OverflowException>(() => x.FromPositionUtc(-2));
    }

    [Fact]
    public void BandAndRangeOrderingUseUtcAndBarsStillNeedNumericHeights()
    {
        var first = _february.ToOffset(TimeSpan.FromHours(8));
        var second = _february.AddHours(1).ToOffset(TimeSpan.FromHours(-3));
        var band = Mark.Band([first, second], [1, 2], [3, 4]);
        var range = Mark.RangeX([2], [first], [second], caps: true);
        var layout = Draw(Panel.Create(band, range, Mark.RuleX(_february)).WithX(Axis.Utc().WithMargin(0)));
        Assert.Empty(layout.Diagnostics);
        Assert.Equal("00:00", Labels(layout).First());
        Assert.Equal("01:00", Labels(layout).Last());

        var repeated = Mark.Band([first, _february], [1, 2], [3, 4]);
        var backwards = Mark.RangeX([2], [second], [first], caps: false);
        foreach (var layer in new[] { repeated, backwards })
        {
            var panel = Panel.Create(layer).WithX(Axis.Utc());
            Assert.False(Figure.Single(panel).TryPrepare(out _, out var diagnostics));
            Assert.Equal(PlotDiagnosticCode.InvalidData, Assert.Single(diagnostics).Code);
        }

        var bars = Plots.Bars(["A"], [first]).WithY(Axis.Utc());
        Assert.False(Figure.Single(bars).TryPrepare(out _, out var faults));
        Assert.Equal(PlotDiagnosticCode.AxisTypeMismatch, Assert.Single(faults).Code);
    }

    [Fact]
    public void SharedVerticalAxesCombineInstantsBeforeSingletonPadding()
    {
        var start = Plots.Points([1], [_february]).WithY(Axis.Utc().WithMargin(0));
        var end = Plots.Points([2], [new DateTime64(_february.AddMonths(2))]).WithY(Axis.Utc().WithMargin(0));
        var layout = Figure.Grid(1, 2, start, end).WithSharedY(AxisSharing.Row)
            .Layout(new(900, 360), _style, CultureInfo.InvariantCulture, Token);
        foreach (var panel in layout.Panels)
        {
            Assert.Equal(_february, panel.Y!.FromPositionUtc(panel.PlotArea.Bottom));
            Assert.Equal(_february.AddMonths(2), panel.Y.FromPositionUtc(panel.PlotArea.Y));
        }
    }

    [Fact]
    public void AShortPageReducesTheNumberOfCalendarLabels()
    {
        var panel = Plots.Points([_february, _february.AddMonths(9)], [1, 2]).WithX(Axis.Utc());
        var figure = Figure.Single(panel);
        var wide = Draw(panel);
        var narrow = figure.Layout(new(260, 240), _style, CultureInfo.InvariantCulture, Token);
        Assert.InRange(Labels(narrow).Count(), 2, Labels(wide).Count() - 1);
    }

    [Fact]
    public void CalendarLabelsUseTheRequestedCultureRegardlessOfHostCulture()
    {
        var display = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        var months = display.DateTimeFormat.AbbreviatedMonthNames;
        months[1] = "FEB";
        display.DateTimeFormat.AbbreviatedMonthNames = months;
        var panel = Plots.Points([_february, _february.AddMonths(2)], [1, 2]).WithX(Axis.Utc());
        var previous = CultureInfo.CurrentCulture;
        try
        {
            Assert.Equal(Render("en-US"), Render("fr-FR"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        string Render(string host)
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(host);
            var layout = Draw(panel, display);
            Assert.Contains("FEB 2024", Labels(layout));
            return SvgFile.Write(layout.Picture);
        }
    }

    private static PlotLayout Draw(Panel panel, CultureInfo? culture = null) =>
        Figure.Single(panel).Prepare().Layout(new(960, 480), _style, culture ?? CultureInfo.InvariantCulture, TestContext.Current.CancellationToken);

    private static IEnumerable<string> Labels(PlotLayout layout) =>
        layout.Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Text);
}
