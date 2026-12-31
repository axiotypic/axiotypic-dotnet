// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Hashing;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Values;

/// <summary>
/// A label. Must contain at least 2 non-whitespace characters and be no longer than 120 characters long
/// in total, and may not start or end with whitespace characters.
/// </summary>
[ComparableValue]
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonSpanSerializableValueConverter<Label, CharSequence>))]
public readonly partial struct Label : IComparableValue<Label, CharSequence>, IRepeatableHash64
{
    /// <summary>
    /// The minimum number of non-whitespace characters required in a <see cref="Label"/>.
    /// </summary>
    public const int MinLength = 2;

    /// <summary>
    /// The maximum total length, in characters, of a <see cref="Label"/>.
    /// </summary>
    public const int MaxLength = 120;

    /// <summary>
    /// Gets the maximum number of characters required when serializing a <see cref="Label"/> as text.
    /// </summary>
    public static int MaxSerializedCharLength => MaxLength;

    /// <summary>
    /// An empty <see cref="Label"/>, which is the default value.
    /// </summary>
    /// <remarks>
    /// Empty text is not a valid <see cref="Label"/>. The JSON and EF Core converters refuse to write this value, because
    /// they could not read it back. Use a nullable property for an optional label.
    /// </remarks>
    public static readonly Label Empty;

    /// <summary>
    /// Gets a value indicating whether this is a label, rather than <see cref="Empty"/>.
    /// </summary>
    public bool IsInitialized => !_value.IsEmpty;

    /// <summary>
    /// Initializes a new <see cref="Label"/> from the supplied string, validating its contents.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="label"/> is empty or contains only whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="label"/> is not a valid <see cref="Label"/>.
    /// </exception>
    public Label(string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        this = ValueExtensions.Create<Label, CharSequence>(label, nameof(label));
    }

    /// <summary>
    /// Initializes a new <see cref="Label"/> from the supplied character span, validating its contents.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="label"/> is not a valid <see cref="Label"/>.
    /// </exception>
    public Label(ReadOnlySpan<char> label)
    {
        if (!IsValidLabel(label))
        {
            ThrowHelper.ThrowArgumentOutOfRangeException(nameof(label));
        }

        _value = label.ToString();
    }

    /// <summary>
    /// Gets a value indicating whether the label contains a non-empty prefix terminated by a colon.
    /// </summary>
    public bool HasPrefix => !GetPrefix().IsEmpty;

    /// <summary>
    /// Returns a read-only span over the label's characters.
    /// </summary>
    public ReadOnlySpan<char> AsSpan()
    {
        return _value.Span;
    }

    /// <summary>
    /// Returns a read-only memory region over the label's characters.
    /// </summary>
    public ReadOnlyMemory<char> AsMemory()
    {
        return _value.AsMemory();
    }

    /// <summary>
    /// Returns the prefix portion of the label (the characters preceding the first <c>:</c>),
    /// or an empty span if the label has no prefix.
    /// </summary>
    public ReadOnlySpan<char> GetPrefix()
    {
        var span = _value.Span;

        var firstColonIndex = span.IndexOf(':');

        return firstColonIndex switch
        {
            < 0 => [],
            _ => span[..firstColonIndex]
        };
    }

    /// <summary>
    /// Returns <see langword="true"/> if the supplied character span is a valid <see cref="Label"/>.
    /// </summary>
    public static bool IsValidLabel(ReadOnlySpan<char> label)
    {
        // The two ends already supply the required non-whitespace characters.
        return label.Length is >= MinLength and <= MaxLength
            && !char.IsWhiteSpace(label[0]) && !char.IsWhiteSpace(label[^1]);
    }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is between <see cref="MinLength"/> and <see cref="MaxLength"/> characters,
    /// does not start or end with whitespace, and contains at least two non-whitespace characters.
    /// </summary>
    public static bool IsValidValue(CharSequence value)
    {
        return IsValidLabel(value.Span);
    }

    /// <summary>
    /// Returns a <see cref="string"/> equal to <paramref name="value"/>.
    /// </summary>
    public static string GetString(ReadOnlySpan<char> value)
    {
        return value.ToString();
    }

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        // The generated method would copy the string that the label holds, because GetString takes a span.
        return _value.ToString(format, formatProvider);
    }

    /// <summary>
    /// Returns the string representation using the specified format and the invariant culture.
    /// </summary>
    public string ToStringInvariant(string? format)
    {
        return ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Returns the string representation using the default format and the invariant culture.
    /// </summary>
    public string ToStringInvariant()
    {
        return ToStringInvariant(default);
    }

    /// <summary>
    /// Explicitly converts a string to a <see cref="Label"/>.
    /// </summary>
    public static explicit operator Label(string label)
    {
        return FromString(label);
    }

    /// <summary>
    /// Creates a <see cref="Label"/> from the supplied string.
    /// </summary>
    public static Label FromString(string label)
    {
        return new(label);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(_value);
    }

    /// <summary>
    /// Explicitly converts a <see cref="Label"/> to its string representation.
    /// </summary>
    public static explicit operator string(Label label)
    {
        return label.ToString();
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Explicitly converts a <see cref="Label"/> to a <see cref="ReadOnlyMemory{T}"/> over its characters.
    /// </summary>
    public static explicit operator ReadOnlyMemory<char>(Label label)
    {
        return label._value.AsMemory();
    }

    /// <summary>
    /// Explicitly converts a <see cref="Label"/> to a <see cref="ReadOnlySpan{T}"/> over its characters.
    /// </summary>
    public static explicit operator ReadOnlySpan<char>(Label label)
    {
        return label._value.Span;
    }

#pragma warning restore CA2225 // Operator overloads have named alternates
}
