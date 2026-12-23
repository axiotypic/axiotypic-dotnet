// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Language.Annotations.Serialization;
using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// A read-only keyed collection of <see cref="WordFeature"/>, indexed by <see cref="WordFeatureKey"/>:
/// feature name and, for a layered feature, its layer.
/// </summary>
/// <remarks>
/// <c>Number=Sing|Number[psor]=Plur</c> holds two features. A lookup by a bare
/// <see cref="AlphaNumericCode"/> or <see cref="UniversalFeatureName"/> finds the word's own feature
/// (<c>Number=Sing</c>), never a layered one; look up a layered feature by its full key.
/// </remarks>
[CollectionBuilder(typeof(ReadOnlyWordFeatureValueCollection), nameof(Create))]
[JsonConverter(typeof(JsonKeyedCollectionConverter<ReadOnlyWordFeatureValueCollection, WordFeature, JsonStringWordFeatureConverter>))]
public sealed class ReadOnlyWordFeatureValueCollection
    : ReadOnlyKeyedValueCollection<WordFeatureKey, WordFeature>,
      ISpanParsable<ReadOnlyWordFeatureValueCollection>,
      ISpanFormattable
{
    /// <summary>
    /// A shared empty <see cref="ReadOnlyWordFeatureValueCollection"/> that rejects changes. Use <c>[]</c> for one to edit
    /// through <see cref="ICollection{T}"/>.
    /// </summary>
    public static readonly ReadOnlyWordFeatureValueCollection Empty = new(isReadOnly: true);

    /// <summary>
    /// Initializes a new empty <see cref="ReadOnlyWordFeatureValueCollection"/>.
    /// </summary>
    public ReadOnlyWordFeatureValueCollection()
    {
    }

    private ReadOnlyWordFeatureValueCollection(bool isReadOnly) : base(isReadOnly)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="ReadOnlyWordFeatureValueCollection"/> with the items in <paramref name="list"/>.
    /// </summary>
    public ReadOnlyWordFeatureValueCollection(IEnumerable<WordFeature> list) : base(list)
    {
    }

    /// <inheritdoc/>
    protected override WordFeatureKey GetKeyForItem(WordFeature item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new(item.Name, item.Layer);
    }

    /// <summary>
    /// Creates a new <see cref="ReadOnlyWordFeatureValueCollection"/> containing the specified items.
    /// </summary>
    public static ReadOnlyWordFeatureValueCollection Create(ReadOnlySpan<WordFeature> items)
    {
        var list = new List<WordFeature>(items.Length);

        list.AddRange(items);
        return new(list);
    }

    /// <summary>
    /// Creates a new <see cref="ReadOnlyWordFeatureValueCollection"/> containing the specified items.
    /// </summary>
    public static ReadOnlyWordFeatureValueCollection Create(Span<WordFeature> items)
    {
        return Create((ReadOnlySpan<WordFeature>)items);
    }
    /// <inheritdoc/>
    public override string ToString()
    {
        return WordFeatureSerializer.SerializeToString(this);
    }

    /// <summary>
    /// Parses a <see cref="ReadOnlyWordFeatureValueCollection"/> from the specified character span.
    /// </summary>
    public static ReadOnlyWordFeatureValueCollection Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static ReadOnlyWordFeatureValueCollection Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<ReadOnlyWordFeatureValueCollection>(
            $"Cannot parse '{s}' as {nameof(ReadOnlyWordFeatureValueCollection)}.");
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out ReadOnlyWordFeatureValueCollection result)
    {
        // A repeated feature is refused here as a parse failure, not left to throw from the keying.
        if (WordFeatureSerializer.TryDeserialize(s, out var features)
            && !WordFeatureCollection.HasDuplicateFeatureNames(features))
        {
            result = [.. features];
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>
    /// Parses a <see cref="ReadOnlyWordFeatureValueCollection"/> from the specified string.
    /// </summary>
    public static ReadOnlyWordFeatureValueCollection Parse(string s)
    {
        return Parse(s, null);
    }

    /// <summary>
    /// Parses a <see cref="ReadOnlyWordFeatureValueCollection"/> from the specified string using the invariant culture.
    /// </summary>
    public static ReadOnlyWordFeatureValueCollection ParseInvariant(string s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static ReadOnlyWordFeatureValueCollection Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s, nameof(s));
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out ReadOnlyWordFeatureValueCollection result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <inheritdoc/>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        return WordFeatureSerializer.TrySerialize(destination, this, out charsWritten);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return WordFeatureSerializer.SerializeToString(this);
    }
}
