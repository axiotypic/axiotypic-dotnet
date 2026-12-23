// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;
using Axiotypic.Values;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Hashing;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Globalization;

/// <summary>
/// An officially assigned ISO 639-1 language code.
/// </summary>
/// <remarks>
/// An instance created with <see langword="default"/> holds no code. Formatting, serializing or converting it throws
/// an <see cref="InvalidOperationException"/>. Compare a value with <see langword="default"/> to test for one.
/// </remarks>
[ComparableValue(RejectDefault = true)]
[JsonConverter(typeof(JsonUtf8SpanSerializableValueConverter<LanguageCode2, AsciiChar2>))]
public readonly partial struct LanguageCode2
    : IComparableValue<LanguageCode2, AsciiChar2>,
      IUtf8SpanSerializable<LanguageCode2>,
      IRepeatableHash64
{
    /// <summary>The language code for English (en).</summary>
    public static readonly LanguageCode2 English = new((AsciiChar2)"en");

    /// <summary>
    /// Initializes a new instance of <see cref="LanguageCode2"/> from the underlying value.
    /// </summary>
    /// <param name="value">The underlying value.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a valid <see cref="LanguageCode2"/> value.</exception>
    public LanguageCode2(AsciiChar2 value) : this(value, false)
    {
    }

    private LanguageCode2(AsciiChar2 value, bool skipValidation)
    {
        if (!skipValidation)
        {
            EnsureIsValidValue(value);
        }

        _value = value.ToLower();
    }

    /// <summary>
    /// Gets the set of all officially assigned ISO 639-1 language codes.
    /// </summary>
    public static IEnumerable<LanguageCode2> ValueSet => IsoLanguageCodes.OfficiallyAssignedAlpha2;

    /// <inheritdoc/>
    public static int MaxSerializedCharLength => 2;

    /// <inheritdoc/>
    public static int MaxSerializedByteLength => 2;

    /// <summary>
    /// Returns a value indicating whether the specified value is a valid (officially assigned)
    /// ISO 639-1 alpha-2 language code.
    /// </summary>
    /// <param name="value">The value to check.</param>
    public static bool IsValidValue(AsciiChar2 value)
    {
        return IsoLanguageCodes.OfficiallyAssignedAlpha2Ascii.Contains(value);
    }

    /// <summary>
    /// Creates a <see cref="LanguageCode2"/> from the specified <see cref="AsciiChar2"/> value.
    /// </summary>
    /// <param name="value">The two-character ASCII value.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a valid <see cref="LanguageCode2"/> value.</exception>
    public static LanguageCode2 FromAsciiChar2(AsciiChar2 value)
    {
        return new(value);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return _value.GetRepeatableHashCode();
    }
}
