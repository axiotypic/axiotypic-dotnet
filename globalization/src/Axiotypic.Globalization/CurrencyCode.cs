// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Values;
using Axiotypic.Values.Text.Json.Serialization;

namespace Axiotypic.Globalization;

/// <summary>
/// An ISO 4217 three-letter currency code, stored in uppercase.
/// </summary>
/// <remarks>
/// Parsing accepts the codes in ISO 4217 List One dated 2026-09-17. It also accepts ANG, BGN, SLL and ZWL, which ISO has
/// withdrawn, so that older data can still be read. <see cref="CurrencyInfo.IsWithdrawn"/> tells them apart.
/// An instance created with <see langword="default"/> holds no code. Formatting, serializing or converting it throws
/// an <see cref="InvalidOperationException"/>. Compare a value with <see langword="default"/> to test for one.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
[ComparableValue(RejectDefault = true)]
[JsonConverter(typeof(JsonUtf8SpanSerializableValueConverter<CurrencyCode, AsciiChar3>))]
public readonly partial struct CurrencyCode
    : IComparableValue<CurrencyCode, AsciiChar3>,
      IUtf8SpanSerializable<CurrencyCode>
{
    /// <summary>The length of a currency code in characters.</summary>
    public const int Length = 3;

    /// <summary>The Australian dollar (AUD).</summary>
    public static readonly CurrencyCode AustralianDollar = new((AsciiChar3)"AUD", true);
    /// <summary>The British pound (GBP).</summary>
    public static readonly CurrencyCode BritishPound = new((AsciiChar3)"GBP", true);
    /// <summary>The Canadian dollar (CAD).</summary>
    public static readonly CurrencyCode CanadianDollar = new((AsciiChar3)"CAD", true);
    /// <summary>The euro (EUR).</summary>
    public static readonly CurrencyCode Euro = new((AsciiChar3)"EUR", true);
    /// <summary>The Hong Kong dollar (HKD).</summary>
    public static readonly CurrencyCode HongKongDollar = new((AsciiChar3)"HKD", true);
    /// <summary>The Japanese yen (JPY).</summary>
    public static readonly CurrencyCode JapaneseYen = new((AsciiChar3)"JPY", true);
    /// <summary>The New Zealand dollar (NZD).</summary>
    public static readonly CurrencyCode NewZealandDollar = new((AsciiChar3)"NZD", true);
    /// <summary>The Norwegian krone (NOK).</summary>
    public static readonly CurrencyCode NorwegianKrone = new((AsciiChar3)"NOK", true);
    /// <summary>The Singapore dollar (SGD).</summary>
    public static readonly CurrencyCode SingaporeDollar = new((AsciiChar3)"SGD", true);
    /// <summary>The Swedish krona (SEK).</summary>
    public static readonly CurrencyCode SwedishKrona = new((AsciiChar3)"SEK", true);
    /// <summary>The Swiss franc (CHF).</summary>
    public static readonly CurrencyCode SwissFranc = new((AsciiChar3)"CHF", true);
    /// <summary>The United States dollar (USD).</summary>
    public static readonly CurrencyCode UsDollar = new((AsciiChar3)"USD", true);
    /// <summary>The code for a transaction that involves no currency (XXX).</summary>
    public static readonly CurrencyCode NoCurrency = new((AsciiChar3)"XXX", true);
    /// <summary>The code reserved for testing (XTS).</summary>
    public static readonly CurrencyCode TestCurrency = new((AsciiChar3)"XTS", true);

    /// <summary>
    /// Initializes a new instance of <see cref="CurrencyCode"/> from the underlying value.
    /// </summary>
    /// <param name="value">The underlying value, in either case.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not a recognized currency code.</exception>
    public CurrencyCode(AsciiChar3 value) : this(value, false)
    {
    }

    internal CurrencyCode(AsciiChar3 value, bool skipValidation)
    {
        if (!skipValidation)
        {
            EnsureIsValidValue(value);
        }

        _value = value.ToUpper();
    }

    /// <inheritdoc/>
    public static int MaxSerializedCharLength => Length;

    /// <inheritdoc/>
    public static int MaxSerializedByteLength => Length;

    /// <summary>
    /// Returns whether the value is a recognized currency code, in either case.
    /// </summary>
    /// <param name="value">The value to check.</param>
    public static bool IsValidValue(AsciiChar3 value)
    {
        return Iso4217.Contains(value);
    }

    /// <summary>
    /// Gets the details of this currency, or <see langword="null"/> if the code is uninitialized or ISO 4217
    /// gives it no minor unit, as for <see cref="NoCurrency"/>.
    /// </summary>
    public CurrencyInfo? TryGetCurrencyInfo()
    {
        return TryGetCurrencyInfo(out var info) ? info : null;
    }

    /// <summary>Attempts to get the details of this currency.</summary>
    /// <param name="info">The currency details on success, or <see langword="null"/> on failure.</param>
    /// <returns>
    /// <see langword="true"/> if ISO 4217 gives the code a minor unit. Returns <see langword="false"/> for
    /// an uninitialized code or a code without a minor unit, such as <see cref="NoCurrency"/>.
    /// </returns>
    public bool TryGetCurrencyInfo([NotNullWhen(true)] out CurrencyInfo? info)
    {
        return CurrencyInfo.TryGetInfo(this, out info);
    }
}
