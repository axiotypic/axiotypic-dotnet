// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>The values behind a prepared layer. Get one from <see cref="PreparedFigure.GetTable(string)"/> or <see cref="PreparedFigure.Tables"/>.</summary>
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
/// width of a shape, as a fraction of a category, before the limits of the axis cut the shape. The density column holds the
/// <see cref="Statistics.DensityCurve"/> behind each outline, not a number. A category drawn as points has NaN for its
/// bandwidth and width, and a curve without points.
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

    /// <summary>Gets the column names in table order. Every read returns the same array.</summary>
    public ImmutableArray<string> Names
    {
        get
        {
            // Drawing a figure does not read the names.
            if (field.IsDefault)
            {
                ImmutableInterlocked.InterlockedInitialize(ref field, ImmutableArray.CreateRange(Columns, column => column.Name));
            }

            return field;
        }
    }

    /// <summary>Gets the number of rows in the table, which is the length of each column.</summary>
    /// <remarks>
    /// It can differ from the length of <see cref="SourceRows"/>, which is empty for some tables. A fitted line has one row and no
    /// source rows. A histogram with no observation within its edges has no rows.
    /// </remarks>
    public int RowCount => Columns.IsEmpty ? 0 : Columns[0].Length;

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

    /// <summary>Gets the type argument that <see cref="Values{T}"/> and <see cref="TryGetValues{T}"/> accept for a column.</summary>
    /// <remarks>
    /// It is <see cref="double"/> for a column of fractions, such as the density of a histogram or the median of a box plot. The
    /// outliers of a box plot have the type <see cref="ImmutableArray{T}"/> of the observations. The density of a violin plot has
    /// the type <see cref="Statistics.DensityCurve"/>. Categories have the type of their keys, which can be the caller's own. Code
    /// that learns a type only at run time needs reflection to pass it to those methods.
    /// </remarks>
    /// <param name="name">One of <see cref="Names"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">The table has no such column.</exception>
    public Type GetColumnType(string name) => Find(name).ValueType;

    /// <summary>Says whether <see cref="ExactValues"/> accepts a column, which must be numeric.</summary>
    /// <param name="name">One of <see cref="Names"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">The table has no such column.</exception>
    public bool HasExactValues(string name) => Find(name).IsNumeric;

    /// <summary>
    /// Gets a column by name. Read the density of a histogram as <see cref="double"/>, and the density of a violin plot as
    /// <see cref="Statistics.DensityCurve"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read probability, box positions and stack bounds as <see cref="double"/> too. For these and the density of a histogram,
    /// <see cref="ExactValues"/> gives the values without rounding. <see cref="GetColumnType"/> gives the type of any column.
    /// </para>
    /// <para>
    /// A row without a color value and a cell without a value have a placeholder here, such as 0. Use <see cref="Present"/> to
    /// tell them apart.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    /// <exception cref="ArgumentException">The table has no such column of this type.</exception>
    public ImmutableArray<T> Values<T>(string name)
        where T : notnull
    {
        return TryRead<T>(Find(name), out var values)
            ? values
            : throw new ArgumentException($"Column '{MessageText.Describe(name)}' does not contain {typeof(T).Name} values.", nameof(name));
    }

    /// <summary>Looks for a column with a name and a type.</summary>
    /// <remarks>The type must be the one that <see cref="GetColumnType"/> returns. A base type or an interface does not match.</remarks>
    /// <typeparam name="T">The type of the values.</typeparam>
    /// <param name="name">The name of the column, with the same capitalization.</param>
    /// <param name="values">What <see cref="Values{T}"/> returns on success, or an empty array otherwise. It is never a default array.</param>
    /// <returns>
    /// False if the table has no column with the name, or if the column has another type. A column without rows gives true and an
    /// empty array.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public bool TryGetValues<T>(string name, out ImmutableArray<T> values)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(name);
        if (FindOrDefault(name) is { } column)
        {
            return TryRead(column, out values);
        }

        values = [];
        return false;
    }

    private static bool TryRead<T>(PreparedColumn column, out ImmutableArray<T> values)
        where T : notnull
    {
        if (column is PreparedColumn<T> typed)
        {
            values = typed.Values.Values;
            return true;
        }

        if (column is FractionColumn fractions && typeof(T) == typeof(double))
        {
            values = (ImmutableArray<T>)(object)ImmutableArray.CreateRange(fractions.Values, value => value.ToDouble());
            return true;
        }

        values = [];
        return false;
    }

    /// <summary>Gets the exact values of a numeric column as invariant decimals or fractions, with NaN for missing numbers.</summary>
    /// <remarks>
    /// The density of a histogram is numeric. The density of a violin plot is not, so read it with <see cref="Values{T}"/> as
    /// <see cref="Statistics.DensityCurve"/>. <see cref="HasExactValues"/> says whether a column is numeric.
    /// </remarks>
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
        return FindOrDefault(name)
            ?? throw new ArgumentException($"The table has no column named '{MessageText.Describe(name)}'.", nameof(name));
    }

    private PreparedColumn? FindOrDefault(string name) => Columns.FirstOrDefault(column => column.Name == name);

    /// <summary>Gets the columns. They have equal lengths.</summary>
    internal ImmutableArray<PreparedColumn> Columns { get; }
}
