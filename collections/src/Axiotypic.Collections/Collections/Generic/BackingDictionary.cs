// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Finds the <see cref="Dictionary{TKey, TValue}"/> behind a sequence of entries.
/// </summary>
internal static class BackingDictionary
{
    /// <summary>
    /// Returns the dictionary that holds the entries of <paramref name="source"/>, or <see langword="null"/> if
    /// there is none. <see cref="Dictionary{TKey, TValue}"/> can copy another one without hashing its keys again.
    /// </summary>
    public static Dictionary<TKey, TValue>? Find<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>> source)
        where TKey : notnull
    {
        // Subclasses can reimplement the dictionary interfaces with a different view of the entries.
        return source switch
        {
            Dictionary<TKey, TValue> value when value.GetType() == typeof(Dictionary<TKey, TValue>) => value,
            ValueDictionary<TKey, TValue> value => value.InnerDictionary,
            ReadOnlyValueDictionary<TKey, TValue> value when value.GetType() == typeof(ReadOnlyValueDictionary<TKey, TValue>) => value.InnerDictionary,
            _ => null
        };
    }
}
