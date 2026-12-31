// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Points for the rows and columns of a two-way table that show how its counts depart from independence.</summary>
/// <remarks>
/// <para>
/// A Pearson residual is the count less the count that independence expects, divided by the square root of the expected
/// count. The map gives each row and each column a point. Multiply the coordinates of a row by those of a column,
/// dimension by dimension, and add the products. The sum is the residual of their cell. If
/// <see cref="MapOptions.MaxDimensions"/> or <see cref="MapOptions.RankTolerance"/> leaves out a dimension whose singular
/// value is not zero, the sum is an approximation. No other map with that many dimensions has a smaller sum of squared
/// errors.
/// </para>
/// <para>
/// The coordinates come from a singular value decomposition of the residuals, with the square root of each singular value
/// in both sets of points. See <see href="https://doi.org/10.1093/biomet/58.3.453">Gabriel (1971)</see>, and
/// <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>, sections 15.1 and 15.2.
/// </para>
/// <para>
/// The sign of a dimension is arbitrary. Two maps are the same if one has the signs of a dimension reversed in both sets of
/// points.
/// </para>
/// </remarks>
public sealed class ResidualMap
{
    private readonly double[] _residuals;
    private readonly double[] _singularValues;

    private ResidualMap(CountTable table, MapOptions options, IndependenceResiduals source)
    {
        Table = table;
        Options = options;
        Rank = source.Rank;
        Pearson = source.SumOfSquares;
        _singularValues = source.SingularValues;
        for (var k = 0; k < source.Dimensions; k++)
            RetainedPearson += _singularValues[k] * _singularValues[k];

        _residuals = source.Values;
        if (_residuals.Length != table.Counts.Length)
        {
            _residuals = new double[table.Counts.Length];
            Array.Fill(_residuals, double.NaN);
            var width = source.Columns.Totals.Length;
            var next = 0;
            foreach (var row in source.Rows.Active)
            {
                foreach (var column in source.Columns.Active)
                    _residuals[row * width + column] = source.Values[next++];
            }
        }

        Rows = Points(source.Rows);
        Columns = Points(source.Columns);

        ReadOnlyNumericMatrix<double> Points(IndependenceResiduals.Side side)
        {
            var points = new double[side.Totals.Length * source.Dimensions];
            Array.Fill(points, double.NaN);
            for (var i = 0; i < side.Active.Length; i++)
            {
                for (var k = 0; k < source.Dimensions; k++)
                {
                    points[side.Active[i] * source.Dimensions + k] =
                        side.Products[i * source.Dimensions + k] / Math.Sqrt(_singularValues[k]);
                }
            }

            return new ReadOnlyNumericMatrix<double>(points, side.Totals.Length, source.Dimensions);
        }
    }

    /// <summary>Maps the Pearson residuals of a table with two axes. The first axis has the rows.</summary>
    /// <param name="table">The counts. <see cref="CountTable.Project"/> can add up a larger table over its other axes.</param>
    /// <param name="options">The number of dimensions, the rank tolerance and what to do with empty rows and columns. If it is
    /// null, the map keeps every dimension and refuses an empty row or column.</param>
    /// <param name="cancellationToken">A token that can stop the work before and after the decomposition, but not during it.</param>
    /// <exception cref="ArgumentException">
    /// The table does not have two axes, has an impossible cell or has no counts. Or a row or column has none, and the options
    /// do not say to leave it out. Or the map needs more memory than <see cref="MapOptions.MaxWorkspaceBytes"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">An option is outside its range.</exception>
    /// <exception cref="InvalidOperationException">The decomposition did not converge.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    public static ResidualMap Fit(CountTable table, MapOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new MapOptions();
        return new ResidualMap(table, options, IndependenceResiduals.Create(table, options, cancellationToken));
    }

    /// <summary>Gets the table, whose axes give the labels of the points.</summary>
    public CountTable Table { get; }

    /// <summary>Gets the requested controls.</summary>
    public MapOptions Options { get; }

    /// <summary>Gets the Pearson residuals in the order of the table's cells, undefined (NaN) in empty rows and columns.</summary>
    public ReadOnlySpan<double> Residuals => _residuals;

    /// <summary>Gets the singular values in descending order, including those of dimensions that the map leaves out.</summary>
    /// <remarks>
    /// There is one fewer than the number of rows or columns with counts, whichever is smaller. Those after the first
    /// <see cref="Rank"/> count as zero.
    /// </remarks>
    public ReadOnlySpan<double> SingularValues => _singularValues;

    /// <summary>Gets the number of singular values above the largest one times <see cref="MapOptions.RankTolerance"/>.</summary>
    /// <remarks>It is zero if the residuals are all zero. These dimensions reproduce every residual, unless the tolerance is
    /// high enough to leave out a singular value that is not only rounding.</remarks>
    public int Rank { get; }

    /// <summary>Gets the sum of the squared residuals. This is Pearson's statistic for a test of independence.</summary>
    public double Pearson { get; }

    /// <summary>Gets the part of <see cref="Pearson"/> on the dimensions that the map keeps, the sum of their squared singular
    /// values.</summary>
    public double RetainedPearson { get; }

    /// <summary>Gets the points of the rows, one matrix row for each level of the first axis in its order.</summary>
    /// <remarks>Each column of the matrix is a dimension. An empty level has undefined (NaN) coordinates.</remarks>
    public ReadOnlyNumericMatrix<double> Rows { get; }

    /// <summary>Gets the points of the columns, one matrix row for each level of the second axis in its order.</summary>
    /// <remarks>Each column of the matrix is a dimension. An empty level has undefined (NaN) coordinates.</remarks>
    public ReadOnlyNumericMatrix<double> Columns { get; }
}
