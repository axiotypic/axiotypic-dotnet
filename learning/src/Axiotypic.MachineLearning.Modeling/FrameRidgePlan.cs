// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>A feature plan followed by ridge regression. Each fit learns both parts from scratch.</summary>
public sealed class FrameRidgePlan
{
    internal FrameRidgePlan(FeaturePlan features, RidgeRegressor regressor) =>
        (Features, Regressor) = (features, regressor);

    /// <summary>Gets the rules for preparing the predictors in coefficient order.</summary>
    public FeaturePlan Features { get; }

    /// <summary>Gets the estimator that supplies the intercept and the penalty.</summary>
    public RidgeRegressor Regressor { get; }

    /// <summary>Learns the features and fits ridge to a separate, finite response.</summary>
    /// <param name="train">The nonempty training frame. Extra columns are ignored.</param>
    /// <param name="target">The response column. A predictor cannot also be the response.</param>
    /// <param name="options">Seed and worker limit for this fit.</param>
    /// <param name="splitKey">An optional column to exclude from the predictors and response. This does not split rows.</param>
    /// <param name="cancellationToken">Stops the operation between branches or during fitting.</param>
    /// <exception cref="ArgumentException">The frame is empty, required columns are incompatible, two roles
    /// share a name, a target is nonfinite or a branch cannot prepare its training values.</exception>
    /// <exception cref="OverflowException">The matrix is too large or scaling or fitting exceeds the numeric range.</exception>
    public FittedFrameRidge Fit(IReadOnlyDataFrame train, ColumnRef<double> target, FitOptions? options = null,
        ColumnRef? splitKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        var index = Features.Bind(train, target, splitKey, nameof(train), out var response);
        return Fit(index, response, run, null, cancellationToken, out _);
    }

    internal FittedFrameRidge Fit(FrameColumnIndex index, ReadOnlySpan<double> response, FitOptions run,
        int[]? sourceRows, CancellationToken cancellationToken, out DesignMatrix training)
    {
        // The builder already owns the prepared columns. Encode them once, with no intercept column.
        var builder = new DesignMatrixBuilder(index.RowCount);
        var branches = Features.FitBranches(index, builder, sourceRows, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        training = builder.Build();
        var model = Regressor.FitSpan(training.AsTensorSpan(), response, run, cancellationToken);
        return new(new FittedFeaturePlan(training.Schema, branches), model);
    }
}
