// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>Explicit resource limits for one catalogue document, including all its codebooks.</summary>
public sealed class CatalogueJsonLimits
{
    /// <summary>Sets positive byte and depth limits and nonnegative definition and category limits.</summary>
    public CatalogueJsonLimits(int maxBytes, int maxDepth, int maxDefinitions, int maxCategories)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDepth);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDefinitions);
        ArgumentOutOfRangeException.ThrowIfNegative(maxCategories);
        MaxBytes = maxBytes;
        MaxDepth = maxDepth;
        MaxDefinitions = maxDefinitions;
        MaxCategories = maxCategories;
    }

    /// <summary>Maximum encoded size in UTF-8 bytes.</summary>
    public int MaxBytes { get; }

    /// <summary>Maximum JSON nesting depth.</summary>
    public int MaxDepth { get; }

    /// <summary>Maximum number of definition entries before deduplication.</summary>
    public int MaxDefinitions { get; }

    /// <summary>Maximum total number of categories across all definitions.</summary>
    public int MaxCategories { get; }
}
