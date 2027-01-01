// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic;
using Axiotypic.Plot;

namespace StudyDesigner.Core.Charts;

/// <summary>The marks and axes that the charts share, so that they all look the same.</summary>
internal static class ChartMarks
{
    private const double MarkerSize = 10;

    /// <summary>A solid line. Without a choice, Plot gives each line of a chart its own dashes.</summary>
    public static Layer Curve(IEnumerable<double> x, IEnumerable<double> y, ChartColor color, ChartPalette palette) =>
        Mark.Line(Column.Copy(x.ToArray()), Column.Copy(y.ToArray())).WithColor(palette[color]).WithLineWidth(2)
            .WithDashes(LineDashes.Solid);

    public static Layer Fill(IEnumerable<double> x, IEnumerable<double> y, ChartColor color, double opacity,
        ChartPalette palette) => Mark.Area(x.ToArray(), y.ToArray(), 0).WithColor(palette[color]).WithOpacity(opacity);

    /// <summary>A disc with a ring in the color of the background, so that it stays clear of the lines below it.</summary>
    public static Layer[] Marker(double x, double y, ChartColor color, ChartPalette palette) =>
    [
        Disc(x, y, MarkerSize + 4).WithColor(palette.Background),
        Disc(x, y, MarkerSize).WithColor(palette[color]),
    ];

    /// <summary>A dashed line across the chart, for a value to compare with.</summary>
    public static Layer Across(double y) => Mark.RuleY(y).WithDashes(LineDashes.Dashed).WithLineWidth(1.5);

    /// <summary>A dashed line up the chart, for a limit.</summary>
    public static Layer Limit(double x) => Mark.RuleX(x).WithDashes(LineDashes.Dashed).WithLineWidth(1.5);

    /// <summary>A solid line up the chart, for a value that is not a limit.</summary>
    public static Layer Upright(double x) => Mark.RuleX(x).WithLineWidth(1);

    /// <summary>A solid line from the axis up to a point.</summary>
    public static Layer Stem(double x, double top, ChartPalette palette) =>
        Mark.Line(Column.Copy([x, x]), Column.Copy([0.0, top])).WithColor(palette.QuietText).WithLineWidth(1)
            .WithDashes(LineDashes.Solid);

    /// <summary>Chances from 0% to 100%. The axis goes a little further, so that a line at 100% keeps its full width.</summary>
    public static Axis Chances() => Axis.Linear(new Range<double>(0, 1.02))
        .WithTicks([0, 0.25, 0.5, 0.75, 1]).WithTickFormat(TickFormat.Percent(0)).WithGridLines();

    /// <summary>Densities, which have no numbers because only their shape matters. The top leaves room for a label.</summary>
    public static Axis Densities(double highest) =>
        Axis.Linear(new Range<double>(0, 1.25 * highest)).WithTicks(Array.Empty<double>());

    public static Axis Amounts(double first, double last, string title) =>
        Axis.Linear(new Range<double>(first, last)).WithTitle(title);

    private static Layer Disc(double x, double y, double size) =>
        Mark.Points(Column.Copy([x]), Column.Copy([y])).WithMarker(MarkerShape.Disc).WithMarkerSize(size);
}
