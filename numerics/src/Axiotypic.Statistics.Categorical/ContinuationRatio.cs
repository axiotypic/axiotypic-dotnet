// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Sequential logistic regression on shrinking risk sets.</summary>
public static class ContinuationRatio
{
    /// <summary>Fits each class against the remaining classes in a copy of the supplied order.</summary>
    /// <remarks>Each stage has its own coefficients. Predictions put classes back into the original axis order.
    /// A failed stage returns its failure without a partial fit.</remarks>
    /// <exception cref="ArgumentException">The order is not a permutation of the class positions.</exception>
    public static FitResult<ContinuationFit> Fit(CategoricalResponseSpec spec, ReadOnlySpan<int> order,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (order.Length != spec.Classes.LevelCount)
            throw new ArgumentException("Include every class once.", nameof(order));
        cancellationToken.ThrowIfCancellationRequested();
        var classes = order.ToArray();
        BinaryComparison.CheckGroup(classes, new bool[classes.Length], nameof(order));
        var response = spec.Response;
        var trials = response.Trials.ToArray();
        var events = new int[response.Count];
        var stages = new BinomialFit[classes.Length - 1];
        for (var stage = 0; stage < stages.Length; stage++)
        {
            for (var i = 0; i < events.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Only the previous stage's events leave the risk set.
                trials[i] -= events[i];
                events[i] = response.Counts[i * response.CategoryCount + classes[stage]];
            }
            var result = BinaryComparison.FitRows(spec.Design, events, trials, cancellationToken);
            switch (result.Value)
            {
                case MissingData missing: return missing;
                case RankDeficient deficient: return deficient;
                case Separated separated: return separated;
                case NotConverged stopped: return stopped;
                case BinomialFit fit: stages[stage] = fit; break;
                default: throw new InvalidOperationException("Empty stage result.");
            }
        }
        return new ContinuationFit(spec, classes, stages);
    }
}
