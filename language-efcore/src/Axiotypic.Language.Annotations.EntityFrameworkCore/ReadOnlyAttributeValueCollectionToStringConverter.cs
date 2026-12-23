// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

/// <summary>
/// EF Core value converter that maps <see cref="ReadOnlyAttributeValueCollection"/> values to and from <see cref="string"/>.
/// </summary>
public sealed class ReadOnlyAttributeValueCollectionToStringConverter : ValueConverter<ReadOnlyAttributeValueCollection, string>
{
    /// <summary>
    /// Gets the default <see cref="ReadOnlyAttributeValueCollectionToStringConverter"/> instance.
    /// </summary>
    public static readonly ReadOnlyAttributeValueCollectionToStringConverter Default = new();

    /// <summary>
    /// Pass this comparer with <see cref="Default"/> to <c>HasConversion</c> to track in-place edits.
    /// </summary>
    public static ValueComparer<ReadOnlyAttributeValueCollection> Comparer { get; } = new(
        (left, right) => object.Equals(left, right),
        value => value.GetHashCode(),
        value => Snapshot(value));

    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyAttributeValueCollectionToStringConverter"/> class.
    /// </summary>
    public ReadOnlyAttributeValueCollectionToStringConverter() : base(v => ConvertTo(v), v => ConvertFrom(v))
    {
    }

    /// <summary>
    /// Converts a <see cref="ReadOnlyAttributeValueCollection"/> to its string representation.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static string ConvertTo(ReadOnlyAttributeValueCollection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.ToString();
    }

    /// <summary>
    /// Converts a string to a <see cref="ReadOnlyAttributeValueCollection"/> using invariant culture.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static ReadOnlyAttributeValueCollection ConvertFrom(string value)
    {
        return ReadOnlyAttributeValueCollection.ParseInvariant(value);
    }

    /// <summary>
    /// Copies the collection and each item's values for EF Core change tracking.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static ReadOnlyAttributeValueCollection Snapshot(ReadOnlyAttributeValueCollection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(value.Select(static item =>
            new AttributeValue(item.Name, ReadOnlyValueCollection.CreateRange(item.Values))));
    }
}
