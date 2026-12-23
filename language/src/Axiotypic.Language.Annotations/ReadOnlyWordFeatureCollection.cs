// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.Language.Annotations.Serialization;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// A read-only list of <see cref="WordFeature"/>.
/// </summary>
[JsonConverter(typeof(JsonStringReadOnlyWordFeatureCollectionConverter))]
[CollectionBuilder(typeof(ReadOnlyWordFeatureCollection), nameof(Create))]
public sealed class ReadOnlyWordFeatureCollection
    : IReadOnlyList<WordFeature>,
      IEquatable<ReadOnlyWordFeatureCollection>,
      ISpanParsable<ReadOnlyWordFeatureCollection>,
      ISpanFormattable
{
    /// <summary>
    /// An empty <see cref="ReadOnlyWordFeatureCollection"/>.
    /// </summary>
    public static readonly ReadOnlyWordFeatureCollection Empty = new();

    private readonly WordFeatureCollection _features;

    private ReadOnlyWordFeatureCollection()
    {
        _features = [];
    }

    // Keeps the collection rather than a copy, so nothing else may hold it.
    private ReadOnlyWordFeatureCollection(WordFeatureCollection features)
    {
        _features = features;
    }

    /// <summary>
    /// Initializes a new <see cref="ReadOnlyWordFeatureCollection"/> with the specified features.
    /// </summary>
    public ReadOnlyWordFeatureCollection(IEnumerable<WordFeature> features)
    {
        _features = new(features);
    }

    /// <summary>
    /// Creates a new <see cref="ReadOnlyWordFeatureCollection"/> containing the specified items.
    /// </summary>
    public static ReadOnlyWordFeatureCollection Create(ReadOnlySpan<WordFeature> items)
    {
        if (items.IsEmpty)
        {
            return Empty;
        }

        var list = new List<WordFeature>(items.Length);

        list.AddRange(items);
        return new(list);
    }

    /// <summary>
    /// Creates a new <see cref="ReadOnlyWordFeatureCollection"/> containing the specified items.
    /// </summary>
    public static ReadOnlyWordFeatureCollection Create(Span<WordFeature> items)
    {
        return Create((ReadOnlySpan<WordFeature>)items);
    }

    /// <inheritdoc/>
    public int Count => _features.Count;

    /// <inheritdoc/>
    public WordFeature this[int index] => _features[index];

    /// <inheritdoc/>
    public IEnumerator<WordFeature> GetEnumerator()
    {
        return _features.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return _features.GetEnumerator();
    }

    /// <summary>
    /// Indicates whether this collection holds the same features, in the same order, as
    /// <paramref name="other"/>. The type is immutable and carries no identity beyond its
    /// features, so it compares by value — change tracking over a list of these depends on it.
    /// </summary>
    public bool Equals(ReadOnlyWordFeatureCollection? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || other.Count != Count)
        {
            return false;
        }

        for (var i = 0; i < Count; i++)
        {
            if (!_features[i].Equals(other._features[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as ReadOnlyWordFeatureCollection);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();

        for (var i = 0; i < Count; i++)
        {
            hash.Add(_features[i]);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return WordFeatureSerializer.SerializeToString(this);
    }

    /// <summary>
    /// Parses a <see cref="ReadOnlyWordFeatureCollection"/> from the specified character span.
    /// </summary>
    public static ReadOnlyWordFeatureCollection Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static ReadOnlyWordFeatureCollection Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<ReadOnlyWordFeatureCollection>(
            $"Cannot parse '{s}' as {nameof(ReadOnlyWordFeatureCollection)}.");
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out ReadOnlyWordFeatureCollection result)
    {
        if (WordFeatureCollection.TryParse(s, provider, out var features))
        {
            result = new(features);
            return true;
        }

        result = default;
        return false;
    }

    /// <summary>
    /// Parses a <see cref="ReadOnlyWordFeatureCollection"/> from the specified string.
    /// </summary>
    public static ReadOnlyWordFeatureCollection Parse(string s)
    {
        return Parse(s, null);
    }

    /// <summary>
    /// Parses a <see cref="ReadOnlyWordFeatureCollection"/> from the specified string using the invariant culture.
    /// </summary>
    public static ReadOnlyWordFeatureCollection ParseInvariant(string s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static ReadOnlyWordFeatureCollection Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s, nameof(s));
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out ReadOnlyWordFeatureCollection result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <inheritdoc/>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        return WordFeatureSerializer.TrySerialize(destination, _features, out charsWritten);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return WordFeatureSerializer.SerializeToString(_features);
    }
}
