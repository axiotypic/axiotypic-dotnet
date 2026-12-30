// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

public sealed partial class ValidationScore
{
    /// <summary>Gets the pooled share of rows whose most probable class occurred, for a classifier with several
    /// declared classes. Larger is better.</summary>
    /// <remarks>If several classes share the largest probability exactly, the one declared first is the prediction.
    /// With weights, this is the share of the weight. For a classifier with two labels use
    /// <see cref="Accuracy(LabelRule, string)"/>.</remarks>
    public static ValidationScore MulticlassAccuracy { get; } =
        new(nameof(MulticlassConfusionMatrix.Accuracy), BestScore.Largest, ComparedScore.Pooled,
            ScoreInput.ClassProbabilities)
        { Multiclass = Metrics.ClassAccuracy };

    // Scores the position of each observed class against one checked row of probabilities per observation. The weights
    // are empty if there are none. Otherwise one of them is above 0.
    internal delegate double MulticlassMetric(ReadOnlySpan<int> observed, ReadOnlySpan<double> probabilities,
        int classes, ReadOnlySpan<double> weights);

    // The measure for several classes, or null if this score does not support them.
    internal MulticlassMetric? Multiclass { get; private init; }

    // The error for a score that needs one probability per class, where each row has a single prediction.
    internal ArgumentException NeedsSeveralClasses(string parameter) =>
        new($"The score '{Name}' needs a classifier with several declared classes. For two labels use "
            + "ValidationScore.Accuracy.", parameter);
}
