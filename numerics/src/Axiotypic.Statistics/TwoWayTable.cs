// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

/// <summary>A snapshot of a rectangular table of counts with zero-based row and column indices.</summary>
/// <remarks>Empty margins are allowed for paired samples and strata. Independence tests and standardized
/// residuals with zero expected counts are undefined. No method adds pseudo-counts.
/// For most of the formulas, see "Statistical Computations" in
/// <see href="https://support.sas.com/documentation/onlinedoc/stat/141/freq.pdf">
/// the FREQ procedure of SAS</see>.</remarks>
public sealed partial class TwoWayTable
{
    private readonly ReadOnlyNumericMatrix<int> _counts;
    private readonly long[] _rows;
    private readonly long[] _columns;

    private TwoWayTable(ReadOnlySpan<int> counts, int rows, int columns)
    {
        _counts = new(counts.ToArray(), rows, columns);
        _rows = new long[rows];
        _columns = new long[columns];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                var value = _counts[i, j];
                ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(counts));
                _rows[i] += value;
                _columns[j] += value;
            }

            Total += _rows[i];
        }

        if (Total == 0)
            throw new ArgumentException("The table must contain at least one observation.", nameof(counts));
    }

    /// <summary>Copies the counts in row-major order. Both dimensions must be at least two.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is too small or a count is negative.</exception>
    /// <exception cref="ArgumentException">The count length differs from rows times columns or the total is zero.</exception>
    public static TwoWayTable Analyze(ReadOnlySpan<int> counts, int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 2);
        if ((long)rows * columns != counts.Length)
            throw new ArgumentException("Supply one count per cell.", nameof(counts));

        return new(counts, rows, columns);
    }

    /// <summary>Gets the number of rows.</summary>
    public int RowCount => _rows.Length;

    /// <summary>Gets the number of columns.</summary>
    public int ColumnCount => _columns.Length;

    /// <summary>Gets the number of observations.</summary>
    public long Total { get; }

    /// <summary>Gets Cramér's V without a continuity correction.</summary>
    public double CramersV => ContingencyTableStatistics.CramersV(_counts);

    /// <summary>Gets the mutual information in nats.</summary>
    public double MutualInformation => ContingencyTableStatistics.MutualInformation(_counts);

    /// <summary>Tests independence by Pearson's upper-tail chi-squared test.
    /// Yates's correction applies only to two-by-two tables when requested.</summary>
    public ChiSquaredTestResult Independence(bool continuityCorrection) =>
        ChiSquaredTest.Independence(_counts, continuityCorrection: continuityCorrection);

    /// <summary>Returns the observed and fitted counts under independence, Pearson residual and adjusted
    /// residual. The adjustment divides the Pearson residual by the square root of the product of the
    /// complementary marginal proportions. A zero denominator gives NaN.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An index is outside the table.</exception>
    public (int Observed, double Expected, double PearsonResidual, double AdjustedResidual) Cell(int row, int column)
    {
        CheckIndices(row, column);
        var expected = (double)_rows[row] * _columns[column] / Total;
        var residual = Difference(row, column) / Math.Sqrt(expected);
        var scale = Math.Sqrt((double)(Total - _rows[row]) * (Total - _columns[column])) / Total;
        return (_counts[row, column], expected, residual, residual / scale);
    }

    /// <summary>Compares the odds of the first selected column versus the second in two distinct rows.
    /// Choose neighboring indices for adjacent odds or fix the first row and column for reference odds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">An index is outside the table or the level is outside (0, 1).</exception>
    /// <exception cref="ArgumentException">A row or column is repeated.</exception>
    public TableOdds LocalOdds(int row, int column, int otherRow, int otherColumn, double level = 0.95)
    {
        CheckIndices(row, column);
        CheckIndices(otherRow, otherColumn, nameof(otherRow), nameof(otherColumn));
        if (row == otherRow)
            throw new ArgumentException("Choose two distinct rows.", nameof(otherRow));
        if (column == otherColumn)
            throw new ArgumentException("Choose two distinct columns.", nameof(otherColumn));

        return new(_counts[row, column], _counts[row, otherColumn], _counts[otherRow, column],
            _counts[otherRow, otherColumn], level);
    }

    /// <summary>Compares first-column proportions in two independent rows, first minus second.
    /// Choose a pooled score test or an unpooled Wald test. The interval always uses the unpooled error.</summary>
    /// <exception cref="InvalidOperationException">The table is not two by two.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    public ProportionDifference CompareProportions(bool pooled, double level = 0.95)
    {
        if (RowCount != 2 || ColumnCount != 2)
            throw new InvalidOperationException("Comparing proportions requires a two-by-two table.");

        return new(_counts[0, 0], _counts[0, 1], _counts[1, 0], _counts[1, 1], pooled, level);
    }

    internal int Count(int row, int column) => _counts[row, column];

    internal long RowTotal(int row) => _rows[row];

    internal long ColumnTotal(int column) => _columns[column];

    // Subtract the integer products first. Near independence even a nonzero difference can round away.
    internal double Difference(int row, int column) =>
        (double)(((Int128)_counts[row, column] * Total) - ((Int128)_rows[row] * _columns[column])) / Total;

    private void CheckIndices(int row, int column, string rowName = "row", string columnName = "column")
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row, rowName);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowCount, rowName);
        ArgumentOutOfRangeException.ThrowIfNegative(column, columnName);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, ColumnCount, columnName);
    }
}
