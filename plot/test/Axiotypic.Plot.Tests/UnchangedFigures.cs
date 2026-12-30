// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.Tests;

/// <summary>Figures whose SVG bytes are known from the version before automatic limits had a margin.</summary>
/// <remarks>
/// The figures use only calls that the older version has, so it can draw them too. They have no points, no rules and no two bins
/// side by side, because the style of those can change for other reasons.
/// </remarks>
internal static class UnchangedFigures
{
    private static readonly DateTimeOffset _february = new(2024, 2, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Lists figures whose limits come from the data.</summary>
    /// <param name="axis">Changes each axis that takes its limits from the data.</param>
    public static IEnumerable<(string Name, Figure Figure)> Automatic(Func<Axis, Axis> axis)
    {
        var linear = axis(Axis.Linear());
        yield return Single("line", Plots.Line([0.1, 0.25, 0.9], [2.5, -1.5, 3.25]).WithX(linear).WithY(linear));
        yield return Single(
            "reversed and titled",
            Plots.Line([1, 2, 3], [2, 5, 3]).WithX(axis(Axis.Linear().WithTitle("Dose").Reverse())).WithY(axis(Axis.Linear().WithTitle("Response"))));
        yield return Single(
            "neighboring integers", Plots.Line([1L << 53, (1L << 53) + 1], [1.0000000000000000000000000001m, 2m]).WithX(linear).WithY(linear));
        yield return Single("bars", Plots.Bars(["A", "B"], [3, 5]).WithY(linear));
        yield return Single("bars of both signs", Plots.Bars(["A", "B"], [-3, 5]).WithY(linear));
        // Keep the old description, including its plural, to compare the drawing with the original SVG bytes.
        var histogram = Panel.Create(Mark.Histogram<double>([0.5, 1.5, 1.6, 3.2], Bins.Edges<double>([0, 4]), HistogramScale.Density))
            .WithX(linear).WithY(linear);
        yield return ("histogram", Figure.Single(histogram).WithDescription("X from 0 to 4. Y from 0 to 0.25. layer-1 (Rectangles), 1 rows."));
        yield return Single("area", Plots.Area([0, 1, 2], [3, 8, 5], 2).WithX(linear).WithY(linear));
        yield return Single(
            "band", Panel.Create(Mark.Band([0, 1, 2], [1.0, 2.0, 1.5], [3.0, 4.5, 4.0])).WithX(linear).WithY(linear));
        yield return Single(
            "dates",
            Plots.Line([_february, _february.AddDays(20), _february.AddMonths(2)], [1, 4, 2]).WithX(axis(Axis.Utc())).WithY(linear));
        yield return Single(
            "logarithms and roots",
            Plots.Line([1, 10, 1000], [0.0, 2.5, 9.0]).WithX(axis(Axis.Log10())).WithY(axis(Axis.SquareRoot())));
        yield return Single("one value", Plots.Line([5, 5], [2.0, 2.0]).WithX(linear).WithY(linear));
        var first = Plots.Line([0, 2], [2, 3]).WithX(linear).WithY(linear);
        var second = Plots.Line([1, 4], [30, 10]).WithX(linear).WithY(linear);
        yield return ("shared", Figure.Grid(1, 2, first, second).WithSharedX());
    }

    /// <summary>Lists figures whose axes all have fixed limits.</summary>
    public static IEnumerable<(string Name, Figure Figure)> Fixed()
    {
        yield return Single(
            "line", Plots.Line([0, 5, 12], [2.5, -1.5, 3.25]).WithX(Axis.Linear(new Range<int>(0, 10))).WithY(Axis.Linear(new Range<double>(-2, 4))));
        yield return Single(
            "logarithms and roots",
            Plots.Line([1, 10, 1000], [0.0, 2.5, 9.0]).WithX(Axis.Log10(new Range<int>(1, 1000)).Reverse()).WithY(Axis.SquareRoot(new Range<int>(0, 9))));
        yield return Single(
            "dates",
            Plots.Line([_february, _february.AddMonths(2)], [1, 4]).WithX(Axis.Utc(_february, _february.AddMonths(2))).WithY(Axis.Linear(new Range<int>(1, 4))));
        var x = Axis.Linear(new Range<int>(0, 4));
        yield return (
            "shared",
            Figure.Grid(
                1, 2, Plots.Line([0, 2], [2, 3]).WithX(x).WithY(x), Plots.Line([1, 4], [3, 1]).WithY(x)).WithSharedX());
    }

    private static (string Name, Figure Figure) Single(string name, Panel panel) => (name, Figure.Single(panel));
}
