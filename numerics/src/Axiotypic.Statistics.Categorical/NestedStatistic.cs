// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>A statistic that compares a table model with a larger one.</summary>
/// <remarks>In large samples the three have the same chi-squared distribution if the smaller model is true.</remarks>
public enum NestedStatistic
{
    /// <summary>Twice the difference between the log likelihoods, which is also the difference between the deviances.</summary>
    LikelihoodRatio,

    /// <summary>The squared differences between the two sets of fitted counts, each divided by the smaller model's count.</summary>
    /// <remarks>This is not the difference between the Pearson statistics of the two fits.</remarks>
    Pearson,

    /// <summary>Rao's efficient score statistic, which uses only the smaller model's fitted counts.</summary>
    Score
}
