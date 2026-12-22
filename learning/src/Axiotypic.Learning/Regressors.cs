// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

/// <summary>Configures regression estimators for dense batches.</summary>
public static class Regressors
{
    /// <summary>Fits an intercept and slopes by minimizing the sum of squared residuals plus a penalty.</summary>
    /// <param name="penalty">Positive finite multiplier for the sum of squared penalized coefficients.</param>
    /// <param name="penalizeIntercept">Whether to penalize the intercept as well as the slopes.</param>
    /// <remarks>For a fit without a penalty, use <see cref="OrdinaryLeastSquares"/>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The penalty is nonpositive or nonfinite.</exception>
    public static RidgeRegressor Ridge(double penalty, bool penalizeIntercept = false)
        => new(penalty, penalizeIntercept);

    /// <summary>Fits an intercept and slopes by minimizing the sum of squared residuals.</summary>
    public static OrdinaryLeastSquaresRegressor OrdinaryLeastSquares() => new();

    /// <summary>Predicts the arithmetic mean of the training targets for every observation.</summary>
    public static MeanRegressor Mean() => new();
}
