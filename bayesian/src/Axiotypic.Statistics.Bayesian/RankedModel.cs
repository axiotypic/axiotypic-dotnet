// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One model in a <see cref="ModelRanking"/>.</summary>
public sealed class RankedModel
{
    internal RankedModel(string name, PredictiveScore score, ModelComparison comparison, double weight)
        => (Name, Score, Comparison, Weight) = (name, score, comparison, weight);

    /// <summary>Gets the name that the caller gave the model.</summary>
    public string Name { get; }
    /// <summary>Gets the score, with the diagnostics of each unit.</summary>
    public PredictiveScore Score { get; }
    /// <summary>Gets the comparison of this model with the best one, which is the reference.</summary>
    /// <remarks>
    /// The difference is negative or zero, apart from rounding. The best model is compared with itself, so its
    /// difference is zero.
    /// </remarks>
    public ModelComparison Comparison { get; }
    /// <summary>Gets the share of this model in the mix that predicts left-out data best, from 0 to 1.</summary>
    /// <remarks>
    /// This is not the probability that the model is true. A model can rank second and have a weight near zero, because
    /// the best model already predicts everything that it does. Similar models share a weight between them.
    /// </remarks>
    public double Weight { get; }
    /// <summary>
    /// Gets whether the model falls behind the best one by more than 4 and by more than two standard errors of the
    /// difference.
    /// </summary>
    /// <remarks>
    /// This is false for the best model, and for every model when there is only one unit. It is a rule of thumb. When two
    /// models make similar predictions, the standard error is too unreliable to judge a small difference. See
    /// <see href="https://doi.org/10.1214/25-BA1569">Sivula et al. (2025)</see>, section 6. It can also be too
    /// small with few units, or if a score has warnings.
    /// </remarks>
    public bool IsClearlyWorse
        => -Comparison.ElpdDifference > SmallDifference && -Comparison.ElpdDifference > 2 * Comparison.StandardError;

    // The limit that the authors of the paper above recommend, https://users.aalto.fi/~ave/CV-FAQ.html.
    private const double SmallDifference = 4;
}
