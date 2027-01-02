// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Text;
using Axiotypic.Plot;
using Axiotypic.Typography;

namespace StudyDesigner.Core.Charts;

/// <summary>
/// One chart of the page. The app shows the title, the subtitle and the legend as its own text, and draws the rest at the size
/// that it has.
/// </summary>
public sealed class StudyChart
{
    private readonly Func<ChartPalette, Panel> _draw;

    internal StudyChart(string key, string title, string subtitle, Func<ChartPalette, Panel> draw)
    {
        (Key, Title, Subtitle, _draw) = (key, title, subtitle, draw);
    }

    /// <summary>A name that stays the same when the inputs change.</summary>
    public string Key { get; }

    /// <summary>What the chart shows.</summary>
    public string Title { get; }

    /// <summary>What to read from it, with the numbers.</summary>
    public string Subtitle { get; }

    /// <summary>What the colors stand for.</summary>
    public ImmutableArray<ChartLegendEntry> Legend { get; init; } = [];

    /// <summary>The whole message in words, for a person who does not see the chart.</summary>
    public string Description => Labels.IsEmpty
        ? Subtitle
        : $"{Subtitle} Labels in the chart: {string.Join("; ", Labels.Select(label => label.Text))}.";

    internal ImmutableArray<ChartLabel> Labels { get; init; } = [];

    /// <summary>The points of the data that have a marker. Labels stay off them.</summary>
    internal ImmutableArray<(double X, double Y)> Markers { get; init; } = [];

    /// <summary>Draws the chart, without its title and legend.</summary>
    /// <param name="size">The size of the page.</param>
    /// <param name="palette">The colors.</param>
    /// <param name="text">The font and its size.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    public Picture Draw(SizeD size, ChartPalette palette, TextStyle text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(text);
        var layout = Figure.Single(_draw(palette)).WithTheme(palette.Theme).WithDescription(Description).Prepare(cancellationToken)
            .Layout(size, text, StudyText.Culture, cancellationToken);
        var panel = layout.Panels[0];
        var lines = Labels.Select(label => TextLayout.SingleLine(label.Text, text, cancellationToken)).ToArray();
        var places = ChartLabelPlacer.Place(
            Labels.Zip(lines, (label, line) =>
                (label.Anchor(panel), new SizeD(line.Advance, line.Ascent + line.Descent), label.Places, label.Gap)),
            new(0, 0, size.Width, panel.PlotArea.Bottom),
            Markers.Select(marker =>
            {
                var center = ChartLabel.At(marker.X, marker.Y)(panel);
                return new RectD(center.X - 6, center.Y - 6, 12, 12);
            }));

        var picture = new PictureBuilder(size);
        picture.DrawPicture(layout.Picture, Affine2D.Identity);
        for (var i = 0; i < lines.Length; i++)
        {
            if (Labels[i].IsOpaque)
            {
                picture.FillRectangle(places[i], palette.Background);
            }

            picture.DrawText(lines[i], new(places[i].X, places[i].Y + lines[i].Ascent),
                Labels[i].IsQuiet ? palette.QuietText : palette.Text);
        }

        return picture.Build();
    }
}
