// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Axiotypic.Hashing;
using Axiotypic.Values;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// A language-specific part-of-speech tag, the CoNLL-U <c>XPOS</c> field. Each treebank defines its own tags,
/// in any script, of up to <see cref="MaxSerializedCharLength"/> UTF-16 code units.
/// </summary>
[EquatableValue]
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonSpanSerializableValueConverter<PosTag, CharSequence>))]
public readonly partial struct PosTag
    : IEquatableValue<PosTag, CharSequence>,
      ISpanSerializableValue<PosTag, CharSequence>,
      IRepeatableHash64
{
    /// <summary>
    /// The maximum length in UTF-16 code units.
    /// </summary>
    public static int MaxSerializedCharLength => 64;

    /// <summary>
    /// Initializes a new <see cref="PosTag"/> from the specified value.
    /// </summary>
    public PosTag(CharSequence value) : this(value, false)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="PosTag"/> from the specified value.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tag is empty, too long or contains half of a surrogate pair.</exception>
    public PosTag(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        this = FromValue(value);
    }

    /// <summary>
    /// The length of the tag in UTF-16 code units.
    /// </summary>
    public int Length => _value.Length;

    /// <summary>
    /// The underlying <see cref="CharSequence"/> holding the characters of the tag.
    /// </summary>
    public CharSequence Value => _value;

    /// <summary>
    /// <see langword="true"/> if the value is a recognized
    /// <see cref="UniversalPosTag"/>.
    /// </summary>
    public bool IsValidUniversalPosTag => UniversalPosTag.IsValidValue(ToAsciiOrEmpty());

    /// <summary>
    /// <see langword="true"/> if the value is a recognized
    /// <see cref="TreebankPosTag"/>.
    /// </summary>
    public bool IsValidTreebankTag => TreebankPosTag.IsValidValue(ToAsciiOrEmpty());

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="value"/> is a valid <see cref="PosTag"/> value.
    /// </summary>
    public static bool IsValidValue(CharSequence value)
    {
        return !value.IsEmpty
            && value.Length <= MaxSerializedCharLength
            && Utf16.IsValid(value.Span);
    }

    /// <summary>
    /// Converts this <see cref="PosTag"/> to a <see cref="UniversalPosTag"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a
    /// valid <see cref="UniversalPosTag"/>.</exception>
    public UniversalPosTag ToUniversalPosTag()
    {
        return new(ToAsciiOrEmpty());
    }

    /// <summary>
    /// Converts this <see cref="PosTag"/> to a <see cref="TreebankPosTag"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a
    /// valid <see cref="TreebankPosTag"/>.</exception>
    public TreebankPosTag ToTreebankPosTag()
    {
        return new(ToAsciiOrEmpty());
    }

    // Neither tag set contains a tag that is empty or has other characters.
    private AsciiString ToAsciiOrEmpty()
    {
        return AsciiString.TryParse(_value.Span, CultureInfo.InvariantCulture, out var ascii) ? ascii : default;
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        // The bytes of an ASCII tag give the hash of the same UniversalPosTag or TreebankPosTag.
        Span<byte> utf8 = stackalloc byte[MaxSerializedCharLength * 3];
        return RepeatableHash64Provider.Default.GetRepeatableHashCode(utf8[..Encoding.UTF8.GetBytes(_value.Span, utf8)]);
    }

    /// <summary>
    /// Explicitly converts a <see cref="string"/> to a <see cref="PosTag"/>.
    /// </summary>
#pragma warning disable CA2225 // Operator overloads have named alternates - Parse
    public static explicit operator PosTag(string value)
#pragma warning restore CA2225 // Operator overloads have named alternates
    {
        return new(value);
    }
}
