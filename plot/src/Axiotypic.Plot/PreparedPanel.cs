// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>A checked panel, with everything that a reader needs to draw it. No reader goes back to the figure.</summary>
/// <remarks>A figure with a fault has no prepared panel, so nothing here reports one.</remarks>
/// <param name="Key">The key of the panel, such as <c>panel-1</c> for the first.</param>
/// <param name="X">The horizontal scale.</param>
/// <param name="Y">The vertical scale.</param>
/// <param name="Layers">The layers in paint order.</param>
internal sealed record PreparedPanel(string Key, PreparedScale X, PreparedScale Y, ImmutableArray<PreparedLayer> Layers);

/// <summary>How a scale turns a value into a position.</summary>
internal enum ScaleKind
{
    Linear,

    /// <summary>Each category has a band that is 1 wide, with its position in the middle. The first position is 0.</summary>
    Category,
}

/// <summary>One side of a panel.</summary>
/// <param name="Kind">How a value becomes a position.</param>
/// <param name="Title">The caller's title, or null.</param>
/// <param name="Domain">
/// The limits, or null when the axis has none and no row is drawn. Preparation never makes up limits for a panel with no data.
/// </param>
/// <param name="Categories">The categories, or null on a linear scale and on a scale that no layer gives any.</param>
internal sealed record PreparedScale(
    ScaleKind Kind, string? Title, PreparedDomain? Domain, PreparedCategories? Categories = null);

/// <summary>The exact limits of a scale. The start is always less than the end.</summary>
internal sealed record PreparedDomain(ExactNumber Start, ExactNumber End);

/// <summary>A layer with its values, and where they come from.</summary>
/// <param name="Key">The key of the layer within its panel.</param>
/// <param name="Kind">What the layer draws.</param>
/// <param name="Title">The caller's title, or null.</param>
/// <param name="Channels">
/// The positions, as columns of equal length. Rectangles have <c>left</c>, <c>right</c>, <c>bottom</c> and <c>top</c>. A rule has
/// <c>x</c> or <c>y</c>, and every other mark has both.
/// </param>
/// <param name="Runs">
/// The rows to draw, in order. A row with a missing value in a channel is in none of them, unless that value is a category. A line joins the rows of one
/// run and leaves a gap before the next.
/// </param>
/// <param name="Source">Where the rows of the channels come from.</param>
/// <param name="Table">The exact values behind a statistic, or null for a layer that draws the caller's own values.</param>
internal sealed record PreparedLayer(
    string Key,
    MarkKind Kind,
    string? Title,
    ImmutableArray<PreparedColumn> Channels,
    ImmutableArray<RowRun> Runs,
    SourceMap Source,
    PreparedTable? Table)
{
    /// <summary>Gets the caller's rows that a statistic leaves out because a value is missing, from the lowest to the highest.</summary>
    /// <remarks>A layer that is not a statistic has none here. Its missing rows are the ones in no run.</remarks>
    public ImmutableArray<int> Excluded { get; init; } = [];
}

/// <summary>Neighboring rows of a layer.</summary>
internal readonly record struct RowRun(int Start, int Length);

/// <summary>A named column. It is a <see cref="PreparedColumn{T}"/> or a <see cref="PreparedCategoryColumn{T}"/>.</summary>
internal abstract record PreparedColumn(string Name)
{
    /// <summary>Reads the value of a row that is in a run, without rounding it. It adds nothing to the values themselves.</summary>
    public abstract ExactNumber ReadExact(int row);
}

/// <summary>A named column in the caller's own type, with its missing rows still in place.</summary>
internal sealed record PreparedColumn<T>(string Name, Column<T> Values) : PreparedColumn(Name)
    where T : notnull
{
    private readonly NumberReader<T>? _reader = NumberReader.Find<T>();

    /// <inheritdoc/>
    public override ExactNumber ReadExact(int row)
    {
        return _reader is null
            ? throw new NotSupportedException($"No scale can place {typeof(T).Name} values.")
            : _reader.ToExact(Values.Values[row]);
    }
}

/// <summary>Where the rows of a layer come from.</summary>
internal abstract record SourceMap;

/// <summary>Each row of the channels is the row at the same place in the caller's data.</summary>
internal sealed record RowSource : SourceMap;

/// <summary>The rows come from a fit, so none of them is an observation. A fit does not say which rows it used.</summary>
internal sealed record FitSource(LinearRegressionResult Fit) : SourceMap;
