// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>An immutable rectangular table of nonnegative counts, including unobserved and excluded cells.</summary>
/// <remarks>The last axis varies fastest. All positions and level indices are zero-based.</remarks>
public sealed partial class CountTable
{
    /// <summary>The default limit on the full rectangular shape, before structural exclusions.</summary>
    public const int DefaultMaxCells = 1_048_576;

    private readonly TableLayout _layout;
    private readonly long[] _counts;

    private CountTable(TableLayout layout, long[] counts, CellMask support, int[]? sourceRows = null,
        IReadOnlyList<TableAxis>? originalAxes = null, int[]? originalCells = null)
    {
        _layout = layout;
        _counts = counts;
        Support = support;
        long total = 0;
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i] < 0 || (counts[i] != 0 && !support[i]))
                throw new ArgumentException($"Cell {i} needs a nonnegative count and must be zero if excluded.", nameof(counts));
            total = checked(total + counts[i]);
        }

        Total = total;
        OriginalAxes = originalAxes ?? layout.Axes;
        _originalCells = originalCells ?? Enumerable.Range(0, layout.Size).ToArray();
        _sourceRows = sourceRows ?? [];
    }

    /// <summary>Copies the dense counts in the declared order. By default every cell is possible.</summary>
    /// <exception cref="OverflowException">The dimension product or grand total exceeds Int64.</exception>
    /// <exception cref="ArgumentException">The shape, support, counts or dense limit are invalid.</exception>
    public static CountTable Create(TableAxis[] axes, long[] counts, CellMask? support = null,
        int maxCells = DefaultMaxCells)
    {
        ArgumentNullException.ThrowIfNull(axes);
        ArgumentNullException.ThrowIfNull(counts);
        var layout = new TableLayout(axes, maxCells);
        ArgumentOutOfRangeException.ThrowIfNotEqual(counts.Length, layout.Size, nameof(counts));
        var mask = CheckSupport(layout, support);
        return new CountTable(layout, (long[])counts.Clone(), mask);
    }

    private static CellMask CheckSupport(TableLayout layout, CellMask? support)
    {
        if (support is null)
            return new CellMask(layout.Size);
        ArgumentOutOfRangeException.ThrowIfNotEqual(support.Length, layout.Size, nameof(support));
        return support;
    }

    internal TableLayout Layout => _layout;

    /// <summary>Gets the axes in storage order.</summary>
    public IReadOnlyList<TableAxis> Axes => _layout.Axes;

    /// <summary>Gets the full count vector, including zeros at excluded positions.</summary>
    public ReadOnlySpan<long> Counts => _counts;

    /// <summary>Gets the checked sum of all counts.</summary>
    public long Total { get; }

    /// <summary>Gets the possible cells, including possible cells with count zero.</summary>
    public CellMask Support { get; }

    /// <summary>Maps one level position per axis to its flat cell index.</summary>
    public int GetIndex(params int[] levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentOutOfRangeException.ThrowIfNotEqual(levels.Length, Axes.Count, nameof(levels));
        var cell = 0;
        for (var i = 0; i < levels.Length; i++)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(levels[i], nameof(levels));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(levels[i], Axes[i].LevelCount, nameof(levels));
            cell += levels[i] * _layout.Strides[i];
        }

        return cell;
    }

    /// <summary>Returns the level positions of one cell in axis order.</summary>
    public int[] GetCoordinates(int cell)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cell);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(cell, _counts.Length);
        var levels = new int[Axes.Count];
        for (var i = 0; i < levels.Length; i++)
            levels[i] = _layout.Level(cell, i);
        return levels;
    }
}
