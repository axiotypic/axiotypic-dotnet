// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>The last axis has stride one. Validate the full product before reserving any per-cell buffers.</summary>
internal sealed class TableLayout
{
    internal TableLayout(TableAxis[] axes, int maxCells)
    {
        var snapshot = CopyAxes(axes);
        long cells = 1;
        foreach (var axis in snapshot)
            cells = checked(cells * axis.LevelCount);

        CheckSize(cells, maxCells);
        Size = (int)cells;
        Axes = snapshot;
        Strides = new int[snapshot.Length];
        var stride = 1;
        for (var i = snapshot.Length - 1; i >= 0; i--)
        {
            Strides[i] = stride;
            stride = checked(stride * snapshot[i].LevelCount);
        }
    }

    internal IReadOnlyList<TableAxis> Axes { get; }
    internal int[] Strides { get; }
    internal int Size { get; }

    internal static void CheckSize(long cells, int maxCells)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCells);
        var limit = Math.Min(maxCells, Array.MaxLength);
        if (cells > limit)
            throw new ArgumentOutOfRangeException(nameof(maxCells), maxCells,
                $"The full layout needs {cells} cells. The dense limit is {limit}.");
    }

    internal static ImmutableArray<TableAxis> CopyAxes(TableAxis[] axes)
    {
        ArgumentNullException.ThrowIfNull(axes);
        ArgumentOutOfRangeException.ThrowIfZero(axes.Length, nameof(axes));
        // A read-only wrapper would expose the backing array through ICollection.SyncRoot.
        var snapshot = axes.ToImmutableArray();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var axis in snapshot)
        {
            if (axis is null || !names.Add(axis.Name))
                throw new ArgumentException("Axes must be present and have distinct names.", nameof(axes));
        }

        return snapshot;
    }

    internal int[] Resolve(IReadOnlyList<TableAxis> axes, string parameter)
    {
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < Axes.Count; i++)
            positions.Add(Axes[i].Name, i);

        var result = new int[axes.Count];
        for (var i = 0; i < axes.Count; i++)
        {
            var axis = axes[i];
            ArgumentNullException.ThrowIfNull(axis, parameter);
            if (!positions.Remove(axis.Name, out var position) || !axis.SameKeys(Axes[position]))
                throw new ArgumentException(
                    $"Axis '{MessageText.Describe(axis.Name)}' must occur once with the same ordered keys.", parameter);
            result[i] = position;
        }

        return result;
    }

    internal int Level(int cell, int axis) => cell / Strides[axis] % Axes[axis].LevelCount;

    // Singleton axes have coordinate zero. Skip them once, outside the per-cell indexing loop.
    internal int[] Varying(int[] positions) => Array.FindAll(positions, i => Axes[i].LevelCount > 1);

    // The empty selection identifies a single grand total. A subset cannot exceed the validated full size.
    internal int IndexOn(int cell, int[] positions)
    {
        var index = 0;
        foreach (var axis in positions)
            index = index * Axes[axis].LevelCount + Level(cell, axis);
        return index;
    }
}
