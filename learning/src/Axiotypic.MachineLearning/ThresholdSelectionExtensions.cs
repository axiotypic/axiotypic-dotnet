// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Decisions from a refitted classifier and its selected threshold.</summary>
public static class ThresholdSelectionExtensions
{
    /// <summary>Uses the chosen threshold and tie rule to return one original label per row.</summary>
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
}
