// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

/// <summary>Configures classifiers.</summary>
public static class Classifiers
{
    /// <summary>Predicts the share of training rows with the positive label for every row, whatever its features.</summary>
    /// <remarks>
    /// Use it as a baseline. A classifier that learns something from the features should score better. It fits dense and
    /// sparse features.
    /// </remarks>
    /// <param name="labelRule">The two labels, the threshold and what happens at a tie, or null for the labels 1 and 0 and
    /// a threshold of 0.5.</param>
    public static PositiveShareClassifier PositiveShare(LabelRule? labelRule = null) => new(labelRule);
}
