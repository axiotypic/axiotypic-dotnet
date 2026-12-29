// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The candidate recipes, numerical rank decision and independent columns of a table.</summary>
public sealed class TableBasis
{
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
