// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// An optional contract for a custom set to share its membership rules with category counts and copies.
/// </summary>
/// <remarks>
/// Implement this alongside <see cref="ISet{T}"/> or <see cref="IReadOnlySet{T}"/>. The comparer must
/// agree with the set's membership tests and remain valid independently of the set's contents.
/// </remarks>
public interface ICategorySetComparerProvider<T>
{
    /// <summary>Gets the equality comparer that identifies equivalent categories.</summary>
    IEqualityComparer<T> Comparer { get; }
}
