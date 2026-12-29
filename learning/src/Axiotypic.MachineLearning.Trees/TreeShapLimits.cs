// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Positive work and storage limits for <see cref="TreeShap.Exact"/>.</summary>
public sealed record TreeShapLimits
{
    /// <summary>Maximum number of reference and query rows combined. The default is ten million.</summary>
    public long MaxEvaluations { get; init; } = 10_000_000;

    /// <summary>Maximum node visits across predictions and explanations. The default is one hundred million.</summary>
    public int MaxNodeVisits { get; init; } = 100_000_000;

    /// <summary>Maximum bytes of array data for the result and workspace. The default is 64 MiB.</summary>
    /// <remarks>Excludes object headers, the model and the caller's matrices.</remarks>
    public long MaxBytes { get; init; } = 64 * 1024 * 1024;
}
