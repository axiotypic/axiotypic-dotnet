// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.Language.Annotations.Serialization;
using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// An ordered, editable list of features. Each name and layer pair must be unique.
/// For example, <c>Number[psor]</c> and <c>Number</c> can both occur.
/// </summary>
[JsonConverter(typeof(JsonStringWordFeatureCollectionConverter))]
[CollectionBuilder(typeof(WordFeatureCollection), nameof(Create))]
public sealed class WordFeatureCollection
    : IList<WordFeature>,
      IKeyedCollectionFactory<WordFeatureCollection, WordFeature>,
      ISpanParsable<WordFeatureCollection>,
      ISpanFormattable
{
    private readonly List<WordFeature> _features;

    /// <summary>
    /// Initializes a new, empty <see cref="WordFeatureCollection"/>.
    /// </summary>
    public WordFeatureCollection()
    {
        _features = [];
    }

    /// <summary>
    /// Initializes a new <see cref="WordFeatureCollection"/> containing the specified features.
    /// </summary>
    /// <exception cref="ArgumentNullException">The sequence or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Two features have the same name and layer.</exception>
    public WordFeatureCollection(IEnumerable<WordFeature> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        _features = [.. features];
        CheckFeatures(nameof(features));
    }

    WordFeatureCollection IKeyedCollectionFactory<WordFeatureCollection, WordFeature>.FromItems(IEnumerable<WordFeature> items) => new(items);

    /// <summary>
    /// Copies the items into a new collection.
    /// </summary>
    /// <exception cref="ArgumentNullException">An item is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Two features have the same name and layer.</exception>
    public static WordFeatureCollection Create(ReadOnlySpan<WordFeature> items)
    {
        var result = new WordFeatureCollection();
        result._features.AddRange(items);
        result.CheckFeatures(nameof(items));
        return result;
    }

    /// <inheritdoc cref="Create(ReadOnlySpan{WordFeature})"/>
    public static WordFeatureCollection Create(Span<WordFeature> items)
    {
        return Create((ReadOnlySpan<WordFeature>)items);
    }

    /// <inheritdoc/>
    public int Count => _features.Count;

    /// <inheritdoc/>
    public bool IsReadOnly => ((ICollection<WordFeature>)_features).IsReadOnly;

    /// <inheritdoc/>
    public WordFeature this[int index]
    {
        get => _features[index];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            EnsureDoesNotContainName(value, index);
            _features[index] = value;
        }
    }

    /// <inheritdoc/>
    public void Add(WordFeature item)
    {
        ArgumentNullException.ThrowIfNull(item);
        EnsureDoesNotContainName(item);
        _features.Add(item);
    }

    /// <inheritdoc/>
    public void Clear()
    {
        _features.Clear();
    }

    /// <summary>
    /// Returns <see langword="true"/> if the collection contains a feature of the word itself with
    /// the specified name. A layered feature of that name (<c>Number[psor]</c> for <c>Number</c>)
    /// does not count.
    /// </summary>
    public bool ContainsName(AlphaNumericCode name)
    {
        return ContainsKey(name);
    }

    private bool ContainsKey(WordFeatureKey key, int exceptIndex = -1)
    {
        for (var i = 0; i < _features.Count; i++)
        {
            if (i != exceptIndex && _features[i].Key == key)
            {
                return true;
            }
        }

        return false;
    }

    private void EnsureDoesNotContainName(WordFeature item, int exceptIndex = -1)
    {
        if (ContainsKey(item.Key, exceptIndex))
        {
            ThrowRepeatedName(item);
        }
    }

    private static void ThrowRepeatedName(WordFeature item)
    {
        ThrowHelper.ThrowInvalidOperationException(
            $"{nameof(WordFeatureCollection)} already contains a feature named {item.Key}.");
    }

    /// <inheritdoc/>
    public bool Contains(WordFeature item)
    {
        return _features.Contains(item);
    }

    /// <inheritdoc/>
    public int IndexOf(WordFeature item)
    {
        return _features.IndexOf(item);
    }

    /// <inheritdoc/>
    public void Insert(int index, WordFeature item)
    {
        ArgumentNullException.ThrowIfNull(item);
        EnsureDoesNotContainName(item);
        _features.Insert(index, item);
    }

    /// <inheritdoc/>
    public void RemoveAt(int index)
    {
        _features.RemoveAt(index);
    }

    /// <inheritdoc/>
    public void CopyTo(WordFeature[] array, int arrayIndex)
    {
        _features.CopyTo(array, arrayIndex);
    }

    /// <summary>
    /// Returns a read-only snapshot of this collection.
    /// </summary>
    public ReadOnlyWordFeatureCollection AsReadOnly()
    {
        return Count == 0 ? ReadOnlyWordFeatureCollection.Empty : new(_features);
    }

    /// <inheritdoc/>
    public IEnumerator<WordFeature> GetEnumerator()
    {
        return _features.GetEnumerator();
    }

    /// <inheritdoc/>
    public bool Remove(WordFeature item)
    {
        return _features.Remove(item);
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return _features.GetEnumerator();
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return WordFeatureSerializer.SerializeToString(this);
    }

    /// <summary>
    /// Parses a <see cref="WordFeatureCollection"/> from the specified character span.
    /// </summary>
    public static WordFeatureCollection Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, null);
    }

    /// <inheritdoc/>
    public static WordFeatureCollection Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var result))
        {
            return result;
        }

        return ThrowHelper.ThrowFormatException<WordFeatureCollection>(
            $"Invalid {nameof(WordFeatureCollection)} value.");
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out WordFeatureCollection result)
    {
        result = new();
        if (ConlluText.TryFillItems(s, trimEnd: true, result._features)
            && result.FindRepeatedFeature(nameof(s)) is null)
        {
            return true;
        }

        result = default;
        return false;
    }

    private void CheckFeatures(string paramName)
    {
        if (FindRepeatedFeature(paramName) is { } repeated)
        {
            ThrowRepeatedName(repeated);
        }
    }

    private WordFeature? FindRepeatedFeature(string paramName)
    {
        if (_features.Count == 1)
        {
            ArgumentNullException.ThrowIfNull(_features[0], paramName);
            return null;
        }

        var keys = new HashSet<WordFeatureKey>(_features.Count);
        foreach (var feature in _features)
        {
            ArgumentNullException.ThrowIfNull(feature, paramName);
            if (!keys.Add(feature.Key))
            {
                return feature;
            }
        }

        return null;
    }

    /// <summary>
    /// Parses a <see cref="WordFeatureCollection"/> from the specified string.
    /// </summary>
    public static WordFeatureCollection Parse(string s)
    {
        return Parse(s, null);
    }

    /// <summary>
    /// Parses a <see cref="WordFeatureCollection"/> from the specified string using the invariant culture.
    /// </summary>
    public static WordFeatureCollection ParseInvariant(string s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static WordFeatureCollection Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s, nameof(s));
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out WordFeatureCollection result)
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
