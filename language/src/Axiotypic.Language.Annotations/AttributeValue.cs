// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Axiotypic.Collections.Generic;
using Axiotypic.Language.Annotations.Serialization;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Hashing;
using Axiotypic.Values.Primitives.Runtime.Helpers;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// One attribute of the CoNLL-U <c>MISC</c> column.
/// </summary>
/// <remarks>
/// An attribute is usually written <c>Name=Value</c>, with multiple values separated by commas. A flag has a
/// name and no values, and is written without the <c>=</c>, so <c>Gloss</c> and <c>Gloss=</c> are different.
/// Names are case-sensitive.
/// </remarks>
[JsonConverter(typeof(JsonStringAttributeValueConverter))]
public sealed record AttributeValue
    : ISpanFormattable,
      ISpanParsable<AttributeValue>,
      ISpanSerializable<AttributeValue>,
      IRepeatableHash64
{
    /// <summary>
    /// The number of characters that is enough to format most attributes. A longer attribute requires a larger
    /// buffer.
    /// </summary>
    public static int MaxSerializedCharLength { get; } = 512;

    // Each of these characters ends an item, a field or a row.
    private const string Terminators = "|\t\r\n";

    private readonly ReadOnlyValueCollection<CharSequence> _values;

    /// <summary>
    /// Initializes a new <see cref="AttributeValue"/> with the specified name and values.
    /// </summary>
    /// <param name="name">The name. It cannot be empty, start with white space, or contain <c>=</c>,
    /// <c>|</c>, a tab or a line break.</param>
    /// <param name="values">The values, or an empty sequence for a flag. No value can contain <c>|</c>, a tab or
    /// a line break. A value that contains a comma is read back as more than one value.</param>
    /// <exception cref="ArgumentException">The name or a value is not valid, or the attribute is a flag named
    /// <c>_</c>, which CoNLL-U reads as an empty column.</exception>
    public AttributeValue(CharSequence name, IEnumerable<CharSequence> values)
        : this(name, [.. values])
    {
    }

    /// <inheritdoc cref="AttributeValue(CharSequence, IEnumerable{CharSequence})"/>
    public AttributeValue(CharSequence name, ReadOnlyValueCollection<CharSequence> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (name.IsEmpty || char.IsWhiteSpace(name[0]) || name.Contains('=') || name.Span.ContainsAny(Terminators))
        {
            ThrowHelper.ThrowArgumentException(
                nameof(name), "An attribute name cannot be empty, start with white space, or contain '=', '|', a tab or a line break.");
        }

        if (values.Any(v => v.Span.ContainsAny(Terminators)))
        {
            ThrowHelper.ThrowArgumentException(
                nameof(values), "An attribute value cannot contain '|', a tab or a line break.");
        }

        if (values.Count == 0 && name.Span is "_")
        {
            ThrowHelper.ThrowArgumentException(nameof(values), "An attribute named '_' must have a value.");
        }

        Name = name;
        _values = values;
    }

    /// <summary>
    /// Gets the name of the attribute.
    /// </summary>
    public CharSequence Name { get; }

    /// <summary>
    /// Gets the first value of the attribute, or an empty sequence for a flag.
    /// </summary>
    public CharSequence Value => _values.Count == 0 ? default : _values[0];

    /// <summary>
    /// Gets the values of the attribute. A flag has none.
    /// </summary>
    public ReadOnlyValueCollection<CharSequence> Values => _values;

    internal int GetCharCount()
    {
        return Name.Length + _values.Sum(v => v.Length + 1); // no -1 to accommodate = sign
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
                $"Could not format {nameof(AttributeValue)} to string.");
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
            if (_values.Count == 0)
            {
                return true;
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
    /// Parses an <see cref="AttributeValue"/> from the specified character span using the invariant culture.
    /// </summary>
    public static AttributeValue Parse(ReadOnlySpan<char> s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static AttributeValue Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var value))
        {
            return value;
        }

        return ThrowHelper.ThrowFormatException<AttributeValue>($"Cannot parse '{s}' as {nameof(AttributeValue)}.");
    }

    /// <summary>
    /// Tries to parse an <see cref="AttributeValue"/> from the specified character span using the invariant culture.
    /// </summary>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        [MaybeNullWhen(false)] out AttributeValue result)
    {
        return TryParse(s, CultureInfo.InvariantCulture, out result);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out AttributeValue result)
    {
        s = s.TrimStart(); // as in a CoNLL-U row, spaces before the name are not part of it
        var i = s.IndexOf('=');
        var name = i < 0 ? s : s[..i];

        if (name.IsEmpty || s is "_" || s.ContainsAny(Terminators))
        {
            result = default;
            return false;
        }

        var values = new List<CharSequence>();

        if (i >= 0)
        {
            // Empty segments carry literal commas, for example CorrectForm=,.
            var valuesSpan = s[(i + 1)..];
            foreach (var range in valuesSpan.Split(','))
            {
                values.Add(valuesSpan[range].ToString());
            }
        }

        result = new(name.ToString(), values);
        return true;
    }

    /// <summary>
    /// Parses an <see cref="AttributeValue"/> from the specified string using the invariant culture.
    /// </summary>
    public static AttributeValue Parse(string s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Parses an <see cref="AttributeValue"/> from the specified string using the invariant culture.
    /// </summary>
    public static AttributeValue ParseInvariant(string s)
    {
        return Parse(s, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    public static AttributeValue Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <inheritdoc/>
    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out AttributeValue result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        var hash = Name.GetRepeatableHashCode();

        for (var i = 0; i < _values.Count; i++)
        {
            hash = RepeatableHash64Provider.Default.CombineHashCodes(hash, _values[i].GetRepeatableHashCode());
        }

        return hash;
    }
}
