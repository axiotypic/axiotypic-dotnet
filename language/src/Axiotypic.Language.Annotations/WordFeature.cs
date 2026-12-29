// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Hashing;
using Axiotypic.Language.Annotations.Serialization;
using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// A morphological feature with a name, optional layer and one or more values.
/// </summary>
/// <remarks>
/// The CoNLL-U representation is <c>Name=Value</c>, with multiple values separated by commas,
/// as in <c>Case=Acc,Dat</c>. A layered feature places its layer in brackets after the name,
/// as in <c>Number[psor]=Plur</c>. The name and layer together identify the feature.
/// See the <see href="https://universaldependencies.org/u/overview/morphology.html#features">Universal Dependencies
/// feature guidelines</see> for the meanings of names, values and layers.
/// </remarks>
[JsonConverter(typeof(JsonStringWordFeatureConverter))]
public sealed record WordFeature
    : ISpanFormattable,
      ISpanParsable<WordFeature>,
      ISpanSerializable<WordFeature>,
      IRepeatableHash64
{
    /// <summary>
    /// The maximum number of characters required to format a name, optional layer and one value.
    /// Features with multiple values may require a larger buffer.
    /// </summary>
    public static int MaxSerializedCharLength { get; } = (AlphaNumericCode.MaxSerializedCharLength * 3) + 3;

    private readonly ReadOnlyValueCollection<AlphaNumericCode> _values;

    /// <summary>
    /// Initializes a new <see cref="WordFeature"/> with the specified name and a snapshot of the values.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">There are no values, or the name or a value is empty.</exception>
    public WordFeature(AlphaNumericCode name, IEnumerable<AlphaNumericCode> values)
        : this(name, null, values)
    {
    }

    /// <inheritdoc cref="WordFeature(AlphaNumericCode, IEnumerable{AlphaNumericCode})"/>
    public WordFeature(AlphaNumericCode name, ReadOnlyValueCollection<AlphaNumericCode> values)
        : this(name, null, values)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="WordFeature"/> with the specified name, layer and a snapshot of the values.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">There are no values, or the name, the layer or a value is empty.</exception>
    public WordFeature(
        AlphaNumericCode name,
        AlphaNumericCode? layer,
        IEnumerable<AlphaNumericCode> values)
        : this(name, layer, FixedValueCollection<AlphaNumericCode>.CopyOf(values))
    {
    }

    /// <inheritdoc cref="WordFeature(AlphaNumericCode, AlphaNumericCode?, IEnumerable{AlphaNumericCode})"/>
    public WordFeature(
        AlphaNumericCode name,
        AlphaNumericCode? layer,
        ReadOnlyValueCollection<AlphaNumericCode> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        values = FixedValueCollection<AlphaNumericCode>.From(values);

        // The default value of a code is empty.
        if (name.Length == 0)
        {
            ThrowHelper.ThrowArgumentException(nameof(name), "A feature name cannot be empty.");
        }

        if (layer is { Length: 0 })
        {
            ThrowHelper.ThrowArgumentException(nameof(layer), "A feature layer cannot be empty.");
        }

        if (values.Count == 0 || values.Any(v => v.Length == 0))
        {
            ThrowHelper.ThrowArgumentException(nameof(values), "A feature must have at least one value, and no value can be empty.");
        }

        Name = name;
        Layer = layer;
        _values = values;
    }

    /// <summary>
    /// Gets the name of the feature, without its layer.
    /// </summary>
    public AlphaNumericCode Name { get; }

    /// <summary>
    /// Gets the layer, such as <c>psor</c> for the possessor in <c>Number[psor]=Plur</c>,
    /// or <see langword="null"/> for a feature of the word itself.
    /// </summary>
    public AlphaNumericCode? Layer { get; }

    internal WordFeatureKey Key => new(Name, Layer);

    /// <summary>
    /// Gets the value specified for the feature. If more than one value is specified, this only
    /// returns the first value.
    /// </summary>
    public AlphaNumericCode FirstValue => _values[0];

    /// <summary>
    /// Gets the values specified for the feature.
    /// </summary>
    public ReadOnlyValueCollection<AlphaNumericCode> Values => _values;

    internal int GetCharCount()
    {
        // Count the brackets around a layer and the equals sign or comma before each value.
        var count = Name.Length + (Layer is { } layer ? layer.Length + 2 : 0);
        foreach (var value in _values)
        {
            count = checked(count + 1 + value.Length);
        }

        return count;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(null, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return ConlluText.Format(this, format);
    }

    /// <inheritdoc/>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        charsWritten = 0;
        var writer = new ConlluWriter(destination);

        if (!(writer.TryWrite(Name, format)
            && (Layer is not { } layer || (writer.TryWrite('[') && writer.TryWrite(layer, format) && writer.TryWrite(']')))
            && writer.TryWrite('=')
            && writer.TryWriteItems(_values, ',', format)))
        {
            return false;
        }

        charsWritten = writer.Length;
        return true;
    }

    /// <summary>
    /// Parses a <see cref="WordFeature"/> from the specified character span.
    /// </summary>
    public static WordFeature Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static WordFeature Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var value))
        {
            return value;
        }

        return ThrowHelper.ThrowFormatException<WordFeature>($"Invalid {nameof(WordFeature)} value.");
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        [MaybeNullWhen(false)] out WordFeature result)
    {
        return TryParse(s, CultureInfo.InvariantCulture, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out WordFeature result)
    {
        result = default;
        var separator = s.IndexOf('=');

        if (separator <= 0 || !TryParseName(s[..separator], provider, out var name, out var layer))
        {
            return false;
        }

        var values = new List<AlphaNumericCode>(1);
        var valuesSpan = s[(separator + 1)..];

        foreach (var range in valuesSpan.Split(','))
        {
            var item = valuesSpan[range].Trim();

            if (item.IsEmpty)
            {
                continue;
            }

            if (!AlphaNumericCode.TryParse(item, provider, out var value))
            {
                return false;
            }

            values.Add(value);
        }

        if (values.Count == 0)
        {
            return false;
        }

        result = new(name, layer, new FixedValueCollection<AlphaNumericCode>(values));
        return true;
    }

    // A feature name is bare (Number) or layered (Number[psor]); both parts are alphanumeric codes.
    private static bool TryParseName(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out AlphaNumericCode name,
        out AlphaNumericCode? layer)
    {
        var open = s.IndexOf('[');

        if (open < 0)
        {
            layer = null;
            return AlphaNumericCode.TryParse(s, provider, out name);
        }

        if (open > 0
            && s[^1] == ']'
            && AlphaNumericCode.TryParse(s[..open], provider, out name)
            && AlphaNumericCode.TryParse(s[(open + 1)..^1], provider, out var parsedLayer))
        {
            layer = parsedLayer;
            return true;
        }

        name = default;
        layer = null;
        return false;
    }

    /// <summary>
    /// Parses a <see cref="WordFeature"/> from the specified string.
    /// </summary>
    public static WordFeature Parse(string s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Parses a <see cref="WordFeature"/> from the specified string using the invariant culture.
    /// </summary>
    public static WordFeature ParseInvariant(string s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static WordFeature Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out WordFeature result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        var hash = RepeatableHash64Provider.Default.CombineHashCodes(
            Name.GetRepeatableHashCode(),
            Layer?.GetRepeatableHashCode() ?? 0u);

        foreach (var value in _values)
        {
            hash = RepeatableHash64Provider.Default.CombineHashCodes(hash, value.GetRepeatableHashCode());
        }

        return hash;
    }
}
