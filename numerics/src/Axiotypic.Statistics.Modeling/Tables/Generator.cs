// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>A nonempty set of axes that specifies a hierarchical table interaction.</summary>
public sealed class Generator
{
    private Generator(ImmutableArray<TableAxis> axes) => Axes = axes;

    /// <summary>Gets the axes in ordinal name order. Bound terms follow the table's order instead.</summary>
    public IReadOnlyList<TableAxis> Axes { get; }

    /// <summary>Combines repeated axes with the same keys and ignores display labels.</summary>
    public static Generator Of(params TableAxis[] axes)
    {
        ArgumentNullException.ThrowIfNull(axes);
        ArgumentOutOfRangeException.ThrowIfZero(axes.Length, nameof(axes));
        var distinct = new SortedDictionary<string, TableAxis>(StringComparer.Ordinal);
        foreach (var axis in axes)
        {
            ArgumentNullException.ThrowIfNull(axis, nameof(axes));
            if (!distinct.TryAdd(axis.Name, axis) && !axis.SameKeys(distinct[axis.Name]))
                throw new ArgumentException(
                    $"Inconsistent keys for axis '{MessageText.Describe(axis.Name)}'.", nameof(axes));
        }

        return new Generator([.. distinct.Values]);
    }

    // Both inputs have distinct names in ordinal order. Key agreement is checked before containment.
    internal bool Contains(Generator other)
    {
        var next = 0;
        for (var i = 0; i < Axes.Count; i++)
        {
            if (Axes[i].Name == other.Axes[next].Name && ++next == other.Axes.Count)
                return true;
        }

        return false;
    }
}
