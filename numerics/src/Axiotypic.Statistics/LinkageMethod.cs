// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Defines the dissimilarity between two clusters.</summary>
public enum LinkageMethod
{
    /// <summary>The smallest pairwise distance.</summary>
    Single,
    /// <summary>The largest pairwise distance.</summary>
    Complete,
    /// <summary>The mean distance over all cross-cluster pairs (UPGMA).</summary>
    Average,
    /// <summary>The mean of the two child distances with equal weight per child (WPGMA).</summary>
    Weighted,
    /// <summary>
    /// Minimizes the increase in within-cluster sum of squares. The merge distance is the square root of twice that
    /// increase. Requires Euclidean observations.
    /// </summary>
    Ward,
}
