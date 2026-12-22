// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Observations;

/// <summary>Explicit resource limits for a dataset, including definitions and all batches.</summary>
public sealed class ObservationDatasetLimits
{
    /// <summary>Sets positive byte and depth limits and nonnegative collection limits.</summary>
    public ObservationDatasetLimits(int maxBytes, int maxDepth, int maxDefinitions, int maxCategories,
        int maxBatches, int maxRows)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDepth);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDefinitions);
        ArgumentOutOfRangeException.ThrowIfNegative(maxCategories);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBatches);
        ArgumentOutOfRangeException.ThrowIfNegative(maxRows);
        MaxBytes = maxBytes;
        MaxDepth = maxDepth;
        MaxDefinitions = maxDefinitions;
        MaxCategories = maxCategories;
        MaxBatches = maxBatches;
        MaxRows = maxRows;
    }

    /// <summary>Maximum encoded size in UTF-8 bytes.</summary>
    public int MaxBytes { get; }

    /// <summary>Maximum JSON nesting depth.</summary>
    public int MaxDepth { get; }

    /// <summary>Maximum number of definition entries before deduplication.</summary>
    public int MaxDefinitions { get; }

    /// <summary>Maximum total number of categories across all definitions.</summary>
    public int MaxCategories { get; }

    /// <summary>Maximum number of batches, including empty ones.</summary>
    public int MaxBatches { get; }

    /// <summary>Maximum total number of rows across all batches, including missing results.</summary>
    public int MaxRows { get; }
}
