// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Collections.Generic;

// Framework key and value collections expose the mutable dictionary or tree through ICollection.SyncRoot.
// Delegate queries and copies to keep the view live and preserve the dictionary's key comparer.
internal sealed class DictionaryView<T>(ICollection<T> items) : IReadOnlyCollection<T>, ICollection<T>, ICollection
{
    public int Count => items.Count;
    public bool IsReadOnly => true;
    public bool Contains(T item) => items.Contains(item);

    public void CopyTo(T[] array, int arrayIndex)
    {
        CopyDestination.Validate(array, arrayIndex);
        items.CopyTo(array, arrayIndex);
    }

    void ICollection.CopyTo(Array array, int index)
    {
        CopyDestination.Validate(array, index);
        ((ICollection)items).CopyTo(array, index);
    }

    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;
    public IEnumerator<T> GetEnumerator() => items.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    void ICollection<T>.Add(T item) => throw ReadOnlyGuard.Error();
    void ICollection<T>.Clear() => throw ReadOnlyGuard.Error();
    bool ICollection<T>.Remove(T item) => throw ReadOnlyGuard.Error();
}
