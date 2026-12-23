// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Axiotypic.Hashing;
using Axiotypic.Values;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Text that represents a token - the literal surface form emitted by a
/// tokenizer, including whitespace and punctuation, which may or may not
/// correspond to a single word.
/// </summary>
[ComparableValue]
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonSpanSerializableValueConverter<TokenText, CharSequence>))]
public readonly partial struct TokenText
    : IComparableValue<TokenText, CharSequence>,
      ISpanSerializableValue<TokenText, CharSequence>,
      IRepeatableHash64
{
    /// <summary>
    /// The maximum number of characters used to serialize a
    /// <see cref="TokenText"/> value.
    /// </summary>
    public static int MaxSerializedCharLength => 1024;

    /// <summary>
    /// Initializes a new <see cref="TokenText"/> from a <see cref="string"/>.
    /// </summary>
    /// <param name="word">The characters of the token.</param>
    /// <exception cref="ArgumentException">The text is empty, is too long, or contains half of a surrogate
    /// pair.</exception>
    public TokenText(string word) : this(SurrogatePairs.ThrowIfIncomplete((CharSequence)word, nameof(word)))
    {
    }

    /// <summary>
    /// Initializes a new <see cref="TokenText"/> from a
    /// <see cref="ReadOnlyMemory{T}"/> of <see cref="char"/>.
    /// </summary>
    /// <param name="word">The characters of the token.</param>
    /// <exception cref="ArgumentException">The text is empty, is too long, or contains half of a surrogate
    /// pair.</exception>
    public TokenText(ReadOnlyMemory<char> word)
        : this(SurrogatePairs.ThrowIfIncomplete(new CharSequence(word), nameof(word)))
    {
    }

    /// <summary>
    /// The number of characters in the token.
    /// </summary>
    public int Length => _value.Length;

    /// <summary>
    /// The underlying <see cref="CharSequence"/> holding the characters of
    /// the token.
    /// </summary>
    public CharSequence Value => _value;

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid
    /// <see cref="TokenText"/> value: not empty, within the maximum length, and without half of a surrogate pair.
    /// </summary>
    public static bool IsValidValue(CharSequence value)
    {
        return !value.IsEmpty
            && value.Length <= MaxSerializedCharLength
            && Utf16.IsValid(value.Span);
    }

    /// <summary>
    /// Indicates whether this token equals another <see cref="TokenText"/>,
    /// using the specified <see cref="StringComparison"/>.
    /// </summary>
    public bool Equals(TokenText other, StringComparison stringComparison)
    {
        return Equals(other._value, stringComparison);
    }

    /// <summary>
    /// Indicates whether this token equals the specified <see cref="CharSequence"/>
    /// using ordinal comparison.
    /// </summary>
    public bool Equals(CharSequence other)
    {
        return Equals(other, StringComparison.Ordinal);
    }

    /// <summary>
    /// Indicates whether this token equals the specified <see cref="CharSequence"/>
    /// using the given <see cref="StringComparison"/>.
    /// </summary>
    public bool Equals(CharSequence other, StringComparison stringComparison)
    {
        return _value.Equals(other, stringComparison);
    }

    /// <summary>
    /// Indicates whether this token equals the specified <see cref="string"/>
    /// using ordinal comparison.
    /// </summary>
    public bool Equals(string other)
    {
        return Equals(other, StringComparison.Ordinal);
    }

    /// <summary>
    /// Indicates whether this token equals the specified <see cref="string"/>
    /// using the given <see cref="StringComparison"/>.
    /// </summary>
    public bool Equals(string other, StringComparison stringComparison)
    {
        return _value.Equals(other, stringComparison);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(_value);
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>
    /// Converts a <see cref="string"/> to a <see cref="TokenText"/>.
    /// </summary>
    public static explicit operator TokenText(string word)
    {
        return new(word);
    }

    /// <summary>
    /// Returns <see langword="true"/> if the <see cref="TokenText"/> is equal
    /// to the specified <see cref="CharSequence"/> using ordinal comparison.
    /// </summary>
    public static bool operator ==(TokenText left, CharSequence right)
    {
        return left.Equals(right, StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns <see langword="true"/> if the <see cref="TokenText"/> is not
    /// equal to the specified <see cref="CharSequence"/> using ordinal comparison.
    /// </summary>
    public static bool operator !=(TokenText left, CharSequence right)
    {
        return !left.Equals(right, StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns <see langword="true"/> if the <see cref="TokenText"/> is equal
    /// to the specified <see cref="string"/> using ordinal comparison.
    /// </summary>
    public static bool operator ==(TokenText left, string right)
    {
        return right is not null && left.Equals(right, StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns <see langword="true"/> if the <see cref="TokenText"/> is not
    /// equal to the specified <see cref="string"/> using ordinal comparison.
    /// </summary>
    public static bool operator !=(TokenText left, string right)
    {
        return !(right is not null && left.Equals(right, StringComparison.Ordinal));
    }

#pragma warning restore CA2225 // Operator overloads have named alternates

}
