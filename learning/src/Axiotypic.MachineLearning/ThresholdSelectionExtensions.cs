// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Probabilities and decisions from a refitted classifier and its selected threshold.</summary>
public static class ThresholdSelectionExtensions
{
    /// <summary>Returns the probability of the positive label, from 0 to 1, for each row.</summary>
    /// <remarks>The refitted classifier gives these probabilities. The chosen threshold does not change them.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="selection">Refitted classifier together with the rule chosen during validation.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <returns>One probability per row in input order. The array is new, so the caller can change it.</returns>
    /// <exception cref="ArgumentNullException">The selection or feature matrix is null.</exception>
    /// <exception cref="ArgumentException">The features have the wrong shape, or a value is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a number.</exception>
    public static double[] PredictProbabilities<TModel>(this ThresholdSelection<TModel> selection, Tensor<double> features)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        // A model can return an array that it keeps. PredictLabels overwrites this one, so it must be new.
        var probabilities = new double[DenseData.CheckWidth(view, selection.ProbabilityModel.FeatureCount)];
        selection.ProbabilityModel.PredictProbabilitiesInto(view, probabilities);
        return probabilities;
    }

    /// <summary>Uses the chosen threshold and tie rule to return one original label per row.</summary>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="selection">Refitted classifier together with the rule chosen during validation.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <returns>One label per row in input order. The array is new, so the caller can change it.</returns>
    /// <exception cref="ArgumentNullException">The selection or feature matrix is null.</exception>
    /// <exception cref="ArgumentException">The features have the wrong shape, or a value is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a number.</exception>
    public static double[] PredictLabels<TModel>(this ThresholdSelection<TModel> selection, Tensor<double> features)
        where TModel : IBinaryClassificationModel
    {
        var labels = selection.PredictProbabilities(features);
        selection.LabelRule.Apply(labels);
        return labels;
    }

    /// <summary>Returns the probability of the positive label, from 0 to 1, for each sparse row.</summary>
    /// <remarks>The refitted classifier gives these probabilities. The chosen threshold does not change them.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="selection">Refitted classifier together with the rule chosen during validation.</param>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    /// <returns>One probability per row in input order. The array is new, so the caller can change it.</returns>
    /// <exception cref="ArgumentNullException">The selection or feature matrix is null.</exception>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public static double[] PredictProbabilities<TModel>(this ThresholdSelection<TModel> selection,
        SparseMatrix<double> features)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(features);
        var probabilities = new double[features.RowCount];
        selection.ProbabilityModel.PredictProbabilitiesInto(features, probabilities);
        return probabilities;
    }

    /// <summary>Uses the chosen threshold and tie rule to return one original label per sparse row.</summary>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="selection">Refitted classifier together with the rule chosen during validation.</param>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    /// <returns>One label per row in input order. The array is new, so the caller can change it.</returns>
    /// <exception cref="ArgumentNullException">The selection or feature matrix is null.</exception>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a value
    /// is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public static double[] PredictLabels<TModel>(this ThresholdSelection<TModel> selection, SparseMatrix<double> features)
        where TModel : ISparseBinaryClassificationModel
    {
        var labels = selection.PredictProbabilities(features);
        selection.LabelRule.Apply(labels);
        return labels;
    }

    /// <summary>Returns the probability of the positive label, from 0 to 1, for each document.</summary>
    /// <remarks>The refitted classifier gives these probabilities. The chosen threshold does not change them. Words
    /// that no training document contains add no counts.</remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="selection">Refitted text classifier together with the rule chosen during validation.</param>
    /// <param name="documents">Documents in prediction order. An individual document may be empty.</param>
    /// <exception cref="ArgumentNullException">The selection or document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null.</exception>
    public static double[] PredictProbabilities<TModel>(
        this ThresholdSelection<FittedTextClassificationPipeline<TModel>> selection, IReadOnlyList<string> documents)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(documents);
        var probabilities = new double[documents.Count];
        selection.ProbabilityModel.PredictProbabilitiesInto(documents, probabilities);
        return probabilities;
    }

    /// <summary>Uses the chosen threshold and tie rule to return one original label per document.</summary>
    /// <remarks>Words that no training document contains add no counts.</remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="selection">Refitted text classifier together with the rule chosen during validation.</param>
    /// <param name="documents">Documents in prediction order. An individual document may be empty.</param>
    /// <exception cref="ArgumentNullException">The selection or document list is null.</exception>
    /// <exception cref="ArgumentException">A document is null.</exception>
    public static double[] PredictLabels<TModel>(
        this ThresholdSelection<FittedTextClassificationPipeline<TModel>> selection, IReadOnlyList<string> documents)
        where TModel : ISparseBinaryClassificationModel
    {
        var labels = selection.PredictProbabilities(documents);
        selection.LabelRule.Apply(labels);
        return labels;
    }
}
