// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Globalization;

/// <summary>
/// The numeric code, decimal digits and symbol of a currency that ISO 4217 gives a minor unit.
/// </summary>
public sealed class CurrencyInfo
{
    private readonly bool _hasMinorUnit;

    internal CurrencyInfo(string code, int numericCode, int? decimalDigits, string? symbol = null, bool isWithdrawn = false)
    {
        // Iso4217 holds the codes that the public constructor checks against, so it cannot use that constructor.
        Code = new CurrencyCode((AsciiChar3)code, skipValidation: true);
        NumericCode = numericCode;
        _hasMinorUnit = decimalDigits.HasValue;
        DecimalDigits = decimalDigits.GetValueOrDefault();
        Symbol = symbol;
        IsWithdrawn = isWithdrawn;
    }

    /// <summary>Gets the three-letter code.</summary>
    public CurrencyCode Code { get; }

    /// <summary>
    /// Gets the three-digit numeric code as a number, such as 36 for AUD, which ISO 4217 writes as 036.
    /// </summary>
    /// <remarks>ANG and its replacement XCG share the numeric code 532.</remarks>
    public int NumericCode { get; }

    /// <summary>Gets the number of decimal digits in the currency's minor unit, from 0 to 4.</summary>
    public int DecimalDigits { get; }

    /// <summary>
    /// Gets the symbol that <see cref="Money"/> writes after the code, or <see langword="null"/> if it writes none.
    /// </summary>
    public string? Symbol { get; }

    /// <summary>Gets whether ISO has withdrawn the code. Values stored with it can still be read.</summary>
    public bool IsWithdrawn { get; }

    /// <summary>
    /// Gets the details of a currency.
    /// </summary>
    /// <param name="currencyCode">The currency to look up.</param>
    /// <exception cref="InvalidOperationException">ISO 4217 gives the code no minor unit, or the value is uninitialized.</exception>
    public static CurrencyInfo GetInfo(CurrencyCode currencyCode)
    {
        if (TryGetInfo(currencyCode, out var info))
        {
            return info;
        }

        throw new InvalidOperationException(currencyCode == default
            ? "The currency code is uninitialized."
            : $"No currency details for '{currencyCode}'.");
    }

    /// <summary>
    /// Attempts to get the details of a currency.
    /// </summary>
    /// <param name="currencyCode">The currency to look up.</param>
    /// <param name="currencyInfo">The details, if found.</param>
    /// <returns>Whether ISO 4217 gives the code a minor unit.</returns>
    public static bool TryGetInfo(CurrencyCode currencyCode, [NotNullWhen(true)] out CurrencyInfo? currencyInfo)
    {
        var info = currencyCode == default ? null : Iso4217.Find(currencyCode);
        currencyInfo = info is { _hasMinorUnit: true } ? info : null;
        return currencyInfo is not null;
    }

    /// <summary>Returns the code, followed by the symbol if there is one.</summary>
    public override string ToString()
    {
        return Symbol is null ? Code.ToString() : $"{Code} {Symbol}";
    }
}
