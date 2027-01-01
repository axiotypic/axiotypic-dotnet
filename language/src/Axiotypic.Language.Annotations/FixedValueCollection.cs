// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// A collection known to own its backing list. A derived collection supplied by a caller might be a live view.
/// </summary>
/// <param name="items">The items. Nothing else may keep this list.</param>
internal sealed class FixedValueCollection<T>(List<T> items)
    : ReadOnlyValueCollection<T>(items, CollectionOwnership.Transfer)
{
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
}
