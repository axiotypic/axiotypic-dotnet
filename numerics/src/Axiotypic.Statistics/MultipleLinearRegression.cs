// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

/// <summary>Ordinary least squares with one or more predictors and an optional intercept.</summary>
/// <remarks>
/// Each row contains one observation. Supply only the predictors when estimating an intercept.
/// All inputs must be real and finite. Inference assumes independent normal errors with a common variance.
/// </remarks>
public static class MultipleLinearRegression
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the responses separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Fits a model with an estimated intercept by default, or through the origin if disabled.</summary>
    /// <exception cref="NumericsArgumentException">The predictors do not form a nonempty matrix, the response length
    /// differs from its row count, or an input value is not real and finite.</exception>
    /// <exception cref="InvalidOperationException">The design is wide or numerically rank deficient.</exception>
    /// <exception cref="OverflowException">A coefficient is outside the range of a double.</exception>
    public static MultipleLinearRegressionResult Fit<TX, TY>(in ReadOnlyTensorSpan<TX> predictors,
        ReadOnlySpan<TY> response, bool includeIntercept = true)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
        => LeastSquares.CreateFor(predictors, response, includeIntercept).Fit(response);

    /// <summary>Fits a model with a rank-one response, including a strided view.</summary>
    /// <inheritdoc cref="Fit{TX, TY}(in ReadOnlyTensorSpan{TX}, ReadOnlySpan{TY}, bool)"/>
    public static MultipleLinearRegressionResult Fit<TX, TY>(in ReadOnlyTensorSpan<TX> predictors,
        in ReadOnlyTensorSpan<TY> response, bool includeIntercept = true)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
    {
        using var sample = LeastSquares.ReadResponse(response, TensorViews.Dimensions(predictors).Rows);
        return Fit(predictors, sample.Values, includeIntercept);
    }

    /// <summary>Fits a predictor with an intercept, skipping residual statistics and inference.</summary>
    /// <inheritdoc cref="FitPredictor{TX, TY}(in ReadOnlyTensorSpan{TX}, ReadOnlySpan{TY}, bool)"/>
    public static MultipleLinearRegressionPredictor FitPredictor<TX, TY>(in ReadOnlyTensorSpan<TX> predictors,
        ReadOnlySpan<TY> response)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
        => FitPredictor(predictors, response, includeIntercept: true);

    /// <summary>Fits a predictor without computing fitted values, residual statistics or inference.</summary>
    /// <remarks>
    /// Uses the same scaled, pivoted QR solve as the full regression. The predictor owns only
    /// coefficient and scaling information, with storage proportional to the predictor count.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The predictors do not form a nonempty matrix, the response length
    /// differs from its row count, or an input value is not real and finite.</exception>
    /// <exception cref="InvalidOperationException">The design is wide or numerically rank deficient.</exception>
    /// <exception cref="OverflowException">A coefficient is outside the range of a double.</exception>
    public static MultipleLinearRegressionPredictor FitPredictor<TX, TY>(in ReadOnlyTensorSpan<TX> predictors,
        ReadOnlySpan<TY> response, bool includeIntercept)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
        => LeastSquares.CreateFor(predictors, response, includeIntercept).FitPredictor(response);

    /// <summary>Fits a predictor with an intercept from a rank-one response, including a strided view.</summary>
    /// <inheritdoc cref="FitPredictor{TX, TY}(in ReadOnlyTensorSpan{TX}, ReadOnlySpan{TY}, bool)"/>
    public static MultipleLinearRegressionPredictor FitPredictor<TX, TY>(in ReadOnlyTensorSpan<TX> predictors,
        in ReadOnlyTensorSpan<TY> response)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
        => FitPredictor(predictors, response, includeIntercept: true);

    /// <summary>Fits a predictor from a rank-one response, including a strided view.</summary>
    /// <inheritdoc cref="FitPredictor{TX, TY}(in ReadOnlyTensorSpan{TX}, ReadOnlySpan{TY}, bool)"/>
    public static MultipleLinearRegressionPredictor FitPredictor<TX, TY>(in ReadOnlyTensorSpan<TX> predictors,
        in ReadOnlyTensorSpan<TY> response, bool includeIntercept)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
    {
        using var sample = LeastSquares.ReadResponse(response, TensorViews.Dimensions(predictors).Rows);
        return FitPredictor(predictors, sample.Values, includeIntercept);
    }

#pragma warning restore RS0026
}
