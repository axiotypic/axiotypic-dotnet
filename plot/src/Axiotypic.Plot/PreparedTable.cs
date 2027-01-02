// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>The values behind a prepared layer. Get one from <see cref="PreparedFigure.GetTable(string)"/>.</summary>
/// <remarks>
/// A fitted line has one row with the intercept and slope. Counts have one row per category. A histogram has one row
/// per bin if any observation falls within the edges, otherwise it has no columns and no rows. Ranges and bands keep
/// a position and two bounds per complete row. An empirical distribution has one row per distinct observation.
/// A Q–Q plot has one row per observation at probability (i + 0.5) / n, with zero-based rank i and included count n.
/// Grouped bars keep the category and height of each complete pair. Counts retain their category and count columns.
/// Stacked bars and counts add start and end. Use ExactValues to read these cumulative positions without rounding.
/// A step line keeps x and y for each complete observation. Its corners add no rows.
/// A residual plot keeps the fitted value and signed residual of each complete pair, in input order.
/// An area has x, y and the baseline for each complete row.
/// Points with color values have x, y and color for each row with a position. Present says which rows
/// have a color. Points without color values have no table.
/// Text has x, y and the label for each complete row, including positions outside the axis limits.
/// A sampled function has one row per grid position. A nonfinite result is stored as NaN.
/// A contour layer has one row per point of a line, with its level, the number of its line, x and y. Lines are numbered from one
/// across all levels, which follow each other in increasing order. A line that returns to its start repeats its first point.
/// A surface has one row per grid position, with x, y and the value as z. All x positions for the first y come first. A missing
/// value is stored as NaN.
/// A heat map has one row per cell, with x, y and the value. All cells of the first row come first. Present says which cells have
/// a value. The values of a matrix are numbered in the same order, so each cell of one is its own source row. In other data, a
/// pair of labels that no row has is a cell without a source row.
/// A box plot has one row per observed category. Its outliers column
/// holds an immutable array of the original values for each box, in the order of <see cref="OutlierRows"/>.
/// A violin plot has one row per observed category. The shape column says density or points. The width is the greatest
/// width of a shape, as a fraction of a category. The density column holds the
/// <see cref="Axiotypic.Statistics.DensityCurve"/> behind each outline. Read it with <see cref="Values{T}(string)"/>.
/// A category drawn as points has NaN for its bandwidth and width, and an empty curve.
/// </remarks>
public sealed class PreparedTable
{
    /// <summary>The name of the column that holds the outliers of each box.</summary>
    internal const string Outliers = "outliers";

    // Drawing already has the runs. Allocate one array per observation only if a reader asks for the row numbers.
    private readonly Lazy<ImmutableArray<ImmutableArray<int>>>? _observations;

    internal PreparedTable(ImmutableArray<PreparedColumn> columns)
    {
        Columns = columns;
    }

    internal PreparedTable(ImmutableArray<PreparedColumn> columns, CompleteRows rows, PreparationCancellation cancellation)
        : this(columns)
    {
        _observations = new(rows.Sources);
        OmittedRows = rows.Omitted(cancellation);
    }

    /// <param name="columns">The columns.</param>
    /// <param name="sourceRows">Finds the caller's rows behind each row of the table.</param>
    /// <param name="omittedRows">The caller's rows that are not in the table.</param>
    internal PreparedTable(
        ImmutableArray<PreparedColumn> columns, Func<ImmutableArray<ImmutableArray<int>>> sourceRows, ImmutableArray<int> omittedRows)
        : this(columns)
    {
        _observations = new(sourceRows);
        OmittedRows = omittedRows;
    }

    // Adding the bounds of a stack keeps either the deferred row numbers of bars or the groups of a count table.
    internal PreparedTable(PreparedTable bars, FractionColumn start, FractionColumn end)
        : this([.. bars.Columns, start, end])
    {
        _observations = bars._observations;
        SourceRows = _observations is null ? bars.SourceRows : [];
        OmittedRows = bars.OmittedRows;
    }

    /// <summary>Gets the column names in table order.</summary>
    public ImmutableArray<string> Names => ImmutableArray.CreateRange(Columns, column => column.Name);

    /// <summary>Gets the original zero-based row indices contributing to each prepared row, when available.</summary>
    public ImmutableArray<ImmutableArray<int>> SourceRows
    {
        get => _observations?.Value ?? field;
        internal init;
    } = [];

    /// <summary>Gets the supplied interval description for an uncertainty band, or null for all other tables.</summary>
    public BandInterval? Interval { get; internal init; }

    /// <summary>Gets the zero-based rows outside each box plot's whiskers, in source order.</summary>
    public ImmutableArray<ImmutableArray<int>> OutlierRows { get; internal init; } = [];

    // A box and the index within its outliers give the original typed value for a content writer.
    internal Func<int, int, object>? DisplayOutlier { get; init; }

    /// <summary>Gets indices of omitted observations or grid positions without a finite value.</summary>
    /// <remarks>
    /// A contour layer and a surface count their positions along the first y, then the second and so on. With n positions in x, the index i is
    /// at column i % n and row i / n of the grid.
    /// </remarks>
    public ImmutableArray<int> OmittedRows { get; internal init; } = [];

    /// <summary>Gets the indices of observations below the first edge.</summary>
    public ImmutableArray<int> UnderflowRows { get; internal init; } = [];

    /// <summary>Gets the indices of observations above the last edge.</summary>
    public ImmutableArray<int> OverflowRows { get; internal init; } = [];

    /// <summary>Gets the levels of a contour layer at which there is no line, in increasing order.</summary>
    /// <remarks>It is empty for every other table, and when each level has a line.</remarks>
    public ImmutableArray<double> EmptyLevels { get; internal init; } = [];

    /// <summary>
    /// Gets a column by name. Read a histogram's density as double and a violin's density as
    /// <see cref="Axiotypic.Statistics.DensityCurve"/>.
    /// </summary>
    /// <remarks>
    /// Read probability, box positions and stack bounds as double, or use <see cref="ExactValues(string)"/> for exact numeric
    /// values. A row without a color value and a cell without a value have a placeholder here, such as 0. Use
    /// <see cref="Present"/> to tell them apart.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="ArgumentException">The table has no such column of this type.</exception>
    public ImmutableArray<T> Values<T>(string name)
        where T : notnull
    {
        var column = Find(name);
        if (column is PreparedColumn<T> typed)
        {
            return typed.Values.Values;
        }

        if (column is FractionColumn fractions && typeof(T) == typeof(double))
        {
            return (ImmutableArray<T>)(object)ImmutableArray.CreateRange(fractions.Values, value => value.ToDouble());
        }

        throw new ArgumentException($"Column '{MessageText.Describe(name)}' does not contain {typeof(T).Name} values.", nameof(name));
    }

    /// <summary>
    /// Gets exact values of a numeric column as invariant decimals or fractions, with NaN for missing numbers. Use it for a
    /// histogram's density, not a violin's <see cref="Axiotypic.Statistics.DensityCurve"/> density.
    /// </summary>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="ArgumentException">The name is unknown or the column is not numeric.</exception>
    public ImmutableArray<string> ExactValues(string name)
    {
        var column = Find(name);
        if (!column.IsNumeric)
        {
            throw new ArgumentException("Choose a numeric column.", nameof(name));
        }

        return [.. Enumerable.Range(0, column.Length).Select(row => column.IsPresent(row) ? column.ReadExact(row).ToString() : "NaN")];
    }

    /// <summary>Says for each row whether a column has a value. The value of a row without one is a placeholder.</summary>
    /// <remarks>A point can lack a color value, and a cell of a heat map its value. A sampled function or a surface can have no finite value at a position.</remarks>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="ArgumentException">The table has no such column.</exception>
    public ImmutableArray<bool> Present(string name)
    {
        var column = Find(name);
        return [.. Enumerable.Range(0, column.Length).Select(column.IsPresent)];
    }

    private PreparedColumn Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Columns.FirstOrDefault(column => column.Name == name)
            ?? throw new ArgumentException($"The table has no column named '{MessageText.Describe(name)}'.", nameof(name));
    }

    /// <summary>Gets the columns. They have equal lengths.</summary>
    internal ImmutableArray<PreparedColumn> Columns { get; }
}
