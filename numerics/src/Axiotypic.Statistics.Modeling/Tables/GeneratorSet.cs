// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>The maximal interactions requested by a caller, before conditioning on fixed totals.</summary>
/// <remarks>
/// A generator is maximal when no larger requested set contains it. For example, a request
/// for site, outcome and their interaction needs just the generator for the pair. A hierarchical
/// model includes both main effects automatically.
/// </remarks>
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
                    throw new ArgumentException(
                        $"Inconsistent keys for axis '{MessageText.Describe(axis.Name)}'.", nameof(generators));
            }

            ordered.Add(generator);
        }

        var maximal = new List<Generator>();
        var containing = new Dictionary<string, List<Generator>>(StringComparer.Ordinal);
        foreach (var generator in ordered)
        {
            if (Covered(generator, containing))
                continue;

            maximal.Add(generator);
            foreach (var axis in generator.Axes)
            {
                if (!containing.TryGetValue(axis.Name, out var matches))
                    containing.Add(axis.Name, matches = []);
                matches.Add(generator);
            }
        }

        return new GeneratorSet([.. maximal]);
    }

    // A superset must contain every axis. Search only the shortest list of possible matches.
    private static bool Covered(Generator generator, Dictionary<string, List<Generator>> containing)
    {
        if (!containing.TryGetValue(generator.Axes[0].Name, out var candidates))
            return false;
        for (var i = 1; i < generator.Axes.Count; i++)
        {
            if (!containing.TryGetValue(generator.Axes[i].Name, out var matches))
                return false;
            if (matches.Count < candidates.Count)
                candidates = matches;
        }

        // Duplicates are already gone and larger sets precede smaller ones in each list.
        foreach (var other in candidates)
        {
            if (other.Axes.Count == generator.Axes.Count)
                break;
            if (other.Contains(generator))
                return true;
        }

        return false;
    }

    private static int Compare(Generator left, Generator right)
    {
        var order = right.Axes.Count.CompareTo(left.Axes.Count);
        for (var i = 0; order == 0 && i < left.Axes.Count; i++)
            order = string.CompareOrdinal(left.Axes[i].Name, right.Axes[i].Name);
        return order;
    }
}
