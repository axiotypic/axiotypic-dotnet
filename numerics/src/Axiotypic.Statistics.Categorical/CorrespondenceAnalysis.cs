// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Simple correspondence analysis, a map of the profiles of the rows and columns of a two-way table.</summary>
/// <remarks>
/// <para>
/// The profile of a row is its counts divided by their total. Two rows with the same profile have the same point, however
/// different their totals. The squared distance between two rows is the sum over the columns of the squared difference
/// between their profiles, each divided by the column's share of all counts. Columns work in the same way.
/// </para>
/// <para>
/// The inertia of the table is Pearson's statistic for independence divided by the number of observations. It is also the
/// mean squared distance of the rows from the average row, with their masses as weights, and that of the columns from the
/// average column. The dimensions divide it into parts, the squares of the singular values, with the largest part first.
/// </para>
/// <para>
/// The coordinates come from a singular value decomposition of the Pearson residuals from independence, divided by the
/// square root of the number of observations. See
/// <see href="https://doi.org/10.1201/9781315369983">Greenacre (2017)</see>, and
/// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>, section 15.3.
/// </para>
/// </remarks>
public sealed class CorrespondenceAnalysis
{
    private readonly double[] _singularValues;

    private CorrespondenceAnalysis(CountTable table, MapOptions options, IndependenceResiduals source)
    {
        Table = table;
        Options = options;
        Rank = source.Rank;
        TotalInertia = source.SumOfSquares / table.Total;
        _singularValues = new double[source.SingularValues.Length];
        TensorPrimitives.Divide(source.SingularValues, Math.Sqrt(table.Total), _singularValues);
        var kept = _singularValues.AsSpan(0, source.Dimensions);
        RetainedInertia = TensorPrimitives.SumOfSquares<double>(kept);
        Rows = new Coordinates(source.Rows, table.Total, source.Dimensions);
        Columns = new Coordinates(source.Columns, table.Total, source.Dimensions);
    }

    /// <summary>Analyzes a table with two axes. The first axis has the rows.</summary>
    /// <param name="table">The counts. <see cref="CountTable.Project"/> can add up a larger table over its other axes.</param>
    /// <param name="options">The number of dimensions, the rank tolerance and what to do with empty rows and columns. If it is
    /// null, the result keeps every dimension, and an empty row or column is refused.</param>
    /// <param name="cancellationToken">A token that can stop the work before and after the decomposition, but not during it.</param>
    /// <exception cref="ArgumentException">
    /// The table does not have two axes, has an impossible cell or has no counts. Or a row or column has none, and the options
    /// do not say to leave it out. Or the map needs more memory than <see cref="MapOptions.MaxWorkspaceBytes"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">An option is outside its range.</exception>
    /// <exception cref="InvalidOperationException">The decomposition did not converge.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    public static CorrespondenceAnalysis Fit(CountTable table, MapOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new MapOptions();
        return new CorrespondenceAnalysis(table, options, IndependenceResiduals.Create(table, options, cancellationToken));
    }

    /// <summary>Gets the table, whose axes give the labels of the points.</summary>
    public CountTable Table { get; }

    /// <summary>Gets the requested controls.</summary>
    public MapOptions Options { get; }

    /// <summary>Gets the singular values in descending order, including those of dimensions that the result leaves out.</summary>
    /// <remarks>
    /// The square of each is the inertia of its dimension. None is above 1. There is one fewer than the number of rows or
    /// columns with counts, whichever is smaller. Those after the first <see cref="Rank"/> count as zero.
    /// </remarks>
    public ReadOnlySpan<double> SingularValues => _singularValues;

    /// <summary>Gets the number of singular values above the largest one times <see cref="MapOptions.RankTolerance"/>.</summary>
    /// <remarks>It is zero if every row has the same profile. A high tolerance can leave out dimensions with inertia.</remarks>
    public int Rank { get; }

    /// <summary>Gets the inertia of the table, which is Pearson's statistic for independence divided by the number of
    /// observations.</summary>
    public double TotalInertia { get; }

    /// <summary>Gets the part of <see cref="TotalInertia"/> on the dimensions that the result keeps.</summary>
    public double RetainedInertia { get; }

    /// <summary>Gets the points of the levels of the first axis.</summary>
    public Coordinates Rows { get; }

    /// <summary>Gets the points of the levels of the second axis.</summary>
    /// <remarks>The distance between a row and a column has no meaning.</remarks>
    public Coordinates Columns { get; }
}
