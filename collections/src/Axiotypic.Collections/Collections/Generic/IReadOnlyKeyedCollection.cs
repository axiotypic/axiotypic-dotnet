// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Represents a read-only list of items that can also be retrieved by an associated key.
/// </summary>
/// <typeparam name="TKey">The key type.</typeparam>
/// <typeparam name="TItem">The item type.</typeparam>
/// <remarks>
/// With <see cref="int"/> keys, <c>collection[0]</c> looks up the key 0. Cast to <see cref="IReadOnlyList{T}"/> to get
/// an item by position.
/// </remarks>
public interface IReadOnlyKeyedCollection<TKey, TItem>
    : IList<TItem>, System.Collections.IList, IReadOnlyList<TItem>
    where TKey : notnull
{
    /// <summary>
    /// Gets the item associated with the specified key.
    /// </summary>
    TItem this[TKey key] { get; }
}
