// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling.Tables;

/// <summary>The support and conditioning information for one count table and sampling plan.</summary>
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
        FixedAxes = Array.AsReadOnly(axes);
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

            var stratum = table.Layout.IndexOn(cell, positions);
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

    /// <summary>Tests for an empty sample whose conditional probabilities are undefined.</summary>
    public bool IsEmptyStratum(int stratum) => StratumSupport[stratum] && FixedTotals[stratum] == 0;
}
