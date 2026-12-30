// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class GroupEffect
{
    /// <summary>Maps a snapshot of future keys and opts into simulation for unseen groups.</summary>
    /// <remarks>Only for OutcomeWithNewGroups. Use ForRows for strict fitted-key prediction.</remarks>
    /// <exception cref="ArgumentException">
    /// The design has another schema than the fitted local design, or the keys have another type, do not give one group per
    /// row, or include a missing key.
    /// </exception>
    public PredictiveGroup ForPrediction<T>(DesignMatrix design, ReadOnlySpan<T> keys)
        where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(design);
        if (Block.Groups is not GroupIndex<T> fitted)
        {
            throw new ArgumentException("Use the training group key type.", nameof(keys));
        }

        CheckSchema(design);
        if (keys.IsEmpty || keys.Length != design.RowCount)
        {
            throw new ArgumentException($"Supply one key for each of the {design.RowCount} prediction rows.", nameof(keys));
        }

        for (var i = 0; i < keys.Length; i++)
        {
            if (CategorySet.IsMissing(keys[i]))
            {
                throw new ArgumentException($"The key for row {i} is missing.", nameof(keys));
            }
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

        return new GroupEffect(Block, design, groups, Array.AsReadOnly(combined), _standard, _scales, _factor) { IsMapped = true };
    }
}
