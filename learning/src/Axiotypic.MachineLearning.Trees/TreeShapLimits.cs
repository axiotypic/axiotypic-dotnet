// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Sets positive work and storage limits for <see cref="TreeShap.Exact"/>.</summary>
/// <remarks>Row counts and array sizes are checked before predicting. Node visits are counted as the
/// algorithm walks the trees. Exceeding any limit stops the calculation without a partial result.</remarks>
public sealed record TreeShapLimits
{
    /// <summary>Maximum number of reference and query rows combined. The default is ten million.</summary>
    public long MaxEvaluations { get; init; } = 10_000_000;

    /// <summary>Gets the maximum number of split and leaf visits across predictions and paired walks.
    /// The default is one hundred million.</summary>
    public int MaxNodeVisits { get; init; } = 100_000_000;

    /// <summary>Maximum bytes of array data for the result and workspace. The default is 64 MiB.</summary>
    /// <remarks>Excludes object headers, the model and the caller's matrices.</remarks>
    public long MaxBytes { get; init; } = 64 * 1024 * 1024;
}
