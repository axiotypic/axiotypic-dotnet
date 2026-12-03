// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Represents a list of items that can also be retrieved by an associated key.
/// </summary>
/// <typeparam name="TKey">The key type.</typeparam>
/// <typeparam name="TItem">The item type.</typeparam>
public interface IKeyedCollection<TKey, TItem>
    : IList<TItem>, IList, IReadOnlyList<TItem>, IReadOnlyKeyedCollection<TKey, TItem>
    where TKey : notnull
{
}
