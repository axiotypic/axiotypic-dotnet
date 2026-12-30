// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Decisions from a refitted classifier and its selected threshold.</summary>
public static class ThresholdSelectionExtensions
{
    /// <summary>Uses the chosen threshold and tie rule to return one original label per row.</summary>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="selection">Refitted classifier together with the rule chosen during validation.</param>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    public static double[] PredictLabels<TModel>(this ThresholdSelection<TModel> selection, Tensor<double> features)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        var probabilities = new double[DenseData.CheckWidth(view, selection.ProbabilityModel.FeatureCount)];
        selection.ProbabilityModel.PredictProbabilitiesInto(view, probabilities);
        selection.LabelRule.Apply(probabilities);
        return probabilities;
    }

    /// <summary>Uses the chosen threshold and tie rule to return one original label per sparse row.</summary>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="selection">Refitted classifier together with the rule chosen during validation.</param>
    /// <param name="features">One row per observation, with the training columns in their original order. Unstored
    /// entries are zero.</param>
    public static double[] PredictLabels<TModel>(this ThresholdSelection<TModel> selection, SparseMatrix<double> features)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(features);
        var probabilities = new double[features.RowCount];
        selection.ProbabilityModel.PredictProbabilitiesInto(features, probabilities);
        selection.LabelRule.Apply(probabilities);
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
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(documents);
        var probabilities = new double[documents.Count];
        selection.ProbabilityModel.PredictProbabilitiesInto(documents, probabilities);
        selection.LabelRule.Apply(probabilities);
        return probabilities;
    }
}
