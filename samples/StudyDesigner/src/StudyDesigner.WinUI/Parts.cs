// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Media;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>The pieces that every part of the page uses.</summary>
internal static class Parts
{
    public const double PagePadding = 24;

    public const double Gap = 16;

    /// <summary>A card with a heading.</summary>
    public static BorderElement Section(string heading, params Element[] children) => Card(VStack(12,
        [BodyStrong(heading).HeadingLevel(AutomationHeadingLevel.Level2), .. children])).Padding(Gap);

    /// <summary>Small, quiet text that can take several lines.</summary>
    public static TextBlockElement Note(string text) => Caption(text).TextWrapping().Foreground(Theme.SecondaryText);

    /// <summary>A small disc in the color of a series. The text next to it says what it stands for.</summary>
    /// <remarks>Reactor does not see that an ellipse has a new <c>Fill</c>, but it repeats what <c>Set</c> does.</remarks>
    public static EllipseElement Dot(Rgba32 color) => Ellipse().Set(ellipse => ellipse.Fill = ToBrush(color)).Width(10).Height(10)
        .VAlign(Microsoft.UI.Xaml.VerticalAlignment.Center).AccessibilityView(AccessibilityView.Raw);

    public static SolidColorBrush ToBrush(Rgba32 color) =>
        new(Windows.UI.Color.FromArgb(color.A, color.R, color.G, color.B));

    /// <summary>Puts elements next to each other.</summary>
    public static GridElement SideBySide(double gap, GridSize[] columns, params Element[] items) =>
        Grid(columns, [GridSize.Auto], [.. items.Select((item, i) => item.Grid(row: 0, column: i))]) with
        {
            ColumnSpacing = gap,
        };

    /// <summary>Puts cards in rows with columns of the same width.</summary>
    public static GridElement Columns(int columns, Element[] items)
    {
        var rows = (items.Length + columns - 1) / columns;
        return Grid(Repeat(GridSize.Star(), columns), Repeat(GridSize.Auto, rows),
            [.. items.Select((item, i) => item.Grid(row: i / columns, column: i % columns,
                // A last item that is alone takes the whole row.
                columnSpan: i == items.Length - 1 ? columns - (i % columns) : 1))]) with
        {
            ColumnSpacing = Gap,
            RowSpacing = Gap,
        };
    }

    public static GridSize[] Repeat(GridSize size, int count) => [.. Enumerable.Repeat(size, count)];
}
