// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Drawing;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Media;
using Windows.Globalization.NumberFormatting;
using static Microsoft.UI.Reactor.Factories;

namespace StudyDesigner.WinUI;

/// <summary>The pieces that every part of the page uses.</summary>
internal static class Parts
{
    public const double PagePadding = 24;

    public const double Gap = 16;

    /// <summary>The width of the form next to the results.</summary>
    public const double InputsWidth = 340;

    /// <summary>The width of a window with space for the form next to the results.</summary>
    public const double WideWindow = 1000;

    /// <summary>Shows a number with the decimals that it has. The texts of the app are in US English, so its numbers are too.</summary>
    public static DecimalFormatter WholeNumber { get; } = new(new[] { "en-US" }, "US") { FractionDigits = 0, IsGrouped = false };

    /// <summary>Shows a number with two decimals or more.</summary>
    public static DecimalFormatter TwoDecimals { get; } = new(new[] { "en-US" }, "US") { FractionDigits = 2, IsGrouped = false };

    /// <summary>The title of a page, with the buttons that every page has.</summary>
    /// <param name="title">The title.</param>
    /// <param name="subtitle">The question that the page answers.</param>
    /// <param name="report">Writes the report as Markdown and HTML, or null if there are no results.</param>
    /// <param name="showCode">Shows the program, or null if there is none.</param>
    public static GridElement Header(string title, string subtitle, Func<(string Text, string Html)>? report, Action? showCode) =>
        SideBySide(Gap, [GridSize.Star(), GridSize.Auto],
            VStack(4,
                Title(title).HeadingLevel(AutomationHeadingLevel.Level1),
                TextBlock(subtitle).TextWrapping().Foreground(Theme.SecondaryText)),
            HStack(8,
                Component<CopyButton, CopyButtonProps>(new("Copy report", report)),
                Button("Show code", showCode).IsEnabled(showCode is not null))
                .VAlign(Microsoft.UI.Xaml.VerticalAlignment.Center));

    /// <summary>A card with one number.</summary>
    /// <param name="label">What the number is.</param>
    /// <param name="value">The number.</param>
    /// <param name="caption">What to know about it.</param>
    /// <param name="color">The color that stands for it in a picture, or null.</param>
    public static BorderElement Tile(string label, string value, string caption, Rgba32? color) => Card(VStack(4,
            HStack(8, color is { } dot ? Dot(dot) : Empty(), TextBlock(label).TextWrapping()),
            Title(value),
            Note(caption)))
        .Padding(Gap);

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

    /// <summary>
    /// Puts elements next to each other, or below each other if there is no space. Both are one grid, so that the elements keep
    /// what a person did in them when the window changes.
    /// </summary>
    public static GridElement Split(bool hasSpace, GridSize[] columns, params Element[] items) =>
        hasSpace ? SideBySide(Gap, columns, items) : Columns(1, items);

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
