// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>One point, or one bin of a histogram. Get it from <see cref="PlotLayout.FindItems"/> or <see cref="ViewState.Selection"/>.</summary>
/// <remarks>
/// An item never changes, and does not depend on the size of a page or the limits of a view. Two items are equal when they are the
/// same mark of the same prepared figure. Another call to <see cref="Plot.Figure.Prepare()"/> makes another prepared figure.
/// </remarks>
public sealed class PlotItem : IEquatable<PlotItem>
{
    // Enough for any decimal that someone typed, and too few for the exact digits of most doubles.
    private const int LongestExactText = 24;

    private const int MostRowsInText = 10;

    private readonly PreparedFigure _figure;

    internal PlotItem(PreparedFigure figure, int panelIndex, PreparedLayer source, int index)
    {
        _figure = figure.Whole;
        PanelIndex = panelIndex;
        Source = source;
        Index = index;
    }

    internal int PanelIndex { get; }

    internal PreparedLayer Source { get; }

    /// <summary>Gets the row of the channels.</summary>
    internal int Index { get; }

    /// <summary>Gets the key of the panel, such as <c>panel-1</c>.</summary>
    public string Panel => _figure.Panels[PanelIndex].Key;

    /// <summary>Gets the key of the layer within its panel.</summary>
    public string Layer => Source.Key;

    /// <summary>Gets the row of the point in the caller's data, counted from zero and including any omitted rows. It is null for a bin.</summary>
    public int? Row => Source.IsHistogram ? null : Source.ItemAt(Index);

    /// <summary>Gets the number of the bin, counted from zero. It is null for a point. It is also the row of the bin in the table of the layer.</summary>
    public int? Bin => Source.IsHistogram ? Index : null;

    /// <summary>Gets the rows of the caller's data behind the item, counted from zero. A point has one, and a bin has each row that it counts.</summary>
    public ImmutableArray<int> SourceRows => Source.IsHistogram ? Source.Table!.SourceRows[Index] : [Source.ItemAt(Index)];

    /// <summary>
    /// Gets the names of the values. A point has <c>x</c> and <c>y</c>, and also <c>color</c> if its color comes from a number. A bin has
    /// the columns of its table.
    /// </summary>
    /// <remarks>A point whose color number is missing has no <c>color</c>. <see cref="ToString"/> says that it is missing.</remarks>
    public ImmutableArray<string> Names =>
        [.. Columns.Select(column => column.Name), .. ColorColumn is { } color ? [color.Name] : ImmutableArray<string>.Empty];

    private ImmutableArray<PreparedColumn> Columns => Source.IsHistogram ? Source.Table!.Columns : Source.Channels;

    /// <summary>Gets the column behind the color of the point, or null if the point has no color number.</summary>
    private PreparedColumn? ColorColumn => Source.Colors?.Values is { } colors && colors.IsPresent(Index) ? colors : null;

    /// <summary>Gets a value in the type of the caller's data. Read a density as <see cref="double"/>.</summary>
    /// <remarks>A position on a category axis is the place of the category, as an <see cref="int"/> counted from zero.</remarks>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="name">One of <see cref="Names"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">The item has no such value of this type.</exception>
    public T Value<T>(string name)
        where T : notnull
    {
        return Find(name) switch
        {
            PreparedColumn<T> typed => typed.Values.Values[Index],
            FractionColumn fractions when typeof(T) == typeof(double) => (T)(object)fractions.Values[Index].ToDouble(),
            _ => throw new ArgumentException($"The value '{MessageText.Describe(name)}' is not a {typeof(T).Name}.", nameof(name)),
        };
    }

    /// <summary>Writes a value for a reader, without rounding what the caller gave.</summary>
    /// <remarks>
    /// A binary floating-point number has the shortest text that reads back as the same number. An instant is in ISO 8601 and UTC. A
    /// category has its label. A density is an exact decimal or fraction if that is short. Otherwise it is the nearest double after
    /// the word "about", and <see cref="PreparedTable.ExactValues"/> has all the digits.
    /// </remarks>
    /// <param name="name">One of <see cref="Names"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">The item has no such value.</exception>
    public string ValueText(string name)
    {
        var column = Find(name);
        if (ScaleOf(name) is { Categories: { IsEmpty: false } categories })
        {
            return categories[(int)column.ReadExact(Index).RoundToInteger()];
        }

        if (!column.IsNumeric)
        {
            return UtcInstant.Describe(column.ReadExact(Index));
        }

        if (column.IsBinaryFloat)
        {
            return Convert.ToString(column.Display(Index), CultureInfo.InvariantCulture)!;
        }

        var exact = column.ReadExact(Index);
        var text = exact.ToString();
        var rounded = exact.ToDouble();
        return column is FractionColumn && text.Length > LongestExactText && double.IsNormal(rounded)
            ? string.Create(CultureInfo.InvariantCulture, $"about {rounded:R}")
            : text;
    }

    /// <summary>Describes the item in one sentence, for a screen reader or a status line.</summary>
    /// <remarks>
    /// It gives the keys of the panel and the layer, the row or bin counted from zero, and the values under the titles of the axes. For
    /// a bin it says which edges the bin includes, and lists up to ten of its rows. The number behind the color of a point has the title
    /// of the color scale. If it is missing, the label of the scale for missing values takes its place.
    /// </remarks>
    public override string ToString()
    {
        var panel = _figure.Panels[PanelIndex];
        var (x, y) = (Title(panel.X, "x"), Title(panel.Y, "y"));
        if (!Source.IsHistogram)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{Panel}, {Layer}, row {Row} (counted from 0): {x} = {ValueText("x")}, {y} = {ValueText("y")}{DescribeColor(panel)}.");
        }

        // Each bin includes its first edge, and only the last one includes its second edge too.
        var columns = Columns;
        var isLast = Index == columns[0].Length - 1;
        var rows = SourceRows;
        var list = string.Join(", ", rows.Take(MostRowsInText));
        var rest = rows.Length > MostRowsInText ? string.Create(CultureInfo.InvariantCulture, $" and {rows.Length - MostRowsInText} more") : "";
        return string.Create(CultureInfo.InvariantCulture,
            $"{Panel}, {Layer}, bin {Bin} (counted from 0): {x} from {ValueText(columns[0].Name)} (included) to {ValueText(columns[1].Name)} ({(isLast ? "included" : "excluded")}), count = {ValueText("count")}, density = {ValueText("density")}, {(rows.Length == 1 ? "row" : "rows")} {list}{rest} (counted from 0).");

        string DescribeColor(PreparedPanel panel)
        {
            const string channel = ColorPreparation.Channel;
            return Source.Colors is not null && panel.ColorBar is { } bar
                ? $", {Title(bar.Ticks, channel)} = {(ColorColumn is null ? bar.MissingLabel : ValueText(channel))}"
                : "";
        }

        static string Title(PreparedScale scale, string channel) => string.IsNullOrWhiteSpace(scale.Title) ? channel : scale.Title;
    }

    /// <summary>Says whether another item is the same mark of the same prepared figure.</summary>
    public bool Equals(PlotItem? other) =>
        other is not null && ReferenceEquals(_figure, other._figure) && PanelIndex == other.PanelIndex && Source.Key == other.Source.Key && Index == other.Index;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as PlotItem);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(RuntimeHelpers.GetHashCode(_figure), PanelIndex, Source.Key, Index);

    /// <summary>Checks that the item belongs to a figure or to a view of it.</summary>
    internal void Require(PreparedFigure figure, string parameter)
    {
        if (!ReferenceEquals(_figure, figure.Whole))
        {
            throw new ArgumentException("The item belongs to another prepared figure.", parameter);
        }
    }

    /// <summary>Finds the same mark in a figure that replaces this one, or returns null if its layer is not the same there.</summary>
    /// <remarks>A new title, color or order of the layers does not matter. Any change of the values, or of the rows behind them, does.</remarks>
    internal PlotItem? FindIn(PreparedFigure figure)
    {
        var panelIndex = figure.Shape.Keys.IndexOf(Panel);
        if (panelIndex < 0 || figure.Panels[panelIndex].Layers.FirstOrDefault(layer => layer.Key == Layer) is not { } layer)
        {
            return null;
        }

        // The channel of a category is only its place, so compare the keys and the labels too. Every layer on an axis has the same ones.
        var (before, after) = (_figure.Panels[PanelIndex], figure.Panels[panelIndex]);
        return layer.Kind == Source.Kind
            && layer.IsHistogram == Source.IsHistogram
            && layer.Channels.SequenceEqual(Source.Channels)
            && Equals(layer.Colors?.Values, Source.Colors?.Values)
            && layer.Runs.SequenceEqual(Source.Runs)
            && Equals(before.X.CategoryKeys, after.X.CategoryKeys)
            && Equals(before.Y.CategoryKeys, after.Y.CategoryKeys)
            && before.X.Categories.SequenceEqual(after.X.Categories)
            && before.Y.Categories.SequenceEqual(after.Y.Categories)
            && HasSameRows(layer)
            ? new(figure, panelIndex, layer, Index)
            : null;
    }

    // Without groups, each row of the channels is the same row of the data.
    private bool HasSameRows(PreparedLayer layer)
    {
        return layer.Source is not (GroupSource or QuantileSource)
            ? layer.Source.GetType() == Source.Source.GetType()
            : Source.Source.GetType() == layer.Source.GetType()
                && layer.Table!.SourceRows.SequenceEqual(Source.Table!.SourceRows, RowsComparer.Instance);
    }

    private PreparedScale? ScaleOf(string name) => Source.IsHistogram ? null
        : name == "x" ? _figure.Panels[PanelIndex].X
        : name == "y" ? _figure.Panels[PanelIndex].Y
        : null;

    private PreparedColumn Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var column in Columns)
        {
            if (column.Name == name)
            {
                return column;
            }
        }

        return ColorColumn is { } color && color.Name == name
            ? color
            : throw new ArgumentException($"The item has no value '{MessageText.Describe(name)}'. It has {string.Join(", ", Names)}.", nameof(name));
    }

    private sealed class RowsComparer : IEqualityComparer<ImmutableArray<int>>
    {
        public static RowsComparer Instance { get; } = new();

        public bool Equals(ImmutableArray<int> x, ImmutableArray<int> y) => x.AsSpan().SequenceEqual(y.AsSpan());

        public int GetHashCode(ImmutableArray<int> obj) => obj.Length;
    }
}
