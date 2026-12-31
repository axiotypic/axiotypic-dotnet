// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Creates plans for predicting a number from one row of features.</summary>
/// <remarks>Call <c>Fit</c> on a plan to learn a model from training rows, then <c>Predict</c> on the model to score
/// new rows. A linear model starts with an intercept and adds each feature times its slope. The residual is the
/// observed target minus this prediction.</remarks>
/// <example>
/// Fit the line y = 1 + 2x. Each shape gives the number of rows first and the number of features second. The model
/// supplies the intercept.
/// <code>
/// using Axiotypic.MachineLearning;
/// using System.Numerics.Tensors;
///
/// var x = Tensor.Create(new double[] { 0, 1, 2 }, [3, 1]);
/// var line = Regressors.OrdinaryLeastSquares().Fit(x, [1, 3, 5]);
/// var next = Tensor.Create(new double[] { 3 }, [1, 1]);
/// double prediction = line.Predict(next)[0]; // About 7
/// </code>
/// </example>
public static class Regressors
{
    /// <summary>Fits an intercept and slopes by minimizing the sum of squared residuals plus a penalty.</summary>
    /// <param name="penalty">Positive finite multiplier for the sum of squared penalized coefficients.</param>
    /// <param name="penalizeIntercept">Whether to penalize the intercept as well as the slopes.</param>
    /// <remarks>
    /// A larger penalty makes large slopes more expensive relative to prediction error. A change of units changes the
    /// slope and therefore its penalty. Use <see cref="Transforms.Standardize"/> in a pipeline to compare features on a
    /// common scale. For a fit without a penalty, use <see cref="OrdinaryLeastSquares"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The penalty is nonpositive or nonfinite.</exception>
    public static RidgeRegressor Ridge(double penalty, bool penalizeIntercept = false)
        => new(penalty, penalizeIntercept);

    /// <summary>Fits the same loss as <see cref="Ridge"/> to features that are mostly zero, without a dense matrix.</summary>
    /// <param name="penalty">Positive finite multiplier for the sum of squared slopes.</param>
    /// <param name="tolerance">Largest error to accept, between 0 and 1. The fit stops once
    /// <see cref="SparseRidgeRegressionModel.ErrorBound"/> is no larger.</param>
    /// <param name="maxIterations">Largest number of iterations. A fit that needs more throws an exception.</param>
    /// <exception cref="ArgumentOutOfRangeException">The penalty is nonpositive or nonfinite, the tolerance is not
    /// between 0 and 1, or the iteration limit is not positive.</exception>
    public static SparseRidgeRegressor SparseRidge(double penalty, double tolerance = 1e-8, int maxIterations = 10_000)
        => new(penalty, tolerance, maxIterations);

    /// <summary>Fits an intercept and slopes with a penalty that can set some slopes to zero.</summary>
    /// <param name="penalty">Positive finite multiplier for the combined penalty on the slopes.</param>
    /// <param name="l1Ratio">Share of the penalty on the absolute slopes, from 0 for ridge to 1 for the lasso. The rest is
    /// on half the squared slopes.</param>
    /// <param name="tolerance">Largest error to accept, between 0 and 1. The fit stops once
    /// <see cref="ElasticNetRegressionModel.ErrorBound"/> is no larger.</param>
    /// <param name="maxIterations">Largest number of iterations. A fit that needs more throws an exception.</param>
    /// <remarks>
    /// A ratio between 0 and 1 tends to give similar slopes to features that vary together, where the lasso often keeps
    /// only one of them. A change of units changes the slope and therefore its penalty. Use
    /// <see cref="Transforms.Standardize"/> in a pipeline to compare features on a common scale.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The penalty is nonpositive or nonfinite, the ratio is not from 0 to 1,
    /// the tolerance is not between 0 and 1, or the iteration limit is not positive.</exception>
    public static ElasticNetRegressor ElasticNet(double penalty, double l1Ratio, double tolerance = 1e-6,
        int maxIterations = 100_000) => new(penalty, l1Ratio, tolerance, maxIterations);

    /// <summary>Fits an intercept and slopes with a penalty on the absolute slopes, which can set some to zero.</summary>
    /// <param name="penalty">Positive finite multiplier for the sum of absolute slopes. The fit adds it to half the sum of
    /// squared residuals.</param>
    /// <param name="tolerance">Largest error to accept, between 0 and 1. The fit stops once
    /// <see cref="ElasticNetRegressionModel.ErrorBound"/> is no larger.</param>
    /// <param name="maxIterations">Largest number of iterations. A fit that needs more throws an exception.</param>
    /// <remarks>This is <see cref="ElasticNet"/> with an <c>l1Ratio</c> of 1.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The penalty is nonpositive or nonfinite, the tolerance is not
    /// between 0 and 1, or the iteration limit is not positive.</exception>
    public static ElasticNetRegressor Lasso(double penalty, double tolerance = 1e-6, int maxIterations = 100_000)
        => new(penalty, 1, tolerance, maxIterations);

    /// <summary>Creates an ordinary least squares plan that minimizes the sum of squared residuals.</summary>
    /// <remarks>The columns, including the intercept, must be linearly independent. For example, a constant feature
    /// duplicates the effect of the intercept. Drop redundant columns or consider <see cref="Ridge"/>.</remarks>
    public static OrdinaryLeastSquaresRegressor OrdinaryLeastSquares() => new();

    /// <summary>Predicts the arithmetic mean of the training targets for every observation.</summary>
    public static MeanRegressor Mean() => new();
}
