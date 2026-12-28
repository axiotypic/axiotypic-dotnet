// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Modeling.Tables;

/// <summary>The maximal interactions requested by a caller, before conditioning on fixed totals.</summary>
public sealed class GeneratorSet
{
    private GeneratorSet(ImmutableArray<Generator> generators) => Generators = generators;

    /// <summary>Gets the distinct maximal sets, largest first, then by ordinal axis names.</summary>
    public IReadOnlyList<Generator> Generators { get; }

    /// <summary>Removes duplicates and subsets. An empty request starts with the intercept alone.</summary>
    public static GeneratorSet Maximal(params Generator[] generators)
    {
        ArgumentNullException.ThrowIfNull(generators);
        var axes = new Dictionary<string, TableAxis>(StringComparer.Ordinal);
        var ordered = new SortedSet<Generator>(Comparer<Generator>.Create(Compare));
        foreach (var generator in generators)
        {
            ArgumentNullException.ThrowIfNull(generator, nameof(generators));
            foreach (var axis in generator.Axes)
            {
                if (!axes.TryAdd(axis.Name, axis) && !axis.SameKeys(axes[axis.Name]))
                    throw new ArgumentException($"Inconsistent keys for axis '{axis.Name}'.", nameof(generators));
            }

            ordered.Add(generator);
        }

        var maximal = new List<Generator>();
        foreach (var generator in ordered)
        {
            // Equal-size duplicates are already gone. Only earlier, larger sets can contain this one.
            if (!maximal.TakeWhile(g => g.Axes.Count > generator.Axes.Count).Any(g => g.Contains(generator)))
                maximal.Add(generator);
        }

        return new GeneratorSet([.. maximal]);
    }

    private static int Compare(Generator left, Generator right)
    {
        var order = right.Axes.Count.CompareTo(left.Axes.Count);
        for (var i = 0; order == 0 && i < left.Axes.Count; i++)
            order = string.CompareOrdinal(left.Axes[i].Name, right.Axes[i].Name);
        return order;
    }
}
