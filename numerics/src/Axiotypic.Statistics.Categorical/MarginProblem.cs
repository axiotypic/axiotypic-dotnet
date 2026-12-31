// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The marginal totals that determine a hierarchical log-linear model, without the cells behind them.</summary>
/// <remarks>
/// A margin requests the interaction of its axes and all lower terms. An axis in no margin adds no parameter.
/// </remarks>
public sealed class MarginProblem
{
    // For each margin, the stride in the full table and the number of levels of each axis with more than one level.
    private readonly (int Stride, int Levels)[][] _layouts;

    private MarginProblem(ImmutableArray<TableAxis> axes, ImmutableArray<CountTable> margins, (int, int)[][] layouts,
        CellMask support, int possibleCells, Offset? offset)
    {
        Axes = axes;
        Margins = margins;
        _layouts = layouts;
        Support = support;
        PossibleCells = possibleCells;
        Offset = offset;
        NeedsOffsetReduction = offset is not null && MatrixConstraints.NeedsReduction(offset.Values, support);
    }

    /// <summary>Gets the axes of the full table. The last one varies fastest.</summary>
    public IReadOnlyList<TableAxis> Axes { get; }

    /// <summary>Gets the margins in the order of the request, which is also the order of each sweep.</summary>
    public IReadOnlyList<CountTable> Margins { get; }

    /// <summary>Gets the possible cells of the full table. A cell is possible only if every margin also allows it.</summary>
    public CellMask Support { get; }

    /// <summary>Gets the fixed contributions to the log means in full table order, or null for no offset.</summary>
    public Offset? Offset { get; }

    internal int PossibleCells { get; }

    internal bool NeedsOffsetReduction { get; }

    /// <summary>Describes a model by its margins.</summary>
    /// <param name="axes">The axes of the full table. The last one varies fastest.</param>
    /// <param name="margins">At least one table of totals, each over some of the axes, in any order.
    /// <see cref="CountTable.Project"/> makes one from a full table.</param>
    /// <param name="support">The possible cells of the full table, or null if only the margins exclude cells.</param>
    /// <param name="offset">One finite value for each cell of the full table, on the log scale, or null for none.</param>
    /// <param name="maxCells">The largest full table to accept.</param>
    /// <remarks>
    /// <para>
    /// This checks the shapes. <see cref="Ipf.Fit(MarginProblem)"/> checks whether the totals agree with each other, and reports
    /// a disagreement as a result, because it is a fault in the data.
    /// </para>
    /// <para>
    /// If a design fixed a total at zero, exclude its cells in <paramref name="support"/>. A total of zero with possible cells
    /// has no finite fit.
    /// </para>
    /// <para>
    /// To keep the associations of another table, give the logs of its cells as the offset. The fit can subtract a common
    /// value within each slice of a margin to preserve small differences in large offsets.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">An axis is missing or repeated, a margin is missing or has an axis or levels that
    /// the full table does not have, or an offset is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There are no axes or no margins, the support or the offset has the wrong
    /// length, or the full table is larger than the limit.</exception>
    /// <exception cref="OverflowException">The number of cells exceeds the range of Int64.</exception>
    public static MarginProblem Create(TableAxis[] axes, CountTable[] margins, CellMask? support = null, Offset? offset = null,
        int maxCells = CountTable.DefaultMaxCells)
    {
        ArgumentNullException.ThrowIfNull(axes);
        ArgumentNullException.ThrowIfNull(margins);
        ArgumentOutOfRangeException.ThrowIfZero(axes.Length, nameof(axes));
        ArgumentOutOfRangeException.ThrowIfZero(margins.Length, nameof(margins));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCells);

        var ownAxes = axes.ToImmutableArray();
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        long size = 1;
        for (var i = 0; i < ownAxes.Length; i++)
        {
            if (ownAxes[i] is null || !positions.TryAdd(ownAxes[i].Name, i))
                throw new ArgumentException("Axes must be present and have distinct names.", nameof(axes));
            size = checked(size * ownAxes[i].LevelCount);
        }

        if (size > Math.Min(maxCells, Array.MaxLength))
        {
            throw new ArgumentOutOfRangeException(nameof(maxCells), maxCells,
                $"The full table has {size} cells. The limit is {Math.Min(maxCells, Array.MaxLength)}.");
        }

        var cells = (int)size;
        if (support is not null)
            ArgumentOutOfRangeException.ThrowIfNotEqual(support.Length, cells, nameof(support));
        if (offset is not null)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(offset.Count, cells, nameof(offset));
            for (var i = 0; i < cells; i++)
            {
                if (!double.IsFinite(offset.Values[i]))
                    throw new ArgumentException($"Expected a finite offset at cell {i}.", nameof(offset));
            }
        }

        var strides = new int[ownAxes.Length];
        var stride = 1;
        for (var i = strides.Length - 1; i >= 0; i--)
        {
            strides[i] = stride;
            stride *= ownAxes[i].LevelCount;
        }

        var ownMargins = margins.ToImmutableArray();
        var layouts = new (int, int)[ownMargins.Length][];
        for (var i = 0; i < layouts.Length; i++)
            layouts[i] = Bind(ownMargins[i], i, ownAxes, positions, strides, nameof(margins));

        var (mask, possible) = Combine(support, ownMargins, layouts, cells);
        return new MarginProblem(ownAxes, ownMargins, layouts, CellMask.Create(mask, maxCells), possible, offset);
    }

    private static (int, int)[] Bind(CountTable margin, int index, ImmutableArray<TableAxis> axes,
        Dictionary<string, int> positions, int[] strides, string parameter)
    {
        if (margin is null)
            throw new ArgumentException($"Margin {index} is missing.", parameter);

        var layout = new List<(int, int)>();
        for (var i = 0; i < margin.Axes.Count; i++)
        {
            var axis = margin.Axes[i];
            if (!positions.TryGetValue(axis.Name, out var position))
                throw new ArgumentException($"Axis {i} of margin {index} is not in the full table.", parameter);
            try
            {
                // This is the public check that two axes of one name have the same keys in the same order.
                _ = Generator.Of(axes[position], axis);
            }
            catch (ArgumentException exception)
            {
                throw new ArgumentException($"Axis {i} of margin {index} has other levels in the full table.", parameter, exception);
            }

            if (axis.LevelCount > 1)
                layout.Add((strides[position], axis.LevelCount));
        }

        return [.. layout];
    }

    private static (bool[] Mask, int Possible) Combine(CellMask? support, ImmutableArray<CountTable> margins,
        (int, int)[][] layouts, int cells)
    {
        var limited = Enumerable.Range(0, margins.Length)
            .Where(i => Enumerable.Range(0, margins[i].Support.Length).Any(cell => !margins[i].Support[cell])).ToArray();
        var mask = new bool[cells];
        var possible = 0;
        for (var cell = 0; cell < cells; cell++)
        {
            mask[cell] = (support is null || support[cell]) && MarginsAllow(cell);
            if (mask[cell])
                possible++;
        }

        return (mask, possible);

        bool MarginsAllow(int cell)
        {
            foreach (var i in limited)
            {
                if (!margins[i].Support[Locate(layouts[i], cell)])
                    return false;
            }

            return true;
        }
    }

    /// <summary>Gets the position, in the order of a margin, of the total that a cell belongs to.</summary>
    internal int Locate(int margin, int cell) => Locate(_layouts[margin], cell);

    // When the margin keeps the leading axes in order, each total covers one contiguous row of the same length.
    // Removing cells breaks that layout. A one-level axis makes no difference to the strides.
    internal int RowLength(int margin)
    {
        if (PossibleCells != Support.Length)
            return 0;

        var length = PossibleCells;
        foreach (var (stride, levels) in _layouts[margin])
        {
            if (stride * levels != length)
                return 0;
            length = stride;
        }
        return length;
    }

    private static int Locate((int Stride, int Levels)[] layout, int cell)
    {
        var index = 0;
        foreach (var (stride, levels) in layout)
            index = index * levels + cell / stride % levels;
        return index;
    }
}
