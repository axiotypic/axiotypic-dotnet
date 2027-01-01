// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Probabilities and decisions on named columns from a refitted classifier and its selected threshold.</summary>
public static class FrameThresholdSelectionExtensions
{
    /// <summary>Returns the probability of the positive label, from 0 to 1, for each row.</summary>
    /// <remarks>The refitted classifier gives these probabilities. The chosen threshold does not change them.</remarks>
    /// <param name="selection">The refitted classifier and the rule from <see cref="FrameValidation.SelectThreshold"/>.</param>
    /// <param name="data">A frame with the original predictors in any order. Extra columns are ignored.</param>
    /// <returns>One value per row in input order, or an empty array for a compatible frame with no rows.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">A predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public static double[] PredictProbabilities(this ThresholdSelection<FittedFrameLogistic> selection,
        IReadOnlyDataFrame data)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return selection.ProbabilityModel.PredictProbabilities(data);
    }

    /// <summary>Uses the chosen threshold and tie rule to return one original label per row.</summary>
    /// <param name="selection">The refitted classifier and the rule from <see cref="FrameValidation.SelectThreshold"/>.</param>
    /// <param name="data">A frame with the original predictors in any order. Extra columns are ignored.</param>
    /// <returns>One label per row in input order, or an empty array for a compatible frame with no rows.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">A predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public static double[] PredictLabels(this ThresholdSelection<FittedFrameLogistic> selection, IReadOnlyDataFrame data)
    {
        var labels = selection.PredictProbabilities(data);
        selection.LabelRule.Apply(labels);
        return labels;
    }
}
