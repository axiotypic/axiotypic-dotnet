// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A prediction-only local design with a mix of fitted and previously unseen group keys.</summary>
/// <remarks>
/// For a school already in the fit, prediction uses its fitted deviations. For a
/// new school, each joint draw supplies fresh deviations from the group distribution.
/// Two future pupils at that same new school share those deviations within a draw.
/// Use distinct keys for different schools.
/// </remarks>
public abstract class PredictiveGroup
{
    private protected PredictiveGroup(GroupEffect effect, DesignMatrix design, GroupIndex groups)
    {
        groups.ValidateRows(design);
        Effect = effect;
        Design = design;
        Groups = groups;
    }

    /// <summary>Gets the source of the fitted deviations and population distribution.</summary>
    public GroupEffect Effect { get; }
    /// <summary>Gets the transformed local prediction rows.</summary>
    public DesignMatrix Design { get; }
    /// <summary>Gets the prediction dimension. New keys follow the entire fitted dimension, including unused levels.</summary>
    public GroupIndex Groups { get; }

    internal abstract GroupEffect Bind(PredictionLayout layout, ReadOnlySpan<PredictiveGroup> previous, string parameter);
}

internal sealed class PredictiveGroup<T>(GroupEffect effect, DesignMatrix design, GroupIndex<T> groups)
    : PredictiveGroup(effect, design, groups) where T : notnull, IEquatable<T>
{
    internal override GroupEffect Bind(PredictionLayout layout, ReadOnlySpan<PredictiveGroup> previous, string parameter)
    {
        var mapped = (GroupIndex<T>)Groups;
        foreach (var other in previous)
        {
            if (other.Groups.Name != Groups.Name)
            {
                continue;
            }

            // Two independently extended dimensions can have equal codes for different new keys.
            if (other.Groups is not GroupIndex<T> earlier || earlier.RowCount != Groups.RowCount)
            {
                throw new ArgumentException($"Conflicting prediction groups for '{Groups.Name}'.", parameter);
            }

            for (var i = 0; i < mapped.RowCount; i++)
            {
                if (mapped.Levels.IndexOf(earlier.Keys[earlier.Codes[i]]) != mapped.Codes[i])
                {
                    throw new ArgumentException($"Conflicting prediction keys for '{Groups.Name}' at row {i}.", parameter);
                }
            }
        }

        var fitted = Effect.Block.Groups.Count;
        if (mapped.Count == fitted)
        {
            return Effect.ForRows(Design, Groups);
        }

        var starts = layout.Allocate(Effect, mapped);
        return Effect.Extend(Design, Groups, starts);
    }
}

// One slot per new key and coefficient, shared by all outcomes using the same fitted
// effect. Entries are immutable so failed declarations cannot change the replay order.
internal sealed class PredictionLayout
{
    private readonly Dictionary<IReadOnlyList<Expr>, (object Levels, int[] Starts)> _blocks;

    internal PredictionLayout(PredictionLayout? previous = null)
    {
        _blocks = previous is null ? [] : new(previous._blocks);
        Count = previous?.Count ?? 0;
    }

    internal int Count { get; private set; }

    internal int[] Allocate<T>(GroupEffect effect, GroupIndex<T> mapped) where T : notnull, IEquatable<T>
    {
        var fitted = (GroupIndex<T>)effect.Block.Groups;
        var fresh = mapped.Keys.Skip(fitted.Count).ToArray();
        var levels = fitted.Levels;
        int[] existing = [];
        if (_blocks.TryGetValue(effect.Effects, out var block))
        {
            levels = (CategoryLookup<T>)block.Levels;
            existing = block.Starts;
        }

        levels = levels.Extend(fresh);
        var starts = new int[levels.Keys.Count - fitted.Count];
        existing.CopyTo(starts, 0);
        for (var i = existing.Length; i < starts.Length; i++)
        {
            starts[i] = Count;
            Count = checked(Count + effect.Effects.Count);
        }

        _blocks[effect.Effects] = (levels, starts);
        return Array.ConvertAll(fresh, key => starts[levels.IndexOf(key) - fitted.Count]);
    }
}
