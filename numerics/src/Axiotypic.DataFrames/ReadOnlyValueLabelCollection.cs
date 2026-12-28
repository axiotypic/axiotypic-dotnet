// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames;

/// <summary>
/// Type-erased base for <see cref="ReadOnlyValueLabelCollection{T}"/>. Most callers
/// should work with the generic form; the non-generic base exists primarily for
/// serialization and runtime polymorphism.
/// </summary>
[JsonConverter(typeof(ReadOnlyValueLabelCollectionJsonConverter))]
public abstract class ReadOnlyValueLabelCollection : IReadOnlyValueLabelCollection
{
    /// <summary>Initializes the base class.</summary>
    protected internal ReadOnlyValueLabelCollection()
    {
    }

    /// <summary>Creates a read-only collection with the pairs in <paramref name="valueLabels"/>.</summary>
    /// <exception cref="ArgumentNullException">The collection, a value or a label is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value or a label occurs twice.</exception>
    public static ReadOnlyValueLabelCollection<T> Create<T>(IEnumerable<ValueLabel<T>> valueLabels)
        where T : IEquatable<T>
    {
        if (valueLabels is ReadOnlyListCollection<ValueLabel<T>> readOnlyValueLabels)
        {
            return new ReadOnlyValueLabelCollection<T>(readOnlyValueLabels, nameof(valueLabels));
        }

        return new ReadOnlyValueLabelCollection<T>(valueLabels);
    }

    /// <summary>Copies the pairs in <paramref name="span"/>. Collection expressions call this method.</summary>
    /// <exception cref="ArgumentNullException">A value or a label is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value or a label occurs twice.</exception>
    public static ReadOnlyValueLabelCollection<T> Create<T>(ReadOnlySpan<ValueLabel<T>> span)
        where T : IEquatable<T>
    {
        if (span.Length == 0)
        {
            return ReadOnlyValueLabelCollection<T>.Empty;
        }

        return new ReadOnlyValueLabelCollection<T>(ReadOnlyListCollection.Create(span), nameof(span));
    }
}
