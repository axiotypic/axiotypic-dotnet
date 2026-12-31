// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Predictions from numeric features for any fitted classifier with several declared classes.</summary>
/// <remarks>
/// Each method converts the features to doubles once, into a new array, unless they are already doubles. The conversion
/// can round, for example a large <see cref="long"/> or a <see cref="decimal"/>. Probabilities are always doubles.
/// </remarks>
public static class MulticlassClassificationModelExtensions
{
    /// <summary>Returns a matrix with one row per observation and one column per declared class.</summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted classifier whose classes are the columns.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <exception cref="ArgumentException">The features have the wrong shape, a value cannot be converted to a finite
    /// double or a missing feature is not supported.</exception>
    public static Tensor<double> PredictProbabilities<T>(this IMulticlassClassificationModel model, Tensor<T> features)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        var input = PredictionFeatures.Prepare(features, model.FeatureCount, model.AcceptsMissingFeatures);
        return model.PredictProbabilities(input);
    }

    /// <summary>Writes the probabilities to a separate buffer, one whole row of the matrix after another.</summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted classifier whose classes are the columns.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer. Its length must be the number of rows times the number of
    /// classes.</param>
    /// <exception cref="ArgumentException">The features or destination have the wrong shape, they overlap, a value
    /// cannot be converted to a finite double or a missing feature is not supported.</exception>
    public static void PredictProbabilitiesInto<T>(this IMulticlassClassificationModel model,
        in ReadOnlyTensorSpan<T> features, Span<double> destination) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        var view = PredictionFeatures.Prepare(features, destination, model.FeatureCount, model.AcceptsMissingFeatures,
            model.Classes.Count);
        model.PredictProbabilitiesInto(view, destination);
    }

    /// <summary>Returns the label of the most probable class of each row, in input row order.</summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted classifier that chooses the labels.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <exception cref="ArgumentException">The features have the wrong shape, a value cannot be converted to a finite
    /// double or a missing feature is not supported.</exception>
    public static string[] PredictLabels<T>(this IMulticlassClassificationModel model, Tensor<T> features)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        var input = PredictionFeatures.Prepare(features, model.FeatureCount, model.AcceptsMissingFeatures);
        return model.PredictLabels(input);
    }
}
