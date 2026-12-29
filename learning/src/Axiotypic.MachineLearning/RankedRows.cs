// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>A run of neighboring rows in a ranking, such as the first 100.</summary>
/// <param name="Count">The number of rows. In a ranking with weights, a run with a given weight or share counts every row
/// that a cut divides. Without weights, the count is the weight of the run, rounded up.</param>
/// <param name="HighestScore">The highest score among the rows.</param>
/// <param name="LowestScore">The lowest score among the rows.</param>
/// <param name="MeanScore">The mean score of the rows. This is the predicted rate if the scores are
/// probabilities.</param>
/// <param name="Positives">The number of positive rows. It is an average, and can be a fraction, if
/// <paramref name="TiedRows"/> is not 0. In a ranking with weights, this is the weight of the positive rows.</param>
/// <param name="Precision">The share of these rows that are positive, which is also the observed rate.</param>
/// <param name="Recall">The share of all positive rows that are among these rows, or NaN if no row is positive.</param>
/// <param name="TiedRows">The number of rows, inside and outside this run, whose equal scores the start or end of the
/// run divides. It is 0 if neither falls among equal scores. A cut at a given weight or share can also divide one row,
/// and then this is 1.</param>
public readonly record struct RankedRows(int Count, double HighestScore, double LowestScore, double MeanScore,
    double Positives, double Precision, double Recall, int TiedRows)
{
    /// <summary>Gets the total weight of the rows. Without weights, this is <see cref="Count"/>, unless
    /// <see cref="ScoreRanking.TopWeight"/> took only a part of a row.</summary>
    public double Weight { get; init; } = Count;
}
