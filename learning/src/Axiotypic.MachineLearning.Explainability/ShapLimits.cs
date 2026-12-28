// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

/// <summary>Limits and optional progress for one explanation. All three limits must be positive.</summary>
public sealed record ShapLimits
{
    /// <summary>Maximum number of rows in one prediction call. The default is 256.</summary>
    public int MaxBatchRows { get; init; } = 256;

    /// <summary>Maximum number of rows scored across all calls. The default is ten million.</summary>
    public long MaxEvaluations { get; init; } = 10_000_000;

    /// <summary>Maximum bytes of array data for the result and working buffers. The default is 64 MiB.</summary>
    /// <remarks>Excludes object headers, the caller's data and memory used by the model itself.</remarks>
    public long MaxBytes { get; init; } = 64 * 1024 * 1024;

    /// <summary>Optional monitor for the prediction batches and pairs of orders in one call.</summary>
    /// <remarks>
    /// Only the methods of <see cref="Shap"/> report progress. Other explanations that take these limits do not use it.
    /// Leave null to reuse the limits without tracking progress. A second explanation of <see cref="Shap"/> with the
    /// same monitor throws <see cref="InvalidOperationException"/>. Copying the limits also copies the monitor reference.
    /// </remarks>
    public ShapProgress? Progress { get; init; }

    internal void CheckPositive(string parameter)
    {
        if (MaxBatchRows < 1 || MaxEvaluations < 1 || MaxBytes < 1)
        {
            throw new ArgumentOutOfRangeException(parameter, "All limits must be positive.");
        }
    }
}
