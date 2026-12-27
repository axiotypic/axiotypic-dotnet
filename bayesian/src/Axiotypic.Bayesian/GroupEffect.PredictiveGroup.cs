// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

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
