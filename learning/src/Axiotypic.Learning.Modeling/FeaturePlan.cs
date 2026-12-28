// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Learning.Modeling;

/// <summary>A reusable description of predictors. Fit it separately on each training split.</summary>
public sealed class FeaturePlan
{
    private readonly Feature[] _features;

    internal FeaturePlan(Feature[] features)
    {
        _features = [.. features];
        Inputs = FrameSchema.Create([.. _features.Select(feature => feature.Source)]);
    }

    /// <summary>Gets the required predictors in branch order.</summary>
    public FrameSchema Inputs { get; }

    /// <summary>Learns the preparation steps and the design schema from these training rows only.</summary>
    /// <param name="train">A nonempty frame. Extra columns are allowed.</param>
    /// <param name="target">Optional finite response to check and exclude from the predictors.</param>
    /// <param name="splitKey">Optional column reserved for splitting. It must differ from the target and predictors.</param>
    /// <remarks>The plan neither splits the rows nor fits an estimator. Only the predictors are needed at transform time.</remarks>
    /// <exception cref="ArgumentException">A column is missing, ambiguous or of the wrong type, two roles share a name,
    /// or training values or levels do not meet a branch's requirements.</exception>
    /// <exception cref="OverflowException">The requested scaling cannot be represented.</exception>
    public FittedFeaturePlan Fit(IReadOnlyDataFrame train, ColumnRef<double>? target = null, ColumnRef? splitKey = null)
    {
        ArgumentNullException.ThrowIfNull(train);
        if (target is not null && target.Name == splitKey?.Name)
        {
            throw new ArgumentException($"The target '{target.Name}' cannot also be the split key.", nameof(splitKey));
        }

        var index = new FrameColumnIndex(train);
        ArgumentOutOfRangeException.ThrowIfZero(index.RowCount, nameof(train));
        foreach (var field in Inputs.Fields)
        {
            if (field.Name == target?.Name || field.Name == splitKey?.Name)
            {
                throw new ArgumentException($"Predictor '{field.Name}' cannot also be a target or split key.", nameof(train));
            }

            index.Require(field, nameof(train));
        }

        if (splitKey is not null)
        {
            index.Require(splitKey, nameof(train));
        }

        if (target is not null)
        {
            var response = index.Values(target);
            for (var row = 0; row < response.Length; row++)
            {
                if (!double.IsFinite(response[row]))
                {
                    throw new ArgumentException($"Target '{target.Name}' must be finite at row {row}.", nameof(train));
                }
            }
        }

        var builder = new DesignMatrixBuilder(index.RowCount);
        var fitted = Array.ConvertAll(_features, feature => feature.Fit(index, builder));
        return new(builder.BuildSchema(), fitted);
    }
}
