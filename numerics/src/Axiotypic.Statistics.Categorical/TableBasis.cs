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
    private readonly ScoreTerms.Column[] _scores;
    private readonly bool _centered;

    internal TableBasis(TableDesign design, double tolerance, CancellationToken cancellationToken,
        ScoreTerms.Column[]? columns = null, ReadOnlySpan<ScoreTerms> scores = default)
    {
        Design = design;
        Scores = ImmutableArray.Create(scores);
        _scores = columns ?? [];
        _centered = Array.Exists(_scores, score => score.Centered);
        var full = Build(null, cancellationToken);
        var working = _centered ? Build(null, cancellationToken, centered: true) : full;
        cancellationToken.ThrowIfCancellationRequested();
        var rank = DesignRank.Find(working, tolerance);
        ColumnRank = _centered ? rank.OnOriginalSchema(full.Schema, ToFitted) : rank;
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
        FittingMatrix = !_centered ? Matrix : ColumnRank.Rank == full.ColumnCount
            ? working : Build(_basisToCandidate, cancellationToken, centered: true);
    }

    /// <summary>Gets the categorical recipes, coding, counts and cell maps. Additional score columns follow these recipes
    /// in <see cref="ColumnRank"/>.</summary>
    public TableDesign Design { get; }

    /// <summary>Gets the fixed score terms after the columns of <see cref="Design"/>, in the order supplied.</summary>
    public IReadOnlyList<ScoreTerms> Scores { get; }

    /// <summary>Gets the rank, effective tolerance and alias decisions. Test estimability on this original schema.</summary>
    public DesignRank ColumnRank { get; }

    /// <summary>Gets the independent design in active row order.</summary>
    public DesignMatrix Matrix { get; }

    /// <summary>Gets the original recipe index of each fitted column.</summary>
    public ReadOnlySpan<int> BasisToCandidate => _basisToCandidate;

    /// <summary>Gets the fitted position of each candidate, or −1 for a dependent column.</summary>
    public ReadOnlySpan<int> CandidateToBasis => _candidateToBasis;

    internal bool HasScores => _scores.Length != 0;

    internal DesignMatrix FittingMatrix { get; }

    private double[] ToFitted(ReadOnlySpan<double> row)
    {
        var result = row.ToArray();
        for (var k = 0; k < _scores.Length; k++)
        {
            var j = Design.Columns.Count + k;
            result[j] = _scores[k].Transform(Design, row, j);
        }
        return result;
    }

    /// <summary>Returns a new vector for a candidate in active row order, including any score or aliased column.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the candidate columns.</exception>
    public double[] GetColumn(int candidate)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(candidate);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(candidate, CandidateToBasis.Length);
        return GetColumn(candidate, centered: false);
    }

    internal double[] GetColumn(int column, bool centered)
    {
        if (column < Design.Columns.Count)
            return Design.GetColumn(column);

        var index = column - Design.Columns.Count;
        var values = new double[Design.RowToCell.Length];
        for (var row = 0; row < values.Length; row++)
            values[row] = _scores[index].Evaluate(Design.RowToCell[row], centered).High;
        return values;
    }

    /// <summary>States weighted sums of the logs of fitted counts as a contrast of the coefficients.</summary>
    /// <param name="cells">Positions in the full table, with the last axis varying fastest. A position can repeat.</param>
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
    public Contrast Contrast(ReadOnlySpan<int> cells, ReadOnlySpan<double> weights) => BuildContrast(cells, weights, []);

    // SamplingInference includes offsets in log means. Use the same combined weights for offsets and coefficients.
    internal Contrast BuildContrast(ReadOnlySpan<int> cells, ReadOnlySpan<double> weights, Span<DoubleDouble> offsets)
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
        var sums = new double[CandidateToBasis.Length];
        var groups = new CellWeights(cells);
        var distinct = groups.Cells;
        var combined = new DoubleDouble[distinct.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            groups.Sum(weights.Slice(i * cells.Length, cells.Length), combined);
            if (!offsets.IsEmpty && Design.Spec.Offset is { } offset)
            {
                for (var j = 0; j < distinct.Length; j++)
                    offsets[i] += combined[j] * offset.Values[distinct[j]];
            }

            for (var column = 0; column < Design.Columns.Count; column++)
            {
                DoubleDouble sum = 0;
                var size = 0.0;
                for (var j = 0; j < distinct.Length; j++)
                {
                    var term = combined[j] * Design.EvaluateCell(distinct[j], column);
                    sum += term;
                    size += Math.Abs(term.High);
                }

                var allowance = Rounding * size;
                // The sum of absolute weights can overflow even when the signed sum is finite.
                if (double.IsPositiveInfinity(size))
                {
                    allowance = 0;
                    for (var j = 0; j < distinct.Length; j++)
                        allowance += Rounding * Math.Abs(combined[j].High * Design.EvaluateCell(distinct[j], column));
                }
                sums[column] = Math.Abs(sum.High) <= allowance ? 0 : sum.High;
            }

            // Unit steps in both scores give a difference of one even when the four products are trillions.
            // Accumulate the weighted scores with extra precision and keep the difference at its own scale.
            var fitted = _centered ? (double[])sums.Clone() : null;
            for (var k = 0; k < _scores.Length; k++)
            {
                DoubleDouble sum = 0, centered = 0;
                for (var j = 0; j < distinct.Length; j++)
                {
                    sum += combined[j] * _scores[k].Evaluate(distinct[j]);
                    if (_scores[k].Centered)
                        centered += combined[j] * _scores[k].Evaluate(distinct[j], centered: true);
                }
                sums[Design.Columns.Count + k] = sum.High;
                if (fitted is not null)
                    fitted[Design.Columns.Count + k] = _scores[k].Centered ? centered.High : sum.High;
            }

            rows[i] = fitted is null ? LinearFunction.Linear(ColumnRank.Schema, sums, $"Sum {i}")
                : LinearFunction.WithFittedRow(ColumnRank.Schema, sums, $"Sum {i}", fitted);
        }

        return LinearFunction.Stack(rows);
    }

    /// <summary>Gets the weights of each row of a contrast on the independent columns alone, one row after the other.</summary>
    /// <param name="contrast">The contrast.</param>
    /// <param name="parameter">The parameter through which the caller of the public member gave it.</param>
    internal double[] Project(Contrast contrast, string parameter) =>
        ColumnSpace.Project(ColumnRank, contrast, parameter, "Basis.ColumnRank", "table");

    /// <summary>Gets one row of a contrast on the schema of this basis. The other basis has the same columns for other cells, and
    /// the contrast is on the schema of either.</summary>
    /// <remarks>The origins of the scores do not depend on the cells, so the row keeps its extra precision.</remarks>
    internal Contrast Rebind(TableBasis other, Contrast contrast, int row)
    {
        var source = contrast.Schema == ColumnRank.Schema ? ColumnRank : other.ColumnRank;
        return LinearFunction.WithFittedRow(ColumnRank.Schema, contrast.RowSpan(row), contrast.Labels[row],
            source.FittedRow(contrast, row).ToArray());
    }

    private DesignMatrix Build(int[]? selected, CancellationToken cancellationToken, bool centered = false)
    {
        var builder = new DesignMatrixBuilder(Design.RowToCell.Length).Intercept();
        // The intercept is always first and independent on nonempty support. Use a generated
        // index rather than a display label, which can repeat or contain separators.
        for (var j = 1; j < (selected?.Length ?? (Design.Columns.Count + _scores.Length)); j++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = selected?[j] ?? j;
            builder.Continuous<double>($"column{candidate}", GetColumn(candidate, centered));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return builder.Build();
    }
}
