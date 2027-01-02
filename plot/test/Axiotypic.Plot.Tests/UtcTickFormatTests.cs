// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Plot.Raster;

namespace Axiotypic.Plot.Tests;

public class UtcTickFormatTests
{
    private static readonly SizeD _size = new(960, 480);
    private static readonly DateTimeOffset _january = At(1, 1);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EachFormatWritesItsPartOfTheInstantInUtc()
    {
        // In UTC this is half past nine on the evening before.
        var instant = new DateTimeOffset(2024, 2, 1, 4, 30, 0, TimeSpan.FromHours(7));
        var axis = Axis.Utc(_january, At(3, 1)).WithUtcTicks([instant]);
        Assert.Equal(["31 Jan 2024 21:30"], Labels(Layout(axis)));
        Assert.Equal(["2024"], Labels(Layout(axis.WithTickFormat(TickFormat.Year))));
        Assert.Equal(["Jan 2024"], Labels(Layout(axis.WithTickFormat(TickFormat.MonthAndYear))));
        Assert.Equal(["31 Jan 2024"], Labels(Layout(axis.WithTickFormat(TickFormat.Date))));
        Assert.Equal(["21:30"], Labels(Layout(axis.WithTickFormat(TickFormat.Time))));
        Assert.Equal(["31 Jan 2024 21:30"], Labels(Layout(axis.WithTickFormat(TickFormat.DateAndTime))));
    }

    [Fact]
    public void AFormatChangesTheLabelsAndNotTheTableTheSummaryOrThePositions()
    {
        DateTimeOffset[] dates = [_january.ToOffset(TimeSpan.FromHours(-5)), At(2, 1), At(3, 1)];
        var layer = Mark.RangeY(dates, [1, 2, 3], [2, 3, 4], caps: false).WithKey("forecast");
        var plain = Axis.Utc().WithUtcTicks(dates);
        var before = Figure.Single(Panel.Create(layer).WithX(plain));
        var after = Figure.Single(Panel.Create(layer).WithX(plain.WithTickFormat(TickFormat.Date)));
        Assert.Equal(before.Prepare(Token).Summary, after.Prepare(Token).Summary);
        Assert.Equal(TableEmitter.Write(before.Prepare(Token)), TableEmitter.Write(after.Prepare(Token)));
        Assert.True(dates[0].EqualsExact(after.Prepare(Token).GetTable("forecast").Values<DateTimeOffset>("position")[0]));

        // Without a format, three firsts of a month show no day.
        Assert.Equal(["Jan 2024", "Feb 2024", "Mar 2024"], Labels(Layout(before)));
        var layout = Layout(after);
        Assert.Equal(["1 Jan 2024", "1 Feb 2024", "1 Mar 2024"], Labels(layout));
        var centers = layout.Labels.Where(label => label.Role == LabelRole.XTick).Select(label => label.Box.X + (label.Box.Width / 2)).ToArray();
        for (var i = 0; i < dates.Length; i++)
        {
            Assert.Equal(layout.Panels[0].X!.ToPosition(dates[i]), centers[i], 1e-9);
        }
    }

    [Fact]
    public void TheLayoutCultureNamesTheMonthsAndNeverChangesTheCoordinates()
    {
        var culture = Culture(format =>
        {
            // .NET takes the second list for a month that has a day beside it.
            format.AbbreviatedMonthNames = ["ene", .. format.AbbreviatedMonthNames[1..]];
            format.AbbreviatedMonthGenitiveNames = ["ene", .. format.AbbreviatedMonthGenitiveNames[1..]];
            format.TimeSeparator = ".";
        });
        culture.NumberFormat.NumberDecimalSeparator = ",";
        var axis = Axis.Utc(_january, At(1, 2)).WithUtcTicks([At(1, 1, 9, 30)]);
        Assert.Equal(["1 ene 2024 09.30"], Labels(Layout(axis.WithTickFormat(TickFormat.DateAndTime), culture)));

        // The labels are digits alone, so every difference between the two pictures would be in the coordinates.
        var year = axis.WithTickFormat(TickFormat.Year);
        Assert.Equal(SvgFile.Write(Layout(year).Picture), SvgFile.Write(Layout(year, culture).Picture));
    }

    [Fact]
    public void ACultureThatWouldMisleadGivesInvariantLabels()
    {
        var alike = Culture(format => format.AbbreviatedMonthNames = [.. Enumerable.Repeat("M", 12), ""]);
        var axis = Axis.Utc(_january, At(3, 1)).WithTickFormat(TickFormat.MonthAndYear);
        Assert.Equal(["Jan 2024", "Feb 2024", "Mar 2024"], Labels(Layout(axis, alike)));

        // If the format itself makes the labels alike, the invariant names are no better.
        var problem = Assert.Single(Faults(axis.WithUtcTicks([_january, At(1, 15)]), alike));
        Assert.Contains("'M 2024'", problem.Message, StringComparison.Ordinal);

        // A Thai calendar would write 2567.
        var thai = new CultureInfo("th-TH");
        thai.DateTimeFormat.Calendar = new ThaiBuddhistCalendar();
        Assert.Equal(["2024"], Labels(Layout(axis.WithUtcTicks([_january]).WithTickFormat(TickFormat.Year), thai)));
    }

    [Fact]
    public void TimesShareThePrecisionThatTheVisibleTicksNeed()
    {
        var noon = At(1, 1, 12);
        var axis = Axis.Utc(noon, noon.AddMinutes(3)).WithTickFormat(TickFormat.Time);
        Assert.Equal(["12:00", "12:01"], Labels(Layout(axis.WithUtcTicks([noon, noon.AddMinutes(1)]))));
        Assert.Equal(["12:00:00", "12:01:30"], Labels(Layout(axis.WithUtcTicks([noon, noon.AddSeconds(90)]))));
        Assert.Equal(["12:00:00.00", "12:01:00.25"], Labels(Layout(axis.WithUtcTicks([noon, noon.AddMilliseconds(60_250)]))));

        // A tick outside the limits does not count.
        Assert.Equal(["12:00"], Labels(Layout(axis.WithUtcTicks([noon, noon.AddHours(1).AddTicks(1)]))));

        // One 100 ns unit on each side of a midnight leaves no other pair of ticks.
        var midnight = Axis.Utc(At(1, 2).AddTicks(-1), At(1, 2).AddTicks(1)).WithTickFormat(TickFormat.Time);
        Assert.Equal(["23:59:59.9999999", "00:00:00.0000000", "00:00:00.0000001"], Labels(Layout(midnight)));
    }

    [Fact]
    public void AutomaticTicksMoveToTheNextChoiceWhenATimeWouldRepeat()
    {
        // Steps of three hours run from 03:00 to 03:00 on the next day. Steps of six hours run from 06:00 to midnight.
        var axis = Axis.Utc(At(1, 1, 2), At(1, 2, 3));
        Assert.Equal(9, Labels(Layout(axis, size: new(1600, 480))).Length);
        Assert.Equal(["06:00", "12:00", "18:00", "00:00"], Labels(Layout(axis.WithTickFormat(TickFormat.Time), size: new(1600, 480))));

        // An evening and the next morning have no time in common.
        var night = Axis.Utc(At(1, 1, 18), At(1, 2, 6)).WithTickFormat(TickFormat.Time);
        Assert.Equal(["18:00", "20:00", "22:00", "00:00", "02:00", "04:00", "06:00"], Labels(Layout(night)));
    }

    [Fact]
    public void AutomaticTicksMoveToPlacesThatTheDateCanName()
    {
        // The finest choice has a tick every 12 hours, and a date cannot tell noon from midnight.
        var days = Axis.Utc(_january, At(1, 4));
        Assert.Contains("2 Jan 2024 12:00", Labels(Layout(days)));
        Assert.Equal(["1 Jan 2024", "2 Jan 2024", "3 Jan 2024", "4 Jan 2024"], Labels(Layout(days.WithTickFormat(TickFormat.Date))));

        // Quarters would read 2024 four times.
        var years = Axis.Utc(_january, _january.AddYears(2));
        Assert.Contains("Apr 2024", Labels(Layout(years)));
        Assert.Equal(["2024", "2025", "2026"], Labels(Layout(years.WithTickFormat(TickFormat.Year))));
    }

    [Fact]
    public void AnAxisWithNoClearChoiceNamesTheRepeatedLabel()
    {
        // Midnight is at both ends, so each step that divides a day repeats it.
        foreach (var end in new[] { At(1, 2), At(1, 5), At(3, 5, 9, 22), _january.AddYears(300) })
        {
            var problem = Assert.Single(Faults(Axis.Utc(_january, end).WithTickFormat(TickFormat.Time)));
            Assert.Equal((PlotDiagnosticCode.InvalidData, "panel-1", "x"), (problem.Code, problem.Panel, problem.Channel));
            Assert.Contains("No automatic ticks", problem.Message, StringComparison.Ordinal);
            Assert.Contains("both read '00:00'", problem.Message, StringComparison.Ordinal);
        }

        // The ends read 03:17 and 09:22. They differ, but would make two months look like six hours.
        var months = Assert.Single(Faults(Axis.Utc(At(1, 1, 3, 17), At(3, 5, 9, 22)).WithTickFormat(TickFormat.Time)));
        Assert.Contains("both read '00:00'", months.Message, StringComparison.Ordinal);

        // There is one first of January here, and one tick cannot show a scale.
        var year = Assert.Single(Faults(Axis.Utc(At(6, 1).AddYears(-1), At(6, 1)).WithTickFormat(TickFormat.Year)));
        Assert.Equal(PlotDiagnosticCode.InvalidData, year.Code);
        Assert.Contains("x axis of panel 'panel-1'", year.Message, StringComparison.Ordinal);
        Assert.Contains("writes more of the date and time", year.Message, StringComparison.Ordinal);

        // The only two ticks are neighbors on each side of a midnight. Their dates differ, but the first would be cut short.
        var edge = Assert.Single(Faults(Axis.Utc(At(1, 2).AddTicks(-1), At(1, 2)).WithTickFormat(TickFormat.Date)));
        Assert.Contains("The tick at 2024-01-01T23:59:59.9999999Z would read '1 Jan 2024'", edge.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARepeatedDateIsNamedBeforeADateThatIsCutShort(bool vertical)
    {
        // Each step has two or more ticks on January 2. The two ends need less room and have different dates, but hide the repeat.
        var axis = Axis.Utc(At(1, 1, 23, 59).AddSeconds(59), At(1, 2, 12)).WithTickFormat(TickFormat.Date);
        var figure = Figure.Single(vertical ? Panel.Create().WithY(axis) : Panel.Create().WithX(axis));
        Assert.False(figure.Prepare(Token).TryLayout(
            _size, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture, Token, out _, out var faults));
        var problem = Assert.Single(faults);
        Assert.Equal((PlotDiagnosticCode.InvalidData, vertical ? "y" : "x"), (problem.Code, problem.Channel));
        Assert.Contains("Two ticks would both read '2 Jan 2024'", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnyAxisWrittenAsTimesIsClearOrNamesTheRepeatedLabel()
    {
        // Try lengths on both sides of a day from starts that fall on no step.
        foreach (var start in new[] { _january, At(1, 1, 0, 1), At(1, 1, 3, 17), At(1, 1, 11, 59), At(1, 1, 12), At(1, 1, 23, 59) })
        {
            foreach (var minutes in new[] { 1, 59, 720, 1439, 1440, 1441, 1500, 2159, 2160, 2161, 2880, 8000, 40_320, 99_999 })
            {
                var figure = Figure.Single(Panel.Create().WithX(Axis.Utc(start, start.AddMinutes(minutes)).WithTickFormat(TickFormat.Time)));
                if (figure.Prepare(Token).TryLayout(_size, Figure.CreateDefaultTextStyle(12), CultureInfo.InvariantCulture, Token, out var layout, out var faults))
                {
                    var labels = Labels(layout);
                    Assert.Equal(labels.Distinct(StringComparer.Ordinal), labels);
                    var places = layout.Labels.Where(label => label.Role == LabelRole.XTick)
                        .Select(label => layout.Panels[0].X!.FromPositionUtc(label.Box.X + (label.Box.Width / 2))).ToArray();
                    Assert.True(places[^1] - places[0] < TimeSpan.FromDays(1), $"{start:O} and {minutes} minutes");
                }
                else
                {
                    Assert.True(minutes >= 1440);
                    Assert.Contains("both read", Assert.Single(faults).Message, StringComparison.Ordinal);
                }
            }
        }
    }

    [Fact]
    public void ChosenTicksAreNeverDroppedAndReportTheLabelTheyShare()
    {
        var axis = Axis.Utc(_january, At(3, 1));
        Check(axis.WithUtcTicks([_january, At(1, 2)]).WithTickFormat(TickFormat.Time), "00:00");
        Check(axis.WithUtcTicks([_january, At(1, 1, 12), At(1, 2)]).WithTickFormat(TickFormat.Time), "00:00");
        Check(axis.WithUtcTicks([At(1, 5), At(1, 5, 6)]).WithTickFormat(TickFormat.Date), "5 Jan 2024");
        Check(axis.WithUtcTicks([_january, At(2, 1)]).WithTickFormat(TickFormat.Year), "2024");

        // Only ticks in view count.
        var hidden = Axis.Utc(_january, At(1, 2)).WithUtcTicks([_january.AddDays(-1), _january, At(1, 1, 12)]).WithTickFormat(TickFormat.Time);
        Assert.Equal(["00:00", "12:00"], Labels(Layout(hidden)));
        Assert.Empty(Labels(Layout(axis.WithUtcTicks<DateTimeOffset>([]).WithTickFormat(TickFormat.Time))));

        static void Check(Axis axis, string label)
        {
            var problem = Assert.Single(Faults(axis));
            Assert.Equal((PlotDiagnosticCode.InvalidData, "x"), (problem.Code, problem.Channel));
            Assert.Contains($"Two chosen ticks both read '{label}' on the x axis", problem.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void PositionsThatCoincideStillReportPrecisionLoss()
    {
        var end = DateTimeOffset.MaxValue;
        var axis = Axis.Utc(DateTimeOffset.MinValue, end).WithUtcTicks([end.AddTicks(-1), end]);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, Assert.Single(Faults(axis.WithTickFormat(TickFormat.Time))).Code);
        Assert.Equal(PlotDiagnosticCode.PrecisionLoss, Assert.Single(Faults(axis.WithTickFormat(TickFormat.Date))).Code);
    }

    [Fact]
    public void LayoutMeasuresTheFormattedLabels()
    {
        // The dates and times need more room than the times alone.
        DateTimeOffset[] ticks = [At(1, 1, 6), At(1, 1, 12), At(1, 1, 18)];
        var axis = Axis.Utc(_january, At(1, 2)).WithUtcTicks(ticks);
        var narrow = new SizeD(200, 200);
        Assert.Equal(["06:00", "12:00", "18:00"], Labels(Layout(axis.WithTickFormat(TickFormat.Time), size: narrow)));
        Assert.Equal(PlotDiagnosticCode.NotEnoughSpace, Assert.Single(Faults(axis.WithTickFormat(TickFormat.DateAndTime), size: narrow)).Code);

        // Automatic ticks get fewer instead.
        var free = Axis.Utc(_january, At(1, 6)).WithTickFormat(TickFormat.Date);
        Assert.Equal(6, Labels(Layout(free)).Length);
        Assert.InRange(Labels(Layout(free, size: narrow)).Length, 2, 5);
    }

    [Fact]
    public void AVerticalAxisFollowsTheFormat()
    {
        var figure = Figure.Single(Panel.Create().WithY(Axis.Utc(_january, At(1, 4)).WithTickFormat(TickFormat.Date)));
        Assert.Equal(["1 Jan 2024", "2 Jan 2024", "3 Jan 2024", "4 Jan 2024"], Labels(Layout(figure), LabelRole.YTick));
    }

    [Fact]
    public void SharedPanelsTakeOneFormatAndRejectAnother()
    {
        var points = Plots.Points([_january, At(2, 1)], [0, 1]);
        var ticks = Axis.Utc().WithUtcTicks([_january, At(2, 1)]);
        var date = Axis.Utc().WithTickFormat(TickFormat.Date);

        // One panel gives the positions and the other gives the format.
        Assert.Equal(["1 Jan 2024", "1 Feb 2024", "1 Jan 2024", "1 Feb 2024"], Labels(Layout(Share(ticks, date))));
        Assert.True(Share(ticks.WithTickFormat(TickFormat.Date), date).TryPrepare(out _, out _));

        Check(Share(date, Axis.Utc().WithTickFormat(TickFormat.DateAndTime)), "the same tick format");
        var literal = Axis.Utc().WithUtcTicks([_january, At(2, 1)], ["start", "end"]);
        Check(Share(literal, date), "not both");
        Check(Share(date, literal), "not both");

        Figure Share(Axis left, Axis right) => Figure.Grid(1, 2, points.WithX(left), points.WithX(right)).WithSharedX();

        static void Check(Figure figure, string requirement)
        {
            Assert.False(figure.TryPrepare(out _, out var faults));
            var problem = Assert.Single(faults);
            Assert.Equal((PlotDiagnosticCode.InvalidData, "x"), (problem.Code, problem.Channel));
            Assert.Contains("'panel-1'", problem.Message, StringComparison.Ordinal);
            Assert.Contains("'panel-2'", problem.Message, StringComparison.Ordinal);
            Assert.Contains(requirement, problem.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void PreparationRejectsLiteralLabelsAndOtherKindsOfAxis()
    {
        foreach (var format in All())
        {
            Check(Axis.Utc().WithUtcTicks([_january], ["start"]).WithTickFormat(format), PlotDiagnosticCode.InvalidData, "literal");
            foreach (var axis in new[] { Axis.Linear(), Axis.Log10(), Axis.SquareRoot(), Axis.Category() })
            {
                Check(axis.WithTickFormat(format), PlotDiagnosticCode.AxisTypeMismatch, "date or time format");
            }
        }

        Check(Axis.Utc().WithTickFormat(TickFormat.Fixed(0)), PlotDiagnosticCode.AxisTypeMismatch, "number format");

        static void Check(Axis axis, PlotDiagnosticCode code, string text)
        {
            Assert.False(Figure.Single(Panel.Create().WithX(axis)).TryPrepare(out _, out var faults));
            var problem = Assert.Single(faults);
            Assert.Equal((code, "panel-1", "x"), (problem.Code, problem.Panel, problem.Channel));
            Assert.Contains(text, problem.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void FormatsDifferAndAxesKeepThem()
    {
        TickFormat[] formats = [TickFormat.Automatic, TickFormat.Fixed(0), TickFormat.Percent(0), .. All()];
        Assert.Equal(formats.Length, formats.Distinct().Count());
        Assert.Equal(TickFormat.Date, TickFormat.Date);

        var axis = Axis.Utc().WithTickFormat(TickFormat.Date);
        Assert.Equal(Axis.Utc(), axis.WithTickFormat(TickFormat.Automatic));
        var expected = Axis.Utc().WithUtcTicks([_january]).WithTickFormat(TickFormat.Date);
        Assert.Equal(expected, axis.WithUtcTicks([_january]));
        Assert.Equal(expected.GetHashCode(), axis.WithUtcTicks([_january]).GetHashCode());
        Assert.NotEqual(expected, axis.WithUtcTicks([_january]).WithTickFormat(TickFormat.Time));
    }

    [Fact]
    public void TheLayoutAndTheFigureGiveTheSamePng()
    {
        var figure = Axiotypic.Plot.FSharp.Tests.Gallery.utc();
        using var direct = new MemoryStream();
        using var saved = new MemoryStream();
        figure.WritePng(direct, 0.5, Token);
        figure.Layout(Token).WritePng(saved, 0.5, Token);
        Assert.Equal(direct.ToArray(), saved.ToArray());
    }

    private static TickFormat[] All() =>
        [TickFormat.Year, TickFormat.MonthAndYear, TickFormat.Date, TickFormat.Time, TickFormat.DateAndTime];

    private static DateTimeOffset At(int month, int day, int hour = 0, int minute = 0) => new(2024, month, day, hour, minute, 0, TimeSpan.Zero);

    private static CultureInfo Culture(Action<DateTimeFormatInfo> change)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        change(culture.DateTimeFormat);
        return culture;
    }

    private static PlotLayout Layout(Axis axis, CultureInfo? culture = null, SizeD? size = null) =>
        Layout(Figure.Single(Panel.Create().WithX(axis)), culture, size);

    private static PlotLayout Layout(Figure figure, CultureInfo? culture = null, SizeD? size = null) =>
        figure.Layout(size ?? _size, Figure.CreateDefaultTextStyle(12), culture ?? CultureInfo.InvariantCulture);

    private static ImmutableArray<PlotDiagnostic> Faults(Axis axis, CultureInfo? culture = null, SizeD? size = null)
    {
        Assert.False(Figure.Single(Panel.Create().WithX(axis)).Prepare().TryLayout(
            size ?? _size, Figure.CreateDefaultTextStyle(12), culture ?? CultureInfo.InvariantCulture, Token, out _, out var faults));
        return faults;
    }

    private static string[] Labels(PlotLayout layout, LabelRole role = LabelRole.XTick) =>
        [.. layout.Labels.Where(label => label.Role == role).Select(label => label.Text)];
}
