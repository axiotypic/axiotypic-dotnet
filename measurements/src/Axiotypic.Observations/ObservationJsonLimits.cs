// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Observations;

/// <summary>Resource limits for reading a single typed batch.</summary>
public sealed class ObservationJsonLimits
{
    /// <summary>Sets positive byte and depth limits and a nonnegative row limit.</summary>
    public ObservationJsonLimits(int maxBytes, int maxDepth, int maxRows)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDepth);
        ArgumentOutOfRangeException.ThrowIfNegative(maxRows);
        MaxBytes = maxBytes;
        MaxDepth = maxDepth;
        MaxRows = maxRows;
    }

    /// <summary>Maximum number of UTF-8 bytes.</summary>
    public int MaxBytes { get; }

    /// <summary>Maximum JSON nesting depth.</summary>
    public int MaxDepth { get; }

    /// <summary>Maximum number of rows, including missing results.</summary>
    public int MaxRows { get; }
}
