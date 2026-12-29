// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Prepares named predictors and fits an unweighted ridge regression.</summary>
/// <remarks>
/// The prediction is an intercept plus the sum of each encoded value times its slope. Ridge chooses
/// the coefficients to minimize the sum of squared prediction errors plus a penalty. By default
/// the penalty is the specified positive strength times the sum of squared slopes. The regressor
/// can also penalize the intercept. Larger penalties favor smaller coefficients, so the units of
/// each predictor matter. Use <see cref="NumericFeature.Standardize"/> to put measurements on comparable scales.
/// </remarks>
public sealed class FrameRidgePlan
{
    internal FrameRidgePlan(FeaturePlan features, RidgeRegressor regressor) =>
        (Features, Regressor) = (features, regressor);

    /// <summary>Gets the plan that determines the encoded columns and their order.</summary>
    public FeaturePlan Features { get; }

    /// <summary>Gets the estimator that supplies the intercept and the penalty.</summary>
    public RidgeRegressor Regressor { get; }

    /// <summary>Learns the feature rules and fits the regression from scratch on the same rows.</summary>
    /// <param name="train">A nonempty training frame. Extra columns are ignored.</param>
    /// <param name="target">The double response to predict. Every training row needs a finite value.</param>
    /// <param name="options">Fit settings, or null for defaults. The worker limit must be positive.</param>
    /// <param name="splitKey">An optional column reserved for splitting. Supply the training rows yourself.</param>
    /// <param name="cancellationToken">A token checked between branches and during fitting.</param>
    /// <returns>The encoder and fitted model, ready to predict from the original predictor columns alone.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="train"/> or <paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException">The frame is empty, required columns are incompatible, two roles share
    /// a name, a response is nonfinite, a branch cannot prepare its values, the options are invalid or the
    /// regression system is too large.</exception>
    /// <exception cref="OverflowException">Scaling, building the design matrix or fitting exceeds the numeric range.</exception>
    /// <exception cref="InvalidOperationException">The regression system is numerically rank deficient.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit.</exception>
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
