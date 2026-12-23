// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Values;
using Axiotypic.Values.Primitives;
using Axiotypic.Values.Primitives.Hashing;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Globalization;

/// <summary>
/// An officially-assigned ISO 3166-1 alpha-3 country code.
/// </summary>
/// <remarks>
/// An instance created with <see langword="default"/> holds no code. Formatting, serializing or converting it throws
/// an <see cref="InvalidOperationException"/>. Compare a value with <see langword="default"/> to test for one.
/// </remarks>
[EquatableValue(RejectDefault = true)]
[JsonConverter(typeof(JsonUtf8SpanSerializableValueConverter<CountryCode3, AsciiChar3>))]
[StructLayout(LayoutKind.Sequential)]
public readonly partial struct CountryCode3
    : IEquatableValue<CountryCode3, AsciiChar3>,
      IUtf8SpanSerializable<CountryCode3>,
      IRepeatableHash64
{
    /// <summary>The alpha-3 country code for Australia (AUS).</summary>
    public static readonly CountryCode3 Australia = new((AsciiChar3)"AUS");
    /// <summary>The alpha-3 country code for Canada (CAN).</summary>
    public static readonly CountryCode3 Canada = new((AsciiChar3)"CAN");
    /// <summary>The alpha-3 country code for Ireland (IRL).</summary>
    public static readonly CountryCode3 Ireland = new((AsciiChar3)"IRL");
    /// <summary>The alpha-3 country code for New Zealand (NZL).</summary>
    public static readonly CountryCode3 NewZealand = new((AsciiChar3)"NZL");
    /// <summary>The alpha-3 country code for the United Kingdom (GBR).</summary>
    public static readonly CountryCode3 UnitedKingdom = new((AsciiChar3)"GBR");
    /// <summary>The alpha-3 country code for the United States (USA).</summary>
    public static readonly CountryCode3 UnitedStates = new((AsciiChar3)"USA");

    /// <summary>
    /// Initializes a new instance of <see cref="CountryCode3"/> from the underlying value.
    /// </summary>
    /// <param name="value">The underlying value.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a valid <see cref="CountryCode3"/> value.</exception>
    public CountryCode3(AsciiChar3 value) : this(value, false)
    {
    }

    private CountryCode3(AsciiChar3 value, bool skipValidation)
    {
        if (!skipValidation)
        {
            EnsureIsValidValue(value);
        }

        _value = value.ToUpper();
    }

    /// <inheritdoc/>
    public static int MaxSerializedCharLength => 3;

    /// <inheritdoc/>
    public static int MaxSerializedByteLength => 3;

    /// <summary>
    /// Gets the set of all officially assigned ISO 3166-1 alpha-3 country codes.
    /// </summary>
    public static IEnumerable<CountryCode3> ValueSet => IsoCountryCodes.OfficiallyAssignedAlpha3;

    /// <summary>
    /// Returns a value indicating whether the specified value is a valid (officially assigned)
    /// ISO 3166-1 alpha-3 country code.
    /// </summary>
    /// <param name="value">The value to check.</param>
    public static bool IsValidValue(AsciiChar3 value)
    {
        return IsoCountryCodes.OfficiallyAssignedAlpha3Ascii.Contains(value);
    }

    /// <inheritdoc/>
    public ulong GetRepeatableHashCode()
    {
        return _value.GetRepeatableHashCode();
    }
}
