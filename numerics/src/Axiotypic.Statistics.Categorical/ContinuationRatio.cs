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
        BinaryComparison.CheckGroup(order, new bool[order.Length], nameof(order));
        var stages = new BinomialFit[order.Length - 1];
        for (var i = 0; i < stages.Length; i++)
        {
            var result = BinaryComparison.Pool(spec, order.Slice(i, 1), order[(i + 1)..], cancellationToken);
            switch (result.Value)
            {
                case MissingData missing: return missing;
                case RankDeficient deficient: return deficient;
                case Separated separated: return separated;
                case NotConverged stopped: return stopped;
                case BinomialFit fit: stages[i] = fit; break;
                default: throw new InvalidOperationException("Empty stage result.");
            }
        }
        return new ContinuationFit(spec, order.ToArray(), stages);
    }
}
