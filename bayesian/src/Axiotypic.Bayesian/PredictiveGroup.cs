// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>A prediction-only local design with a mix of fitted and previously unseen group keys.</summary>
public abstract class PredictiveGroup
{
    private protected PredictiveGroup(GroupEffect effect, DesignMatrix design, GroupIndex groups)
    {
        if (design.Schema != effect.Block.Design.Schema || design.RowCount != groups.RowCount)
        {
            throw new ArgumentException("Use the fitted local schema and one group per prediction row.");
        }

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

    internal abstract GroupEffect Bind(PredictionLayout layout, ReadOnlySpan<PredictiveGroup> previous);
}

internal sealed class PredictiveGroup<T>(GroupEffect effect, DesignMatrix design, GroupIndex<T> groups)
    : PredictiveGroup(effect, design, groups) where T : notnull, IEquatable<T>
{
    internal override GroupEffect Bind(PredictionLayout layout, ReadOnlySpan<PredictiveGroup> previous)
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
                throw new ArgumentException("Conflicting prediction group dimensions.");
            }

            for (var i = 0; i < mapped.RowCount; i++)
            {
                if (mapped.Levels.IndexOf(earlier.Keys[earlier.Codes[i]]) != mapped.Codes[i])
                {
                    throw new ArgumentException($"Conflicting prediction keys for '{Groups.Name}' at row {i}.");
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

public sealed partial class GroupEffect
{
    /// <summary>Maps a snapshot of future keys and opts into simulation for unseen groups.</summary>
    /// <remarks>Only for OutcomeWithNewGroups. Use ForRows for strict fitted-key prediction.</remarks>
    public PredictiveGroup ForPrediction<T>(DesignMatrix design, ReadOnlySpan<T> keys)
        where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(design);
        if (Block.Groups is not GroupIndex<T> fitted)
        {
            throw new ArgumentException("Use the training group key type.", nameof(keys));
        }

        return new PredictiveGroup<T>(this, design, fitted.MapIncludingNew(keys));
    }

    // The fitted and predictive paths both apply diag(scale) L z in local column order.
    internal static Expr Transform(int i, Expr[] standard, Expr[] scales, CholeskyExpr? factor)
    {
        var value = standard[i];
        if (factor is not null)
        {
            value *= factor[i, i];
            for (var j = 0; j < i; j++)
            {
                value += factor[i, j] * standard[j];
            }
        }

        return scales[i] * value;
    }

    internal GroupEffect Extend(DesignMatrix design, GroupIndex groups, int[] starts)
    {
        var standard = new Expr[Effects.Count];
        var combined = new Expr[Effects.Count];
        var dimension = Dimension.ForGroups(groups);
        for (var j = 0; j < Effects.Count; j++)
        {
            var column = j;
            var slots = Array.ConvertAll(starts, start => start + column);
            standard[j] = new Expr(Operation.PredictiveNormal, slots.Length, indices: slots, owner: Contribution.Owner);
            var added = Transform(j, standard, _scales, _factor);
            combined[j] = new Expr(Operation.Concat, groups.Count, Effects[j], added, dimension: dimension);
        }

        return new GroupEffect(Block, design, groups, Array.AsReadOnly(combined), _scales, _factor) { IsMapped = true };
    }
}

public sealed partial class Model
{
    private PredictionLayout? _predictionLayout;

    /// <summary>Declares a future outcome with a prediction mapping for each varying block.</summary>
    /// <remarks>
    /// Call PredictExpectedResponseWithNewGroups for conditional means or Simulate for replicated observations.
    /// One new deviation vector is shared by matching keys within each fitted effect and joint draw.
    /// </remarks>
    public void OutcomeWithNewGroups(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        ReadOnlySpan<PredictiveGroup> varying, Offset? offset = null, ReadOnlySpan<int> trials = default,
        Expr? standardDeviation = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (varying.IsEmpty || varying.Length != spec.Varying.Count)
        {
            throw new ArgumentException("Supply one prediction mapping per varying block.", nameof(varying));
        }

        var layout = new PredictionLayout(_predictionLayout);
        var effects = new GroupEffect[varying.Length];
        for (var i = 0; i < varying.Length; i++)
        {
            var mapping = varying[i];
            if (mapping is null || mapping.Effect.Block != spec.Varying[i] || mapping.Effect.Contribution.Owner != _owner)
            {
                throw new ArgumentException($"Mismatched model or block at position {i}.", nameof(varying));
            }

            effects[i] = mapping.Bind(layout, varying[..i]);
        }

        RegressionOutcome(name, spec, rows, coefficients, offset, trials, standardDeviation, null, effects, useDrawStream: true);
        _predictionLayout = layout;
    }

    /// <summary>Draws deviations for new groups and returns conditional means without observation noise.</summary>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the density changed since an in-memory <see cref="Posterior"/> was fitted.
    /// </exception>
    public Predictions PredictExpectedResponseWithNewGroups(ParameterDraws source, ulong seed,
        CancellationToken cancellationToken = default)
        => Compile().PredictExpectedResponseWithNewGroups(source, seed, cancellationToken);
}
