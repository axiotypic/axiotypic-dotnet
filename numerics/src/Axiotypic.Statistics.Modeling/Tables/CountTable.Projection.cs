// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Tables;

public sealed partial class CountTable
{
    private readonly int[] _originalCells;
    private readonly int[] _sourceRows;

    /// <summary>Gets the axis order before the first projection or permutation.</summary>
    public IReadOnlyList<TableAxis> OriginalAxes { get; }

    /// <summary>Maps each original flat index, including exclusions, to a current cell.</summary>
    public ReadOnlySpan<int> OriginalCellMap => _originalCells;

    /// <summary>Maps each input frame row to a current cell. Empty for dense input.</summary>
    public ReadOnlySpan<int> SourceRowMap => _sourceRows;

    /// <summary>Returns a copy of the marginal counts in the requested axis order. No axes gives the grand total.</summary>
    /// <remarks>
    /// Keeping the site axis of a site-by-outcome table gives one total per site, summed over outcomes.
    /// Use <see cref="Project"/> to retain the axes, support and mappings as well as the counts.
    /// </remarks>
    public long[] Margin(params TableAxis[] kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        return MarginWithPositions(kept, out _);
    }

    // Some callers need the cell mapping without the cost of computing the totals.
    internal (int[] Positions, int Length) MarginShape(IReadOnlyList<TableAxis> kept, string parameter)
    {
        if (kept.Count == 0)
            return ([], 1);

        var positions = _layout.Varying(_layout.Resolve(kept, parameter));
        var length = 1;
        foreach (var position in positions)
            length = checked(length * Axes[position].LevelCount);
        return (positions, length);
    }

    internal long[] MarginWithPositions(IReadOnlyList<TableAxis> kept, out int[] positions)
    {
        (positions, var length) = MarginShape(kept, nameof(kept));
        if (length == 1)
            return [Total];

        var counts = new long[length];
        for (var i = 0; i < _counts.Length; i++)
        {
            var cell = _layout.IndexOn(i, positions);
            counts[cell] = checked(counts[cell] + _counts[i]);
        }

        return counts;
    }

    /// <summary>Retains one or more axes in the requested order, summing over all other axes.</summary>
    /// <remarks>Retains the table's labels. A projected cell is possible if at least one contributing cell is possible.</remarks>
    public CountTable Project(params TableAxis[] kept)
    {
        ArgumentNullException.ThrowIfNull(kept);
        ArgumentOutOfRangeException.ThrowIfZero(kept.Length, nameof(kept));
        return Transform(kept, nameof(kept));
    }

    private CountTable Transform(TableAxis[] axes, string parameter)
    {
        var positions = _layout.Resolve(axes, parameter);
        // A selector identifies an axis. Keep the table's own axes, including their labels.
        var target = new TableLayout(Array.ConvertAll(positions, i => Axes[i]), _layout.Size);
        var varying = _layout.Varying(positions);
        var counts = new long[target.Size];
        var allowed = new bool[target.Size];
        var destinations = new int[_counts.Length];
        for (var i = 0; i < _counts.Length; i++)
        {
            var cell = _layout.IndexOn(i, varying);
            destinations[i] = cell;
            allowed[cell] |= Support[i];
            counts[cell] = checked(counts[cell] + _counts[i]);
        }

        int[] Remap(int[] indices) => Array.ConvertAll(indices, i => destinations[i]);
        return new CountTable(target, counts, new CellMask(allowed), Remap(_sourceRows), OriginalAxes, Remap(_originalCells));
    }

    /// <summary>Permutes every axis once, preserving labels and the original cell and frame row mappings.</summary>
    public CountTable Reorder(params TableAxis[] axes)
    {
        ArgumentNullException.ThrowIfNull(axes);
        ArgumentOutOfRangeException.ThrowIfNotEqual(axes.Length, Axes.Count, nameof(axes));
        return Transform(axes, nameof(axes));
    }
}
