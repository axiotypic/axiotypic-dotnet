// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Statistics.Regression;

/// <summary>Controls for a full-rank binomial or Poisson fit.</summary>
public sealed record CountFitOptions
{
    internal const int DefaultIterations = 50;
    internal const double DefaultTolerance = 1e-9;

    /// <summary>Gets the maximum number of scoring iterations.</summary>
    [JsonRequired]
    public int MaxIterations { get; init; } = DefaultIterations;
    /// <summary>Gets the largest allowed full-step change of any fitted linear predictor.</summary>
    [JsonRequired]
    public double Tolerance { get; init; } = DefaultTolerance;
    /// <summary>Gets the optional additional full-rank check with <see cref="DesignRank.Find"/>.</summary>
    /// <remarks>Null uses only the solver's numerical rank test. Neither test drops columns.</remarks>
    [JsonRequired]
    public double? RankTolerance { get; init; }

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxIterations);
        if (Tolerance is not (> 0 and < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(Tolerance));
        }

        if (RankTolerance is not (null or (> 0 and < 1)))
        {
            throw new ArgumentOutOfRangeException(nameof(RankTolerance));
        }
    }
}
