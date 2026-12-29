// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Configures regression estimators.</summary>
public static class Regressors
{
    /// <summary>Fits an intercept and slopes by minimizing the sum of squared residuals plus a penalty.</summary>
    /// <param name="penalty">Positive finite multiplier for the sum of squared penalized coefficients.</param>
    /// <param name="penalizeIntercept">Whether to penalize the intercept as well as the slopes.</param>
    /// <remarks>For a fit without a penalty, use <see cref="OrdinaryLeastSquares"/>.</remarks>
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

    /// <summary>Fits an intercept and slopes by minimizing the sum of squared residuals.</summary>
    public static OrdinaryLeastSquaresRegressor OrdinaryLeastSquares() => new();

    /// <summary>Predicts the arithmetic mean of the training targets for every observation.</summary>
    public static MeanRegressor Mean() => new();
}
