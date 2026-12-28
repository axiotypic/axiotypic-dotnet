// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What a replay says about the numbers in an earlier record.</summary>
public enum ReplayResult
{
    /// <summary>The numbers are equal, or they differ by no more than the tolerance that applies.</summary>
    Match,

    /// <summary>The numbers differ by more than that, or they have another meaning. This does not say why.</summary>
    Mismatch,

    /// <summary>
    /// The runs cannot answer the question. A method gave no estimate in one of them, or the numbers differ, the environments
    /// differ too, and there is no tolerance.
    /// </summary>
    Inconclusive,
}
