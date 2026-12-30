// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Predictions from numeric features for any fitted binary classifier.</summary>
/// <remarks>
/// Each method converts the features to doubles once, into a new array, unless they are already doubles. The conversion
/// can round, for example a large <see cref="long"/> or a <see cref="decimal"/>. Results are always doubles.
/// </remarks>
public static class BinaryClassificationModelExtensions
{
    /// <summary>Returns the probability of the positive label for each row in input order.</summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted classifier whose rule defines the positive label.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <exception cref="ArgumentException">The features have the wrong shape, a value cannot be converted to a finite
    /// double or a missing feature is not supported.</exception>
    public static double[] PredictProbabilities<T>(this IBinaryClassificationModel model, Tensor<T> features)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        var input = PredictionFeatures.Prepare(features, model.FeatureCount, model.AcceptsMissingFeatures);
        return model.PredictProbabilities(input);
    }

    /// <summary>Writes the probability of the positive label to a disjoint destination with one element per row.</summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted classifier whose rule defines the positive label.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    /// <exception cref="ArgumentException">The features or destination have the wrong shape, they overlap, a value
    /// cannot be converted to a finite double or a missing feature is not supported.</exception>
    public static void PredictProbabilitiesInto<T>(this IBinaryClassificationModel model, in ReadOnlyTensorSpan<T> features,
        Span<double> destination) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        var view = PredictionFeatures.Prepare(features, destination, model.FeatureCount, model.AcceptsMissingFeatures);
        model.PredictProbabilitiesInto(view, destination);
    }

    /// <summary>Returns the label chosen by the model's rule for each row in input order.</summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted classifier whose rule defines the positive label.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <exception cref="ArgumentException">The features have the wrong shape, a value cannot be converted to a finite
    /// double or a missing feature is not supported.</exception>
    public static double[] PredictLabels<T>(this IBinaryClassificationModel model, Tensor<T> features)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        var input = PredictionFeatures.Prepare(features, model.FeatureCount, model.AcceptsMissingFeatures);
        return model.PredictLabels(input);
    }

    /// <summary>Writes the label chosen by the model's rule to a disjoint destination with one element per row.</summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted classifier whose rule defines the positive label.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    /// <exception cref="ArgumentException">The features or destination have the wrong shape, they overlap, a value
    /// cannot be converted to a finite double or a missing feature is not supported.</exception>
    public static void PredictLabelsInto<T>(this IBinaryClassificationModel model, in ReadOnlyTensorSpan<T> features,
        Span<double> destination) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        var view = PredictionFeatures.Prepare(features, destination, model.FeatureCount, model.AcceptsMissingFeatures);
        model.PredictLabelsInto(view, destination);
    }

    /// <summary>Returns the log odds of the positive label for each row in input order.</summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted classifier whose rule defines the positive label.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <exception cref="ArgumentException">The features have the wrong shape, a value cannot be converted to a finite
    /// double or a missing feature is not supported.</exception>
    public static double[] PredictLogOdds<T>(this IBinaryClassificationModel model, Tensor<T> features)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        var input = PredictionFeatures.Prepare(features, model.FeatureCount, model.AcceptsMissingFeatures);
        return model.PredictLogOdds(input);
    }

    /// <summary>Writes the log odds of the positive label to a disjoint destination with one element per row.</summary>
    /// <typeparam name="T">Numeric type of the input features.</typeparam>
    /// <param name="model">Fitted classifier whose rule defines the positive label.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    /// <exception cref="ArgumentException">The features or destination have the wrong shape, they overlap, a value
    /// cannot be converted to a finite double or a missing feature is not supported.</exception>
    public static void PredictLogOddsInto<T>(this IBinaryClassificationModel model, in ReadOnlyTensorSpan<T> features,
        Span<double> destination) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        var view = PredictionFeatures.Prepare(features, destination, model.FeatureCount, model.AcceptsMissingFeatures);
        model.PredictLogOddsInto(view, destination);
    }
}
