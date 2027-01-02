// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml;
using Axiotypic.Content;
using Axiotypic.Drawing;
using Axiotypic.Numerics;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot;

/// <summary>One or more panels with an optional page title, ready to prepare and draw.</summary>
/// <remarks>
/// A figure never changes, and threads can share one. A new figure shares the data it keeps from the original. Two
/// figures are equal when they have equal panels in the same cells or equal surfaces, and the same grid shape, sharing, title,
/// description, theme, background, and choice and placement of legends. Comparing them can read every value.
/// </remarks>
public sealed class Figure : IContentSource
{
    private Figure(ImmutableArray<Panel> panels, GridShape shape, string? title = null, string? description = null, FigureStyle style = default,
        SurfacePanel? surface = null)
    {
        Panels = panels;
        Shape = shape;
        Title = title;
        Description = description;
        Style = style;
        Surface = surface;
    }

    /// <summary>Gets the occupied panels from left to right, then top to bottom, skipping blank cells.</summary>
    /// <remarks>It is empty for a figure that holds a <see cref="Surface"/>.</remarks>
    public ImmutableArray<Panel> Panels { get; }

    /// <summary>Gets the keys in panel order. Cell numbers start at one and include blanks, so the second cell is <c>panel-2</c>.</summary>
    public ImmutableArray<string> PanelKeys => Shape.Keys;

    /// <summary>Gets the surface that the figure draws, or null for a figure with panels.</summary>
    public SurfacePanel? Surface { get; }

    /// <summary>Gets the number of rows, including empty ones.</summary>
    public int Rows => Shape.Rows;

    /// <summary>Gets the number of columns, including empty ones.</summary>
    public int Columns => Shape.Columns;

    /// <summary>Gets the title that <see cref="WithTitle"/> set, or null when there is none.</summary>
    public string? Title { get; }

    /// <summary>Gets the description that <see cref="WithDescription"/> set, or null when there is none.</summary>
    /// <remarks>A figure without a description uses <see cref="PreparedFigure.Summary"/> for a screen reader.</remarks>
    public string? Description { get; }

    /// <summary>Gets the theme. The default is <see cref="PlotTheme.Light"/>.</summary>
    public PlotTheme Theme => Style.Theme;

    /// <summary>Gets which panels share a horizontal axis. The default is <see cref="AxisSharing.Independent"/>.</summary>
    /// <remarks>
    /// A figure with a surface or a grid of one cell has nothing to share. <see cref="WithSharedX"/> then returns the same figure, and
    /// this stays <see cref="AxisSharing.Independent"/>. The same is true of the other kinds of sharing.
    /// </remarks>
    public AxisSharing SharedX => Shape.Sharing.X;

    /// <summary>Gets which panels share a vertical axis. The default is <see cref="AxisSharing.Independent"/>.</summary>
    /// <remarks>A figure with a surface or a grid of one cell is always independent. See <see cref="SharedX"/>.</remarks>
    public AxisSharing SharedY => Shape.Sharing.Y;

    /// <summary>Gets whether the grid has one legend for all panels. See <see cref="WithSharedLegend"/>.</summary>
    /// <remarks>
    /// It is false for a figure with a surface or a grid of one cell. It can be true while <see cref="WithLegend"/> hides the legend.
    /// </remarks>
    public bool HasSharedLegend => Shape.Sharing.Legend;

    /// <summary>Gets whether the grid has one color scale for all panels. See <see cref="WithSharedColorScale"/>.</summary>
    /// <remarks>It is false for a figure with a surface or a grid of one cell.</remarks>
    public bool HasSharedColorScale => Shape.Sharing.Colors;

    internal GridShape Shape { get; }

    internal FigureStyle Style { get; }

    /// <summary>Makes a figure with one panel.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="panel"/> is null.</exception>
    public static Figure Single(Panel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        return new([panel], GridShape.Single);
    }

    /// <summary>Makes a figure that draws one surface.</summary>
    /// <remarks>
    /// A surface cannot share a figure with panels. It has no layers and no legend, and no axes to share with another panel. Its
    /// table has the key <c>surface</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="panel"/> is null.</exception>
    public static Figure Single(SurfacePanel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        return new([], GridShape.Empty, surface: panel);
    }

    /// <summary>Arranges panels in equal cells with eight logical units between adjacent cells.</summary>
    /// <param name="rows">The number of rows, at least one.</param>
    /// <param name="columns">The number of columns, at least one.</param>
    /// <param name="cells">Panels in row order. A null leaves a blank. Unspecified trailing cells are also blank.</param>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is less than one.</exception>
    /// <exception cref="ArgumentException">There are too many cells or no occupied panel.</exception>
    public static Figure Grid(int rows, int columns, params ReadOnlySpan<Panel?> cells)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        if (cells.Length > (long)rows * columns)
        {
            throw new ArgumentException("The grid has fewer cells than the list supplied.", nameof(cells));
        }

        var panels = ImmutableArray.CreateBuilder<Panel>();
        var occupied = ImmutableArray.CreateBuilder<int>();
        for (var i = 0; i < cells.Length; i++)
        {
            if (cells[i] is { } panel)
            {
                panels.Add(panel);
                occupied.Add(i);
            }
        }

        if (panels.Count == 0)
        {
            throw new ArgumentException("Supply at least one panel.", nameof(cells));
        }

        return rows == 1 && columns == 1
            ? Single(panels[0])
            : new(panels.DrainToImmutable(), new(rows, columns, occupied.DrainToImmutable()));
    }

    /// <summary>Shares horizontal limits, ticks and margins across the specified panels. The default grid has independent axes.</summary>
    /// <remarks>Use matching scale kinds, directions and category orders. A fixed range applies to the group. All fixed ranges must agree.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The sharing scope is unknown.</exception>
    public Figure WithSharedX(AxisSharing sharing = AxisSharing.Grid) =>
        Enum.IsDefined(sharing) ? WithSharing(Shape.Sharing with { X = sharing }) : throw new ArgumentOutOfRangeException(nameof(sharing));

    /// <summary>Shares vertical limits, ticks and margins across the specified panels. The default grid has independent axes.</summary>
    /// <remarks>Use matching scale kinds, directions and category orders. A fixed range applies to the group. All fixed ranges must agree.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The sharing scope is unknown.</exception>
    public Figure WithSharedY(AxisSharing sharing = AxisSharing.Grid) =>
        Enum.IsDefined(sharing) ? WithSharing(Shape.Sharing with { Y = sharing }) : throw new ArgumentOutOfRangeException(nameof(sharing));

    /// <summary>Uses one legend for the grid, or restores per-panel legends when <paramref name="shared"/> is false.</summary>
    /// <remarks>
    /// Text layers never appear in a legend. Other titled layers identify a series by explicit key, or by title if they have no key
    /// of their own. Layers of the same series must have the same title and style. A choice of marker, dashes or pattern must agree
    /// only between layers that can use it.
    /// </remarks>
    public Figure WithSharedLegend(bool shared = true) => WithSharing(Shape.Sharing with { Legend = shared });

    /// <summary>
    /// Uses one color scale and one color bar for the whole grid, or restores one for each panel when <paramref name="shared"/> is
    /// false.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The scale covers the numbers of all panels, so the same number has the same color in each of them. The bar is on the right of the
    /// grid. Panels without color values can set the scale too.
    /// </para>
    /// <para>
    /// Panels that set a <see cref="ColorScale"/> must agree on its middle value, and on any fixed limits, title or label for missing
    /// values that they set. A scale from low to high does not agree with one around a middle value. A panel that sets no scale
    /// uses that of the others.
    /// </para>
    /// </remarks>
    /// <param name="shared">Whether the panels share the scale.</param>
    public Figure WithSharedColorScale(bool shared = true) => WithSharing(Shape.Sharing with { Colors = shared });

    private Figure WithSharing(GridSharing sharing) =>
        Shape == GridShape.Single || Surface is not null || Shape.Sharing == sharing
            ? this
            : new(Panels, new(Rows, Columns, Shape.Cells, sharing), Title, Description, Style);

    /// <summary>Returns a figure with this title and the same panels.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public Figure WithTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return new(Panels, Shape, title, Description, Style, Surface);
    }

    /// <summary>Returns a figure with a description for a screen reader. By default it uses the summary of the data.</summary>
    /// <exception cref="ArgumentException">The description is blank or contains characters XML cannot represent.</exception>
    public Figure WithDescription(string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        try
        {
            XmlConvert.VerifyXmlChars(description);
        }
        catch (XmlException error)
        {
            throw new ArgumentException("Use only characters that XML can represent.", nameof(description), error);
        }

        return new(Panels, Shape, Title, description, Style, Surface);
    }

    /// <summary>Returns the same figure in the light or dark theme.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The theme is unknown.</exception>
    public Figure WithTheme(PlotTheme theme)
    {
        return Enum.IsDefined(theme)
            ? WithStyle(Style with { Theme = theme })
            : throw new ArgumentOutOfRangeException(nameof(theme));
    }

    /// <summary>Returns the same figure on a page of this color, for example to match the app around it.</summary>
    /// <remarks>
    /// <para>
    /// The theme still chooses the color of the text, the axes and each series, so choose the theme that is easy to read on this
    /// color. The calls can come in either order.
    /// </para>
    /// <para>
    /// The outlines of markers and the lines between the bins of a histogram take the color of the page. On a transparent or
    /// translucent page they show it over the background of the theme. If you know the color behind the figure, name that color
    /// instead, so that the outlines match it.
    /// </para>
    /// </remarks>
    /// <param name="color">
    /// An sRGB color with straight alpha. <see cref="Colors.Transparent"/> leaves the page unpainted, in SVG and in a bitmap. By
    /// default the theme chooses an opaque color.
    /// </param>
    public Figure WithBackground(Rgba32 color) => WithStyle(Style with { Background = (color.R, color.G, color.B, color.A) });

    /// <summary>Hides every legend and keeps the titles of the layers, or shows the legends again when <paramref name="show"/> is true.</summary>
    /// <remarks>
    /// <para>
    /// A figure has legends by default. Without them the plot areas take their room. The titles stay in the summary and the
    /// tables, and the same layers form a series as before. Use this when the app draws a legend of its own. A color bar stays,
    /// because it is the scale of its colors and not a legend.
    /// </para>
    /// <para>
    /// After <see cref="WithSharedLegend"/>, the layers of a series still have one style in every panel. The layout still reports
    /// <see cref="PlotDiagnosticCode.IndistinctSeries"/>, because another legend has the same problem.
    /// </para>
    /// </remarks>
    /// <param name="show">Whether to draw the legends.</param>
    public Figure WithLegend(bool show = true) => WithStyle(Style with { HidesLegend = !show });

    /// <summary>Returns the same figure with its legends below the plot areas, which is the default, or to the right of them.</summary>
    /// <remarks>
    /// <para>
    /// Each panel has a legend of its own on that side of its plot area. After <see cref="WithSharedLegend"/>, the one legend is on
    /// that side of the grid.
    /// </para>
    /// <para>
    /// A legend below the plot has as many columns as fit. A legend on the right has as few as fit the height of the page. An entry
    /// breaks at spaces, into up to three lines, if it does not fit or if the legend would otherwise take more than half of the page
    /// from the plot.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The placement is unknown.</exception>
    public Figure WithLegendPlacement(LegendPlacement placement)
    {
        return Enum.IsDefined(placement)
            ? WithStyle(Style with { LegendPlacement = placement })
            : throw new ArgumentOutOfRangeException(nameof(placement));
    }

    private Figure WithStyle(FigureStyle style) => new(Panels, Shape, Title, Description, style, Surface);

    /// <summary>Replaces the one layer in the figure with the given key. If several panels have the key, supply the panel key too.</summary>
    /// <remarks>It keeps the title, the axes and the other layers. See <see cref="Panel.ReplaceLayer"/>.</remarks>
    /// <inheritdoc cref="Panel.ReplaceLayer"/>
    public Figure ReplaceLayer(string key, Layer layer)
    {
        if (Panels.Length == 1)
        {
            return ReplaceLayer(PanelKeys[0], key, layer);
        }

        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(layer);
        var index = -1;
        for (var i = 0; i < Panels.Length; i++)
        {
            if (Panels[i].Layers.Any(item => item.Key == key))
            {
                index = index < 0 ? i : throw GridShape.Ambiguous(key);
            }
        }

        return index < 0
            ? throw new ArgumentException($"The figure has no layer with the key '{MessageText.Describe(key)}'.", nameof(key))
            : ReplaceLayer(PanelKeys[index], key, layer);
    }

    /// <summary>Replaces a layer in just the named panel. Other panels can use the same layer key.</summary>
    /// <exception cref="ArgumentException">A key is unknown or the new layer duplicates another key in the panel.</exception>
    public Figure ReplaceLayer(string panelKey, string key, Layer layer)
    {
        var index = Shape.IndexOf(panelKey);
        return new(Panels.SetItem(index, Panels[index].ReplaceLayer(key, layer)), Shape, Title, Description, Style);
    }

    /// <summary>Checks the figure and works out its limits and tables. It chooses no size and draws nothing.</summary>
    /// <remarks>
    /// <para>
    /// A continuous axis infers its limits from the range of the data and the margin (see <see cref="Axis.WithMargin"/>).
    /// With no values it has no inferred limits. With one distinct value, the limits depend on the scale. A linear axis adds
    /// one step on each side, 1 for zero and for integer types, and a tenth of the magnitude for other types. A logarithmic
    /// axis adds a decade on each side. A square-root axis runs from zero to four times the value, or to one for zero.
    /// A UTC axis adds one second on each side within the supported dates.
    /// </para>
    /// <para>
    /// A point, line, bar or rectangle skips a row with a missing coordinate. Such a row does not count for the limits and
    /// breaks a line. Counts, histograms, empirical distributions, box plots, violin plots and Q–Q plots reject missing values
    /// unless you request <see cref="MissingValues.Omit"/>.
    /// Numeric axes compare values exactly, even when the layers have different number types.
    /// </para>
    /// </remarks>
    /// <exception cref="PlotException">The figure has a problem. See <see cref="PlotException.Diagnostics"/> for the full list.</exception>
    public PreparedFigure Prepare()
    {
        return Prepare(CancellationToken.None);
    }

    /// <summary>Checks the figure as <see cref="Prepare()"/> does, with cancellation.</summary>
    /// <remarks>
    /// <para>
    /// The token is checked before the work starts, for each row of a scan, in each comparison of a sort, for each group or
    /// quantile of a statistic, for each tick that the caller set and before the result is returned. A cancellation comes before
    /// the problems of the figure, even those already found. For the full list, prepare with
    /// <see cref="CancellationToken.None"/>. A later cancellation does not affect the result.
    /// </para>
    /// <para>
    /// These steps run to completion once they start: the density estimate of one category of a violin plot, one call to the
    /// distribution of a Q–Q plot, and one pass that copies or compares a column, or the keys or labels of an axis. Text and keys
    /// of the caller's own types run their own code, which the token does not reach.
    /// </para>
    /// </remarks>
    /// <param name="cancellationToken">Stops the preparation. The figure stays usable.</param>
    /// <exception cref="OperationCanceledException">The token requests cancellation.</exception>
    /// <exception cref="PlotException">The figure has a problem. See <see cref="PlotException.Diagnostics"/> for the full list.</exception>
    public PreparedFigure Prepare(CancellationToken cancellationToken)
    {
        return TryPrepare(cancellationToken, out var prepared, out var faults) ? prepared : throw new PlotException(faults);
    }

    /// <summary>Checks the figure as <see cref="Prepare()"/> does, and returns the problems as values.</summary>
    /// <param name="prepared">The result, or null when the figure has a problem.</param>
    /// <param name="diagnostics">Every problem that was found. It is empty on success.</param>
    /// <returns>True when the figure has no problem.</returns>
    public bool TryPrepare(
        [NotNullWhen(true)] out PreparedFigure? prepared,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        return TryPrepare(CancellationToken.None, out prepared, out diagnostics);
    }

    /// <summary>Checks the figure as <see cref="Prepare(CancellationToken)"/> does, and returns the problems as values.</summary>
    /// <remarks>Cancellation throws, even when the figure has a problem. It then leaves both outputs as they were.</remarks>
    /// <param name="cancellationToken">Stops the preparation. The figure stays usable.</param>
    /// <param name="prepared">The result, or null when the figure has a problem.</param>
    /// <param name="diagnostics">Every problem that was found. It is empty on success.</param>
    /// <returns>True when the figure has no problem.</returns>
    /// <exception cref="OperationCanceledException">The token requests cancellation.</exception>
    public bool TryPrepare(
        CancellationToken cancellationToken,
        [NotNullWhen(true)] out PreparedFigure? prepared,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        return TryPrepare(new PreparationCancellation(cancellationToken), out prepared, out diagnostics);
    }

    /// <summary>Checks the figure with an observer of the cancellation checks, so that a test can cancel at each one.</summary>
    internal bool TryPrepare(
        PreparationCancellation cancellation,
        [NotNullWhen(true)] out PreparedFigure? prepared,
        out ImmutableArray<PlotDiagnostic> diagnostics)
    {
        // A figure or a list of faults that is complete is still not returned after a cancellation. Assign the caller's variables
        // only after this last check.
        var result = Preparation.Prepare(this, cancellation, out var faults);
        cancellation.Check();
        prepared = result;
        diagnostics = faults;
        return prepared is not null;
    }

    /// <summary>The style of a figure that is drawn without one, at any size.</summary>
    /// <remarks>
    /// The font is DejaVu Sans. Noto Sans Math supplies mathematical symbols that DejaVu Sans lacks, such as the script
    /// letter in <c>𝒩(μ, σ²)</c>.
    /// </remarks>
    /// <param name="size">The em size, in logical units. It is positive and finite.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive and finite.</exception>
    public static TextStyle DefaultTextStyle(double size = 12)
    {
        return new(DejaVuSans.Regular, size) { FallbackFaces = [NotoSansMath.Regular] };
    }

    /// <summary>
    /// Prepares and draws a 640 by 480 page with <see cref="DefaultTextStyle"/> at 12 logical units and invariant tick labels.
    /// </summary>
    /// <exception cref="PlotException">The figure has a problem or the labels do not fit.</exception>
    public PlotLayout Layout()
    {
        return Layout(CancellationToken.None);
    }

    /// <summary>Prepares and draws the same page as <see cref="Layout()"/>, with cancellation.</summary>
    /// <remarks>
    /// The token is checked during preparation, as <see cref="Prepare(CancellationToken)"/> describes, and during layout. A
    /// cancellation comes before the problems of the figure. For the full list, call <see cref="Prepare(CancellationToken)"/>
    /// with <see cref="CancellationToken.None"/> first.
    /// </remarks>
    /// <exception cref="OperationCanceledException">The token requests cancellation.</exception>
    /// <exception cref="PlotException">The figure has a problem or the labels do not fit.</exception>
    public PlotLayout Layout(CancellationToken cancellationToken)
    {
        return DefaultLayout(Prepare(cancellationToken), cancellationToken);
    }

    private static PlotLayout DefaultLayout(PreparedFigure figure, CancellationToken cancellationToken) =>
        figure.Layout(new(640, 480), DefaultTextStyle(), CultureInfo.InvariantCulture, cancellationToken);

    /// <summary>Prepares and draws the figure at the given size and style with invariant tick labels.</summary>
    /// <inheritdoc cref="Layout(SizeD, TextStyle, CultureInfo)"/>
    public PlotLayout Layout(SizeD size, TextStyle style)
    {
        return Layout(size, style, CultureInfo.InvariantCulture);
    }

    /// <summary>Prepares and draws the figure with localized numeric and UTC tick labels.</summary>
    /// <remarks>Reuse the layout for several outputs. To draw at several sizes, start with <see cref="Prepare()"/>.</remarks>
    /// <exception cref="ArgumentNullException">The style or culture is null.</exception>
    /// <exception cref="PlotException">The figure has a problem or the labels do not fit.</exception>
    /// <exception cref="OverflowException">A coordinate of the drawing is too large for a double.</exception>
    public PlotLayout Layout(SizeD size, TextStyle style, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(culture);
        return Prepare().Layout(size, style, culture);
    }

    /// <summary>Writes the default 640 by 480 layout as SVG and leaves the stream open.</summary>
    /// <remarks>
    /// Preparation and layout finish before the first byte is written. For another size, style or culture,
    /// call <see cref="Layout(SizeD, TextStyle, CultureInfo)"/> and then <see cref="PlotLayout.WriteSvg(Stream)"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="PlotException">The figure has a problem or the labels do not fit.</exception>
    public void WriteSvg(Stream stream)
    {
        WriteSvg(stream, "");
    }

    /// <summary>
    /// Writes the default 640 by 480 layout as SVG that can share an HTML page with other inline SVG. Leaves the stream
    /// open.
    /// </summary>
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
    /// <exception cref="PlotException">The figure has a problem or the labels do not fit.</exception>
    public void WriteSvg(Stream stream, string idPrefix)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(idPrefix);
        SvgText.CheckIdPrefix(idPrefix, nameof(idPrefix));
        Layout().WriteSvg(stream, idPrefix);
    }

    /// <summary>Describes the figure as an image with its title, its description and the tables behind its layers.</summary>
    /// <remarks>
    /// <para>
    /// The image is the one that <see cref="WriteSvg(Stream)"/> writes, so its tick labels are invariant. For another size, style or
    /// culture, write the result of <see cref="Layout(SizeD, TextStyle, CultureInfo)"/> instead. The description is the one from
    /// <see cref="WithDescription"/>, or else <see cref="PreparedFigure.Summary"/>.
    /// </para>
    /// <para>
    /// This prepares the figure. The layout waits until a writer asks for the image, and plain text never does. A writer that
    /// asks can then throw a <see cref="PlotException"/> if the labels do not fit.
    /// </para>
    /// </remarks>
    /// <param name="options">The culture and the limits of the tables. <see cref="ContentOptions.MaxRows"/> applies to each.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="PlotException">The figure has a problem. See <see cref="PlotException.Diagnostics"/> for the full list.</exception>
    public RichContent ToContent(ContentOptions options) =>
        ToContent(options, figure => DefaultLayout(figure, CancellationToken.None));

    /// <summary>Describes the figure with another way to lay it out, so that a test can count the layouts.</summary>
    internal RichContent ToContent(ContentOptions options, Func<PreparedFigure, PlotLayout> layout)
    {
        ArgumentNullException.ThrowIfNull(options);
        return FigureContent.Describe(Prepare(), options, layout);
    }

    /// <summary>Writes the title and the description as text. If the figure has problems, writes those instead.</summary>
    /// <remarks>This prepares the figure, which reads every value. It does not lay the figure out.</remarks>
    public override string ToString() => TryPrepare(out var prepared, out var problems)
        ? FigureContent.Text(Title, prepared.Description ?? prepared.Summary)
        : FigureContent.Text(Title, problems);

    /// <summary>Says whether another figure has the same cells, panels or surface, sharing, title, description, theme, background, and choice and placement of legends.</summary>
    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj)
            || (obj is Figure other && Title == other.Title && Description == other.Description
                && Style == other.Style && Rows == other.Rows && Columns == other.Columns
                && Shape.Sharing == other.Shape.Sharing
                && Equals(Surface, other.Surface)
                && Shape.Cells.AsSpan().SequenceEqual(other.Shape.Cells.AsSpan())
                && Panels.AsSpan().SequenceEqual(other.Panels.AsSpan()));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Title);
        hash.Add(Description);
        hash.Add(Style);
        hash.Add(Rows);
        hash.Add(Columns);
        hash.Add(Shape.Sharing);
        hash.Add(Surface);
        for (var i = 0; i < Panels.Length; i++)
        {
            hash.Add(Shape.Cells[i]);
            hash.Add(Panels[i]);
        }

        return hash.ToHashCode();
    }
}
