// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Decisions from a refitted classifier and its selected threshold.</summary>
public static class ThresholdSelectionExtensions
{
    /// <summary>Uses the chosen threshold and tie rule to return one original label per row.</summary>
    public static double[] PredictLabels<TModel>(this ThresholdSelection<TModel> selection, Tensor<double> features)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(selection);
        var probabilities = selection.ProbabilityModel.PredictProbabilities(features);
        selection.LabelRule.Apply(probabilities);
        return probabilities;
    }

    /// <summary>Uses the chosen threshold and tie rule to return one original label per sparse row.</summary>
    public static double[] PredictLabels<TModel>(this ThresholdSelection<TModel> selection, SparseMatrix<double> features)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(selection);
        var probabilities = selection.ProbabilityModel.PredictProbabilities(features);
        selection.LabelRule.Apply(probabilities);
        return probabilities;
    }
}
