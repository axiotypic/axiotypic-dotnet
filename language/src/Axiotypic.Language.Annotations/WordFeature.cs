// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Language.Annotations.Serialization;
using Axiotypic.Values;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Hashing;
using Axiotypic.Values.Primitives.Runtime.Helpers;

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
    /// Initializes a new <see cref="WordFeature"/> with the specified name and values.
    /// </summary>
    public WordFeature(AlphaNumericCode name, IEnumerable<AlphaNumericCode> values)
        : this(name, [.. values])
    {
    }

    /// <summary>
    /// Initializes a new <see cref="WordFeature"/> with the specified name and values.
    /// </summary>
    public WordFeature(AlphaNumericCode name, ReadOnlyValueCollection<AlphaNumericCode> values)
        : this(name, null, values)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="WordFeature"/> with the specified name, layer and values.
    /// </summary>
    public WordFeature(
        AlphaNumericCode name,
        AlphaNumericCode? layer,
        IEnumerable<AlphaNumericCode> values)
        : this(name, layer, [.. values])
    {
    }

    /// <summary>
    /// Initializes a new <see cref="WordFeature"/> with the specified name, layer and values.
    /// </summary>
    public WordFeature(
        AlphaNumericCode name,
        AlphaNumericCode? layer,
        ReadOnlyValueCollection<AlphaNumericCode> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        Name = name;
        Layer = layer;

        _values = values;

        if (_values.Count == 0)
        {
            ThrowHelper.ThrowArgumentException(nameof(values), "Must have at least one value.");
        }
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
        return Name.Length
            + (Layer is { } layer ? layer.Length + 2 : 0) // the brackets around the layer
            + _values.Sum(v => v.Length + 1); // no -1 to accommodate = sign
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return ToString(null, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        var charCount = GetCharCount();
        char[]? rented = null;

        Span<char> buffer = MemoryThresholds.CanStackalloc<char>(charCount)
            ? stackalloc char[charCount]
            : (rented = ArrayPool<char>.Shared.Rent(charCount));

        try
        {
            if (TryFormat(buffer, out var charsWritten, format, formatProvider))
            {
                return buffer[..charsWritten].ToString();
            }

            return ThrowHelper.ThrowFormatException<string>(
                $"Could not format {nameof(WordFeature)} to string.");
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    /// <inheritdoc/>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        var charCount = GetCharCount();

        if (destination.Length >= charCount
            && Name.TryFormat(destination, out charsWritten, format, provider))
        {
            if (Layer is { } layer)
            {
                destination[charsWritten++] = '[';

                if (!layer.TryFormat(destination[charsWritten..], out var layerCharsWritten, format, provider))
                {
                    charsWritten = 0;
                    return false;
                }

                charsWritten += layerCharsWritten;
                destination[charsWritten++] = ']';
            }

            destination[charsWritten++] = '=';

            foreach (var value in _values)
            {
                if (!value.TryFormat(destination[charsWritten..], out var valueCharsWritten, format, provider))
                {
                    charsWritten = 0;
                    return false;
                }

                charsWritten += valueCharsWritten;

                if (charsWritten < charCount)
                {
                    destination[charsWritten++] = ',';
                }
            }

            return true;
        }

        charsWritten = 0;
        return false;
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

        return ThrowHelper.ThrowFormatException<WordFeature>($"Cannot parse '{s}' as {nameof(WordFeature)}.");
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
        if (s.Length >= 3)
        {
            var i = s.IndexOf('=');

            if (i > 0 && i <= s.Length - 2
                && TryParseName(s[..i], provider, out var name, out var layer))
            {
                var valuesSpan = s[(i + 1)..];

                var c = valuesSpan.IndexOf(',');

                if (c < 0)
                {
                    if (AlphaNumericCode.TryParse(valuesSpan, provider, out var value))
                    {
                        result = new(name, layer, [value]);
                        return true;
                    }
                    else
                    {
                        result = default;
                        return false;
                    }
                }

                var values = new List<AlphaNumericCode>();
                var remaining = valuesSpan;

                while (true)
                {
                    var separatorIndex = remaining.IndexOf(',');
                    var v = (separatorIndex < 0 ? remaining : remaining[..separatorIndex]).Trim();

                    if (!v.IsEmpty)
                    {
                        if (AlphaNumericCode.TryParse(v, provider, out var value))
                        {
                            values.Add(value);
                        }
                        else
                        {
                            result = default;
                            return false;
                        }
                    }

                    if (separatorIndex < 0)
                    {
                        break;
                    }

                    remaining = remaining[(separatorIndex + 1)..];
                }

                if (values.Count == 0)
                {
                    result = default;
                    return false;
                }

                result = new(name, layer, values);
                return true;
            }
        }

        result = default;
        return false;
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
