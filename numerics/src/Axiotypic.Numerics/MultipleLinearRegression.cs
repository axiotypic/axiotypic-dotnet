// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

/// <summary>Ordinary least squares with one or more predictors and an optional intercept.</summary>
/// <remarks>
/// Each row contains one observation. Supply only the predictors when estimating an intercept.
/// All inputs must be finite. Inference assumes independent normal errors with a common variance.
/// </remarks>
public static class MultipleLinearRegression
{
    /// <summary>Fits a model with an estimated intercept by default, or through the origin if disabled.</summary>
    /// <exception cref="InvalidOperationException">The design is wide or numerically rank deficient.</exception>
    public static MultipleLinearRegressionResult Fit<TX, TY>(in ReadOnlyTensorSpan<TX> predictors,
        ReadOnlySpan<TY> response, bool includeIntercept = true)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
        => LeastSquares.Create(predictors, includeIntercept).Fit(response);

    /// <summary>Fits a model with a rank-one response, including a strided view.</summary>
    public static MultipleLinearRegressionResult Fit<TX, TY>(in ReadOnlyTensorSpan<TX> predictors,
        in ReadOnlyTensorSpan<TY> response, bool includeIntercept = true)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
    {
        using var sample = new TensorSample<TY>(response);
        return Fit(predictors, sample.Values, includeIntercept);
    }
}
