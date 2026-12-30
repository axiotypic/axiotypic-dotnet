// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Prepares named predictors and fits an unweighted ridge regression.</summary>
/// <remarks>
/// <para>
/// Start with <see cref="FeaturePlan.Then(RidgeRegressor)"/>. Each row gets a prediction by multiplying each
/// encoded value by its slope, adding the products and adding an intercept. The intercept is
/// the prediction when all encoded values are zero. The encoder supplies no intercept column.
/// </para>
/// <para>
/// A residual is the observed response minus the prediction. Ridge chooses coefficients that
/// minimize the sum of squared residuals plus a penalty. Every row has equal weight. By default,
/// the penalty is a positive number times the sum of squared slopes. You can also penalize the
/// intercept. Increasing the penalty favors smaller coefficients, even if that increases the
/// training error. Use <see cref="FrameValidation"/> to check performance on held-out data.
/// </para>
/// <para>
/// Changing hours to minutes divides the slope needed for the same prediction by 60. It divides
/// that slope's squared penalty by 3,600. Use <see cref="NumericFeature.Standardize"/> to express
/// a measurement in training standard deviations before fitting.
/// </para>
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
    /// <param name="splitKey">An optional column to exclude from the predictors. Its name must also
    /// differ from the target's. This method checks the column and fits all supplied rows.</param>
    /// <param name="cancellationToken">A token checked between branches and during fitting.</param>
    /// <returns>The encoder and fitted model, ready to predict from the original predictor columns alone.</returns>
    /// <example>
    /// The points (0, 2) and (2, 6) lie on a line with slope 2. With a free intercept the
    /// best line for any slope b passes through their average (1, 4). Its squared residuals
    /// sum to <c>2 × (2 − b)²</c>. Adding the penalty <c>2 × b²</c> makes the total smallest
    /// at b = 1. The fitted line is therefore <c>score = 3 + hours</c>.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    ///
    /// ReadOnlyDataFrame train =
    /// [
    ///     ReadOnlySeries.Create([0d, 2], "hours"),
    ///     ReadOnlySeries.Create([2d, 6], "score")
    /// ];
    /// var plan = Features.Combine(Col.Named&lt;double&gt;("hours").ImputeMean())
    ///     .Then(Regressors.Ridge(penalty: 2));
    /// var fitted = plan.Fit(train, Col.Named&lt;double&gt;("score"));
    /// double intercept = fitted.Model.Intercept; // 3
    /// double slope = fitted.Model.Slopes[0]; // about 1
    ///
    /// ReadOnlyDataFrame query = [ReadOnlySeries.Create([3d], "hours")];
    /// double prediction = fitted.Predict(query)[0]; // 6
    /// </code>
    /// </example>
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
        var encoder = Features.FitAndTransform(index, sourceRows, cancellationToken, out training);
        var model = Regressor.FitSpan(training.AsTensorSpan(), response, run, cancellationToken);
        return new(encoder, model);
    }
}
