// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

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

    /// <summary>Returns a plan that learns the features and fits ridge on the same training rows.</summary>
    /// <remarks>Ridge supplies the intercept. The plan leaves the encoded columns in branch order.</remarks>
    public FrameRidgePlan Then(RidgeRegressor regressor)
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new(this, regressor);
    }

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
        var index = Bind(train, target, splitKey, nameof(train), out _);
        var builder = new DesignMatrixBuilder(index.RowCount);
        var fitted = FitBranches(index, builder, null, default);
        return new(builder.BuildSchema(), fitted);
    }

    internal FrameColumnIndex Bind(IReadOnlyDataFrame train, ColumnRef<double>? target, ColumnRef? splitKey,
        string parameterName, out ReadOnlySpan<double> response, ReadOnlySeries[]? predictors = null)
    {
        ArgumentNullException.ThrowIfNull(train, parameterName);
        if (target is not null && target.Name == splitKey?.Name)
        {
            throw new ArgumentException($"The target '{target.Name}' cannot also be the split key.", nameof(splitKey));
        }

        var index = new FrameColumnIndex(train);
        ArgumentOutOfRangeException.ThrowIfZero(index.RowCount, parameterName);
        for (var i = 0; i < Inputs.Fields.Count; i++)
        {
            var field = Inputs.Fields[i];
            if (field.Name == target?.Name || field.Name == splitKey?.Name)
            {
                throw new ArgumentException($"Predictor '{field.Name}' cannot also be a target or split key.", parameterName);
            }

            var position = index.Require(field, parameterName);
            if (predictors is not null)
            {
                predictors[i] = DataFrameExtensions.View(index, position);
            }
        }

        if (splitKey is not null)
        {
            index.Require(splitKey, parameterName);
        }

        response = default;
        if (target is not null)
        {
            response = index.Values(target, parameterName);
            for (var row = 0; row < response.Length; row++)
            {
                if (!double.IsFinite(response[row]))
                {
                    throw new ArgumentException($"Target '{target.Name}' must be finite at row {row}.", parameterName);
                }
            }
        }

        return index;
    }

    internal FittedFeature[] FitBranches(FrameColumnIndex index, DesignMatrixBuilder builder, int[]? sourceRows,
        CancellationToken cancellationToken) =>
        Array.ConvertAll(_features, feature =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return feature.Fit(index, builder, sourceRows);
        });
}
