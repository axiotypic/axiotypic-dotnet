// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>A local design and group map for conditional predictions.</summary>
/// <remarks>
/// Use <see cref="FittedGroupEffects.ForRows"/> to pair the local predictors with group keys. Pass
/// one mapping per fitted block to <see cref="MixedModelFit.PredictMean"/>. Keep the same observation
/// order for the population rows and every local design.
/// </remarks>
public sealed class GroupPredictionRows
{
    internal GroupPredictionRows(FittedGroupEffects effects, DesignMatrix design, GroupIndex groups)
        => (Effects, Design, Groups) = (effects, design, groups);

    /// <summary>Gets the source of the conditional modes.</summary>
    public FittedGroupEffects Effects { get; }
    /// <summary>Gets the transformed local rows.</summary>
    public DesignMatrix Design { get; }
    /// <summary>Gets the mapped group for each row.</summary>
    public GroupIndex Groups { get; }

    internal void CheckSharedInputs(DesignMatrix other)
    {
        Groups.ValidateRows(other);
        foreach (var input in Design.Schema.Inputs)
        {
            if (!other.Schema.Inputs.Any(x => x.Name == input.Name))
            {
                continue;
            }

            var local = Design.Schema.Term(input.Name).ColumnIndices[0];
            var shared = other.Schema.Term(input.Name).ColumnIndices[0];
            for (var i = 0; i < Design.RowCount; i++)
            {
                if (!Design[i, local].Equals(other[i, shared]))
                {
                    throw new ArgumentException(
                        $"Inconsistent prediction rows for '{MessageText.Describe(input.Name)}' at row {i}.");
                }
            }
        }
    }
}
