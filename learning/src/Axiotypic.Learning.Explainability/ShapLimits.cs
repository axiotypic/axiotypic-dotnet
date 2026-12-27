// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning.Explainability;

/// <summary>Limits on an explanation. All three limits must be positive.</summary>
public sealed record ShapLimits
{
    /// <summary>Maximum number of rows in one prediction call. The default is 256.</summary>
    public int MaxBatchRows { get; init; } = 256;

    /// <summary>Maximum number of rows scored across all calls. The default is ten million.</summary>
    public long MaxEvaluations { get; init; } = 10_000_000;

    /// <summary>Maximum bytes of array data for the result and working buffers. The default is 64 MiB.</summary>
    /// <remarks>Excludes object headers, the caller's data and memory used by the model itself.</remarks>
    public long MaxBytes { get; init; } = 64 * 1024 * 1024;
}
