// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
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
    private readonly Func<int, double>[] _scoreColumns;

    internal TableBasis(TableDesign design, double tolerance, CancellationToken cancellationToken,
        ReadOnlySpan<ScoreTerms> scores = default)
    {
        Design = design;
        Scores = ImmutableArray.Create(scores);
        _scoreColumns = new Func<int, double>[Scores.Sum(term => term.ColumnCount)];
        var next = 0;
        foreach (var term in Scores)
        {
            term.Bind(design, _scoreColumns.AsSpan(next, term.ColumnCount), nameof(scores));
            next += term.ColumnCount;
        }

        var full = Build(null, cancellationToken);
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

        Matrix = ColumnRank.Rank == full.ColumnCount ? full : Build(_basisToCandidate, cancellationToken);
    }

    /// <summary>Gets the categorical recipes, coding, counts and cell maps, before selecting columns.</summary>
    public TableDesign Design { get; }

    /// <summary>Gets the fixed score terms after the columns of <see cref="Design"/>, in the order supplied.</summary>
    public IReadOnlyList<ScoreTerms> Scores { get; }

    /// <summary>Returns a copy of one categorical or score column in active row order, before rank selection.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The zero-based candidate index is outside the design.</exception>
    public double[] GetColumn(int candidate)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(candidate);
        if (candidate < Design.Columns.Count)
            return Design.GetColumn(candidate);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(candidate, Design.Columns.Count + _scoreColumns.Length);
        var evaluate = _scoreColumns[candidate - Design.Columns.Count];
        var values = new double[Design.RowToCell.Length];
        for (var row = 0; row < values.Length; row++)
            values[row] = evaluate(Design.RowToCell[row]);
        return values;
    }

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
        var sums = new double[_candidateToBasis.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = weights.Slice(i * cells.Length, cells.Length);
            for (var column = 0; column < Design.Columns.Count; column++)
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

            // A small difference between quantitative scores can be the entire contrast. Keep the
            // low parts of the products and sums instead of applying the categorical cutoff.
            for (var column = 0; column < _scoreColumns.Length; column++)
            {
                var evaluate = _scoreColumns[column];
                DoubleDouble sum = 0;
                for (var j = 0; j < row.Length; j++)
                    sum += (DoubleDouble)row[j] * evaluate(cells[j]);
                sums[Design.Columns.Count + column] = sum.High;
            }

            rows[i] = LinearFunction.Linear(ColumnRank.Schema, sums, $"Sum {i}");
        }

        return LinearFunction.Stack(rows);
    }

    /// <summary>Gets the weights of each row of a contrast on the independent columns alone, one row after the other.</summary>
    /// <param name="contrast">The contrast.</param>
    /// <param name="parameter">The parameter through which the caller of the public member gave it.</param>
    internal double[] Project(Contrast contrast, string parameter) =>
        ColumnSpace.Project(ColumnRank, contrast, parameter, "Basis.ColumnRank", "table");

    private DesignMatrix Build(int[]? selected, CancellationToken cancellationToken)
    {
        var builder = new DesignMatrixBuilder(Design.RowToCell.Length).Intercept();
        // The intercept is always first and independent on nonempty support. Use a generated
        // index rather than a display label, which can repeat or contain separators.
        for (var j = 1; j < (selected?.Length ?? Design.Columns.Count + _scoreColumns.Length); j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = selected?[j] ?? j;
            builder.Continuous<double>($"column{candidate}", GetColumn(candidate));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return builder.Build();
    }
}
