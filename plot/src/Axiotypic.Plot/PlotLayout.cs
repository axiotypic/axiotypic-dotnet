// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Content;
using Axiotypic.Drawing;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>A figure at one size, ready to write. Make one with <see cref="Figure.Layout()"/> or a prepared figure.</summary>
/// <remarks>
/// It never changes, and threads can share one. Another size needs another layout, because the size decides the ticks and the
/// margins. A viewer that only enlarges the picture does not.
/// </remarks>
public sealed class PlotLayout : IContentSource
{
    // The key of the panel and of the layer, for each layer of the figure. Each name of a part comes from such a pair.
    private readonly ImmutableArray<(string PanelKey, string Key)> _layers;
    private readonly string? _title;
    private readonly string _description;

    internal PlotLayout(
        Picture picture,
        ImmutableArray<PanelLayout> panels,
        ImmutableArray<PlacedLabel> labels,
        ImmutableArray<PlotDiagnostic> diagnostics,
        PreparedFigure figure)
    {
        Picture = picture;
        Panels = panels;
        Labels = labels;
        Diagnostics = diagnostics;
        _layers = [.. figure.Panels.SelectMany(panel => panel.Layers.Select(layer => (panel.Key, layer.Key)))];
        _title = figure.Title;
        _description = figure.Description ?? figure.Summary;
    }

    /// <summary>Gets the drawing. It includes the labels as outlines.</summary>
    /// <remarks>
    /// <para>
    /// The drawing has named parts, which a <see cref="PictureSink"/> or a writer can find. The name of a panel is its key, such
    /// as <c>panel-1</c>. The name of a layer is the key of its panel, a slash and its own key, such as <c>panel-1/fit</c>. Each
    /// layer has a part inside that of its panel, even if it shows nothing.
    /// </para>
    /// <para>
    /// Points, bars, bins and rectangles have item numbers. The number is the zero-based row in the caller's data. A category
    /// that Plot counted, or a bin, has its place in the layer's table instead. A row that shows nothing, such as a bar of no
    /// height, has no shape, and the other rows keep their numbers. The pattern on a bar has the number of the bar.
    /// Other marks have no numbers.
    /// </para>
    /// </remarks>
    public Picture Picture { get; }

    /// <summary>Gets where each panel of the figure is on the page, in the order of <see cref="Figure.Panels"/>.</summary>
    /// <remarks>It is empty for a surface. A place on a surface does not belong to a single pair of inputs.</remarks>
    public ImmutableArray<PanelLayout> Panels { get; }

    /// <summary>Gets the problems that did not stop the layout.</summary>
    public ImmutableArray<PlotDiagnostic> Diagnostics { get; }

    /// <summary>Gets the room that the layout keeps for each text.</summary>
    internal ImmutableArray<PlacedLabel> Labels { get; }

    /// <summary>Writes the drawing as SVG with outlined labels and leaves the stream open.</summary>
    /// <remarks>
    /// The title defaults to "Plot" and the description to <see cref="PreparedFigure.Summary"/>.
    /// Characters that XML cannot represent in the title or summary become U+FFFD.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    public void WriteSvg(Stream stream)
    {
        WriteSvg(stream, "");
    }

    /// <summary>Writes the drawing as SVG that can share an HTML page with other inline SVG. Leaves the stream open.</summary>
    /// <remarks>
    /// Give each figure in the page a different prefix. The rest of the file is the same as from
    /// <see cref="WriteSvg(Stream)"/>.
    /// </remarks>
    /// <param name="stream">Where to write the SVG, in UTF-8.</param>
    /// <param name="idPrefix">
    /// The text that starts each identifier in the file, such as <c>dose-</c>. An empty prefix counts as none. See
    /// <see cref="SvgOptions.IdPrefix"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">The stream or prefix is null.</exception>
    /// <exception cref="ArgumentException">
    /// The prefix does not start with an ASCII letter, or holds anything other than ASCII letters, digits, hyphens and
    /// underscores.
    /// </exception>
    public void WriteSvg(Stream stream, string idPrefix)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(idPrefix);
        SvgText.CheckIdPrefix(idPrefix, nameof(idPrefix));
        SvgWriter.Write(Picture, stream, DescribeSvg(idPrefix));
    }

    /// <summary>Describes the layout as an image with the title and the description of its figure.</summary>
    /// <remarks>The image keeps the size, style and culture of this layout. To give a page the tables too, write the figure.</remarks>
    /// <param name="options">The culture and the limits. An image needs neither.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return RichContent.Create(FigureContent.Image(_title, _description, WriteSvg, RichContent.Empty));
    }

    /// <summary>Writes the title and the description of the figure as text.</summary>
    public override string ToString() => FigureContent.Text(_title, _description);

    /// <summary>Gives each SVG file of this layout the same title and description.</summary>
    internal SvgOptions DescribeSvg(string idPrefix) => new()
    {
        Title = string.IsNullOrWhiteSpace(_title) ? "Plot" : SvgText.ToXml(_title),
        Description = SvgText.ToXml(_description),
        IdPrefix = idPrefix,
    };

    /// <summary>Finds the parts of the drawing that hold the layers with some keys, in every panel. Gives each part once.</summary>
    /// <param name="keys">The keys of the layers.</param>
    /// <param name="parameterName">The caller's name for the list.</param>
    /// <param name="cancellationToken">Stops reading the list.</param>
    /// <exception cref="ArgumentException">No panel has a layer with one of the keys.</exception>
    internal HashSet<string> FindParts(IEnumerable<string> keys, string parameterName, CancellationToken cancellationToken)
    {
        var wanted = ReadOnce(keys, cancellationToken);
        var found = _layers.Where(layer => wanted.Contains(layer.Key)).ToArray();
        wanted.ExceptWith(found.Select(layer => layer.Key));
        return wanted.Count == 0
            ? NameParts(found)
            : throw new ArgumentException(
                $"The figure has no layer with the key '{MessageText.Describe(wanted.First())}'.", parameterName);
    }

    /// <summary>Finds the parts of the drawing that hold some layers of chosen panels. Gives each part once.</summary>
    /// <param name="layers">The key of the panel and the key of the layer, for each layer.</param>
    /// <param name="parameterName">The caller's name for the list.</param>
    /// <param name="cancellationToken">Stops reading the list.</param>
    /// <exception cref="ArgumentException">The figure has no such panel, or the panel has no such layer.</exception>
    internal HashSet<string> FindParts(
        IEnumerable<(string PanelKey, string Key)> layers, string parameterName, CancellationToken cancellationToken)
    {
        var wanted = ReadOnce(layers, cancellationToken);
        var found = _layers.Where(wanted.Contains).ToArray();
        wanted.ExceptWith(found);
        if (wanted.Count == 0)
        {
            return NameParts(found);
        }

        var (panelKey, key) = wanted.First();
        throw new ArgumentException(
            $"No panel with the key '{MessageText.Describe(panelKey)}' has a layer with the key '{MessageText.Describe(key)}'.",
            parameterName);
    }

    // The caller can build the list as it is read, so check for cancellation before the first item and after each one.
    private static HashSet<T> ReadOnce<T>(IEnumerable<T> items, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var read = new HashSet<T>();
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = read.Add(item);
        }

        return read;
    }

    private static HashSet<string> NameParts((string PanelKey, string Key)[] layers) =>
        [.. layers.Select(layer => PanelPainter.NamePart(layer.PanelKey, layer.Key))];
}

/// <summary>What a text on the page is for.</summary>
internal enum LabelRole
{
    FigureTitle,
    XTitle,
    YTitle,
    XTick,
    YTick,
    ZTitle,
    ZTick,
    Legend,

    /// <summary>A label of a text layer. The caller placed it, so it can overlap another text.</summary>
    Text,

    /// <summary>The level of a contour, in a gap of its line.</summary>
    Level,

    /// <summary>A number beside a tick of a color bar.</summary>
    ColorTick,

    /// <summary>The title of a color bar, which reads upward.</summary>
    ColorTitle,

    /// <summary>The text beside the sample of a point whose color value is missing.</summary>
    ColorMissing,
}

/// <summary>The room for one text.</summary>
/// <param name="Role">What the text is for.</param>
/// <param name="Text">The text.</param>
/// <param name="Baseline">Where the baseline starts.</param>
/// <param name="Box">The rectangle that the line fills. No two boxes overlap, except those of text layers.</param>
internal sealed record PlacedLabel(LabelRole Role, string Text, PointD Baseline, RectD Box)
{
    /// <summary>Gets whether the text reads upward, as the title of a vertical axis does.</summary>
    public bool IsTurned { get; init; }

    /// <summary>Gets the row in the source, for a label of a text layer.</summary>
    public int? Row { get; init; }
}
