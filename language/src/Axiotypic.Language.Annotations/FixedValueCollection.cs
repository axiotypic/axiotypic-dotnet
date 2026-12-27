// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Collections.Generic;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// A collection that refuses edits. <see cref="ReadOnlyValueCollection{T}"/> accepts them through
/// <see cref="ICollection{T}"/>, so that a deserializer can fill it, but the type that stores the collection would not
/// see them. It could not check a new value, or update what it derives from the items.
/// </summary>
/// <param name="items">The items. Nothing else may keep this list.</param>
internal sealed class FixedValueCollection<T>(List<T> items)
    : ReadOnlyValueCollection<T>(items, noCopy: true), ICollection<T>
{
    bool ICollection<T>.IsReadOnly => true;

    void ICollection<T>.Add(T item) => ThrowReadOnly();

    void ICollection<T>.Clear() => ThrowReadOnly();

    bool ICollection<T>.Remove(T item)
    {
        ThrowReadOnly();
        return false;
    }

    /// <summary>
    /// Returns a snapshot of the items. Only collections known to own their storage can be reused.
    /// </summary>
    public static ReadOnlyValueCollection<T> From(ReadOnlyValueCollection<T> value)
    {
        // A read-only view can reflect changes to the list behind it.
        return value is FixedValueCollection<T> || ReferenceEquals(value, Empty)
            ? value
            : new FixedValueCollection<T>([.. value.AsSpan()]);
    }

    public static FixedValueCollection<T> CopyOf(IEnumerable<T> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return new([.. values]);
    }

    [DoesNotReturn]
    private static void ThrowReadOnly()
    {
        throw new NotSupportedException("Cannot change a read-only collection.");
    }
}
