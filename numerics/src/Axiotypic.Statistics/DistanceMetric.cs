// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The distance or dissimilarity between two observations.</summary>
public enum DistanceMetric
{
    /// <summary>The square root of the sum of squared differences.</summary>
    Euclidean,
    /// <summary>The sum of squared differences.</summary>
    SquaredEuclidean,
    /// <summary>The sum of absolute differences, also called city block distance.</summary>
    Manhattan,
    /// <summary>The largest absolute difference.</summary>
    Chebyshev,
    /// <summary>One minus the cosine of the angle between the vectors.</summary>
    Cosine,
    /// <summary>One minus the Pearson correlation of the vectors.</summary>
    Correlation,
}
