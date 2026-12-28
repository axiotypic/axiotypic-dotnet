// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// Type-erased read-only contract over a category set. The non-generic interface
/// is implemented by both <see cref="CategorySet{T}"/> and
/// <see cref="ReadOnlyCategorySet{T}"/> so the metadata can be queried without
/// knowing the element type.
/// </summary>
public interface IReadOnlyCategorySet
{
    /// <summary>Gets <see langword="true"/> when the set contains no elements.</summary>
    bool IsEmpty { get; }

    /// <summary>
    /// Gets whether the categories have an order, from the lowest to the highest. Data with ordered
    /// categories is ordinal, and data with unordered categories is nominal.
    /// </summary>
    bool IsOrdered => false;
}
