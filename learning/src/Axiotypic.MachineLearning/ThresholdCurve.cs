// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;

namespace Axiotypic.MachineLearning;

/// <summary>The candidate rules for one classifier and the choice among them.</summary>
public sealed class ThresholdCurve
{
    internal ThresholdCurve(List<ThresholdPoint> points, int bestIndex, LabelRule labels)
    {
        Points = ReadOnlyListCollection.CreateUnsafe(points);
        BestIndex = bestIndex;
        var best = points[bestIndex];
        LabelRule = new LabelRule(labels.PositiveLabel, labels.NegativeLabel, best.Threshold, best.TieIsPositive);
    }

    /// <summary>Gets the cutoffs in descending order, from predicting no positives to predicting all positives.</summary>
    public IReadOnlyList<ThresholdPoint> Points { get; }

    /// <summary>Gets the index of the first best defined score in <see cref="Points"/>.</summary>
    public int BestIndex { get; }

    /// <summary>Gets the chosen threshold and tie rule with the original labels.</summary>
    public LabelRule LabelRule { get; }

    /// <summary>Gets the score used to compare this plan with the others.</summary>
    public double BestScore => Points[BestIndex].Score;
}
