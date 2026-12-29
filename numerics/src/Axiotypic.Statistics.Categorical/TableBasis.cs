// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using LinearFunction = Axiotypic.Statistics.Modeling.Contrast;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The candidate recipes, numerical rank decision and independent columns of a table.</summary>
public sealed class TableBasis
{
    // Weights of cells that cancel leave less than this share of their sum.
    private const double Rounding = 1e-13;

    private readonly int[] _basisToCandidate;
    private readonly int[] _candidateToBasis;

    internal TableBasis(TableDesign design, double tolerance, CancellationToken cancellationToken)
    {
        Design = design;
        var full = Build(design, null, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        ColumnRank = DesignRank.Find(full, tolerance);
        cancellationToken.ThrowIfCancellationRequested();

        _basisToCandidate = new int[ColumnRank.Rank];
        _candidateToBasis = new int[full.ColumnCount];
        Array.Fill(_candidateToBasis, -1);
        for (var j = 0; j < ColumnRank.Rank; j++)
        {
            var candidate = ColumnRank.IndependentColumns[j].Index;
            _basisToCandidate[j] = candidate;
            _candidateToBasis[candidate] = j;
        }

        Matrix = ColumnRank.Rank == full.ColumnCount ? full : Build(design, _basisToCandidate, cancellationToken);
    }

    /// <summary>Gets all the candidate recipes, coding, counts and cell maps, before selecting columns.</summary>
    public TableDesign Design { get; }

    /// <summary>Gets the rank, effective tolerance and alias decisions. Test estimability on this original schema.</summary>
    public DesignRank ColumnRank { get; }

    /// <summary>Gets the independent design in active row order.</summary>
    public DesignMatrix Matrix { get; }

    /// <summary>Gets the original recipe index of each fitted column.</summary>
    public ReadOnlySpan<int> BasisToCandidate => _basisToCandidate;

    /// <summary>Gets the fitted position of each candidate, or −1 for a dependent column.</summary>
    public ReadOnlySpan<int> CandidateToBasis => _candidateToBasis;

    /// <summary>States weighted sums of the logs of fitted counts as a contrast of the coefficients.</summary>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest.</param>
    /// <param name="weights">One weight for each position. For more than one sum, give all the weights of the first sum, then
    /// all the weights of the second, and so on.</param>
    /// <returns>A contrast on the schema of <see cref="ColumnRank"/>, with one row for each sum.</returns>
    /// <remarks>
    /// The same positions and weights ask the same question in every coding. A contrast does not include an offset. If the
    /// table has one, each sum is that of the logs of the fitted counts less the offsets.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A position is outside the table.</exception>
    /// <exception cref="ArgumentException">There are no positions, a cell is impossible or its fixed total is zero, or the
    /// weights are not finite or have the wrong length.</exception>
    public Contrast Contrast(ReadOnlySpan<int> cells, ReadOnlySpan<double> weights)
    {
        if (cells.IsEmpty)
            throw new ArgumentException("Expected at least one position.", nameof(cells));
        if (weights.IsEmpty || weights.Length % cells.Length != 0)
            throw new ArgumentException($"Expected {cells.Length} weights for each sum.", nameof(weights));
        var count = Design.CellToRow.Length;
        foreach (var cell in cells)
        {
            if ((uint)cell >= (uint)count)
                throw new ArgumentOutOfRangeException(nameof(cells), cell, $"Expected a position from 0 to {count - 1}.");
            if (Design.CellToRow[cell] < 0)
                throw new ArgumentException($"Cell {cell} has a fitted count of zero, so it has no log mean.", nameof(cells));
        }

        foreach (var weight in weights)
        {
            if (!double.IsFinite(weight))
                throw new ArgumentException("Expected only finite numbers.", nameof(weights));
        }

        var rows = new Contrast[weights.Length / cells.Length];
        var sums = new double[Design.Columns.Count];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = weights.Slice(i * cells.Length, cells.Length);
            for (var column = 0; column < sums.Length; column++)
            {
                double sum = 0, size = 0;
                for (var j = 0; j < row.Length; j++)
                {
                    var term = row[j] * Design.EvaluateCell(cells[j], column);
                    sum += term;
                    size += Math.Abs(term);
                }

                sums[column] = Math.Abs(sum) <= Rounding * size ? 0 : sum;
            }

            rows[i] = LinearFunction.Linear(ColumnRank.Schema, sums, $"Sum {i}");
        }

        return LinearFunction.Stack(rows);
    }

    /// <summary>Gets the weights of each row of a contrast on the independent columns alone, one row after the other.</summary>
    /// <param name="contrast">The contrast.</param>
    /// <param name="parameter">The parameter through which the caller of the public member gave it.</param>
    internal double[] Project(Contrast contrast, string parameter)
    {
        if (contrast.Schema != ColumnRank.Schema)
            throw new ArgumentException("Use the schema of Basis.ColumnRank.", parameter);

        // An estimable function has the same value for every solution. Take the one in which the repeated columns are zero.
        var weights = new double[checked(contrast.RowCount * _basisToCandidate.Length)];
        for (var i = 0; i < contrast.RowCount; i++)
        {
            if (!ColumnRank.IsEstimable(contrast, i))
                throw new ArgumentException($"The table cannot determine row {i} of the contrast.", parameter);

            for (var j = 0; j < _basisToCandidate.Length; j++)
                weights[(i * _basisToCandidate.Length) + j] = contrast.RowSpan(i)[_basisToCandidate[j]];
        }

        return weights;
    }

    private static DesignMatrix Build(TableDesign design, int[]? selected, CancellationToken cancellationToken)
    {
        var builder = new DesignMatrixBuilder(design.RowToCell.Length).Intercept();
        // The intercept is always first and independent on nonempty support. Use a generated
        // index rather than a display label, which can repeat or contain separators.
        for (var j = 1; j < (selected?.Length ?? design.Columns.Count); j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = selected?[j] ?? j;
            builder.Continuous<double>($"column{candidate}", design.GetColumn(candidate));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return builder.Build();
    }
}
