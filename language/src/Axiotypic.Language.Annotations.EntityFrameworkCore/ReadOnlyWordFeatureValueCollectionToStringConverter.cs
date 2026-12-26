// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Axiotypic.Language.Annotations.EntityFrameworkCore;

/// <summary>
/// EF Core value converter that maps <see cref="ReadOnlyWordFeatureValueCollection"/> values to and from <see cref="string"/>.
/// </summary>
public sealed class ReadOnlyWordFeatureValueCollectionToStringConverter : ValueConverter<ReadOnlyWordFeatureValueCollection, string>
{
    /// <summary>
    /// Gets the default <see cref="ReadOnlyWordFeatureValueCollectionToStringConverter"/> instance.
    /// </summary>
    public static readonly ReadOnlyWordFeatureValueCollectionToStringConverter Default = new();

    /// <summary>
    /// Pass this comparer with <see cref="Default"/> to <c>HasConversion</c> to track in-place edits.
    /// </summary>
    public static ValueComparer<ReadOnlyWordFeatureValueCollection> Comparer { get; } = new(
        (left, right) => object.Equals(left, right),
        value => value.GetHashCode(),
        value => Snapshot(value));

    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyWordFeatureValueCollectionToStringConverter"/> class.
    /// </summary>
    public ReadOnlyWordFeatureValueCollectionToStringConverter() : base(v => ConvertTo(v), v => ConvertFrom(v))
    {
    }

    /// <summary>
    /// Converts a <see cref="ReadOnlyWordFeatureValueCollection"/> to its string representation.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static string ConvertTo(ReadOnlyWordFeatureValueCollection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.ToString();
    }

    /// <summary>
    /// Converts a string to a <see cref="ReadOnlyWordFeatureValueCollection"/> using invariant culture.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static ReadOnlyWordFeatureValueCollection ConvertFrom(string value)
    {
        return ReadOnlyWordFeatureValueCollection.ParseInvariant(value);
    }

    /// <summary>
    /// Copies the collection and each item's values for EF Core change tracking.
    /// </summary>
    /// <remarks>Public for EF Core model compilation.</remarks>
    public static ReadOnlyWordFeatureValueCollection Snapshot(ReadOnlyWordFeatureValueCollection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(value.Select(static item =>
            new WordFeature(item.Name, item.Layer, ReadOnlyValueCollection.CreateRange(item.Values))));
    }
}
