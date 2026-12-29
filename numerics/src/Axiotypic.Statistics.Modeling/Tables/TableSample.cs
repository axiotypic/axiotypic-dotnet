// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>The support and conditioning information for one count table and sampling plan.</summary>
/// <remarks>
/// A stratum groups the cells that share a fixed total. An empty stratum has at least one
/// possible cell but no observations, so dividing the counts by the total would divide by zero.
/// A stratum with no possible cells lies outside <see cref="StratumSupport"/> and does not count
/// as empty. With Poisson sampling there are no fixed strata and every possible cell is active.
/// </remarks>
public sealed class TableSample
{
    private readonly long[] _totals;
    private readonly int[] _strata;
    private readonly int[] _active;

    internal TableSample(CountTable table, SamplingKind kind, int[] positions)
    {
        Table = table;
        Kind = kind;
        var axes = Array.ConvertAll(positions, i => table.Axes[i]);
        FixedAxes = ImmutableCollectionsMarshal.AsImmutableArray(axes);
        var varying = table.Layout.Varying(positions);
        var size = kind == SamplingKind.Poisson ? 0 : 1;
        foreach (var axis in axes)
            size = checked(size * axis.LevelCount);

        var totals = new long[size];
        var possible = new bool[size];
        var strata = new int[table.Counts.Length];
        for (var cell = 0; cell < strata.Length; cell++)
        {
            strata[cell] = -1;
            if (size == 0 || !table.Support[cell])
                continue;

            var stratum = table.Layout.IndexOn(cell, varying);
            strata[cell] = stratum;
            possible[stratum] = true;
            totals[stratum] = checked(totals[stratum] + table.Counts[cell]);
        }

        _active = Enumerable.Range(0, strata.Length).Where(cell =>
            size == 0 ? table.Support[cell] : strata[cell] >= 0 && totals[strata[cell]] > 0).ToArray();
        _strata = strata;
        _totals = totals;
        StratumSupport = new CellMask(possible);
    }

    /// <summary>Gets the original table, without dropping any rows.</summary>
    public CountTable Table { get; }

    /// <summary>Gets the experiment that determines the active cells.</summary>
    public SamplingKind Kind { get; }

    /// <summary>Gets the conditioning axes in table order.</summary>
    public IReadOnlyList<TableAxis> FixedAxes { get; }

    /// <summary>Gets all declared totals in dense profile order, including zeros. Empty for Poisson.</summary>
    public ReadOnlySpan<long> FixedTotals => _totals;

    /// <summary>Gets whether each profile contains a legal cell. A possible zero-total profile is empty.</summary>
    public CellMask StratumSupport { get; }

    /// <summary>Gets the fixed profile of each cell, or −1 for a structural cell or a Poisson observation.</summary>
    public ReadOnlySpan<int> StratumByCell => _strata;

    /// <summary>Gets the positions of legal cells outside empty fixed profiles, including possible observed zeros.</summary>
    public ReadOnlySpan<int> ActiveCells => _active;

    /// <summary>Returns true for a stratum with at least one possible cell and a fixed total of zero.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The stratum is outside the fixed totals. Poisson has none.</exception>
    public bool IsEmptyStratum(int stratum)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stratum);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(stratum, _totals.Length);
        return StratumSupport[stratum] && _totals[stratum] == 0;
    }
}
