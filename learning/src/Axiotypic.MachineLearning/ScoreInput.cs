// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>The predictions that a validation score needs.</summary>
public enum ScoreInput
{
    /// <summary>Predicted values, including probabilities when the plan is a classifier.</summary>
    Values,

    /// <summary>Probabilities of the classifier's positive label. <see cref="ValidationScore.LogLoss"/> also accepts one
    /// probability for each of several classes.</summary>
    Probabilities,

    /// <summary>The ranking of those probabilities, with ties kept together.</summary>
    Ranking,

    /// <summary>One probability for each class of a classifier with several declared classes.</summary>
    ClassProbabilities,
}
