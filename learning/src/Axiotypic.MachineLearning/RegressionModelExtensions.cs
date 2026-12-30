// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Predictions from features of any number type, for every fitted regression model.</summary>
/// <remarks>
/// Each method converts the features to doubles once, into a new array, and then calls the model's own method. Features
/// that are already doubles are not copied. The conversion can round, for example a large <see cref="long"/> or a
/// <see cref="decimal"/>. Predictions stay doubles.
/// These are extension methods, so a model that implements <see cref="IRegressionModel"/> needs no new member, and a
/// call that its own methods accept never reaches them.
/// </remarks>
/// <example>
/// In F#, <c>float32</c> is single precision and <c>float</c> is double precision. Here the model fits the line
/// y = 1 + 2x from integers and writes two predictions to a caller-supplied array. The local view borrows the
/// input tensor. Pass it by reference with <c>&amp;</c> and keep the destination separate.
/// <code language="fsharp">
/// open System
/// open System.Numerics.Tensors
/// open Axiotypic.MachineLearning
///
/// let column (values: 'T array) =
///     Tensor.Create(values, ReadOnlySpan&lt;nativeint&gt;([| nativeint values.Length; 1n |]))
///
/// let model = Regressors.OrdinaryLeastSquares().FitNumeric(column [| 0; 1; 2 |], [| 1; 3; 5 |])
/// let predict (rows: Tensor&lt;float32&gt;) (output: float[]) =
///     let view = rows.AsReadOnlyTensorSpan()
///     model.PredictInto(&amp;view, Span&lt;float&gt;(output))
///
/// let output = Array.zeroCreate&lt;float&gt; 2
/// predict (column [| 3.f; 4.f |]) output // Approximately [| 7.; 9. |]
/// </code>
/// </example>
public static class RegressionModelExtensions
{
    /// <summary>Returns predictions in input row order for features of any number type.</summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted model to apply after converting the features to doubles.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <exception cref="ArgumentException">
    /// The features have the wrong shape, a value is infinite or out of range for a double, or a feature is missing
    /// and the model does not accept missing features.
    /// </exception>
    public static double[] Predict<T>(this IRegressionModel model, Tensor<T> features) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Predict(PredictionFeatures.Prepare(features, model.FeatureCount, model.AcceptsMissingFeatures));
    }

    /// <summary>
    /// Writes one prediction per row to a destination of exactly that length, for features of any number type.
    /// </summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted model to apply after converting the features to doubles.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    /// <exception cref="ArgumentException">
    /// The features or the destination have the wrong shape, they overlap, a value is infinite or out of range for a
    /// double, or a feature is missing and the model does not accept it. The destination is then unchanged.
    /// </exception>
    public static void PredictInto<T>(this IRegressionModel model, in ReadOnlyTensorSpan<T> features,
        Span<double> destination) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        var view = PredictionFeatures.Prepare(features, destination, model.FeatureCount, model.AcceptsMissingFeatures);
        model.PredictInto(view, destination);
    }
}
