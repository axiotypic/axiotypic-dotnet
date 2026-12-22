// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Globalization.Text.Json;

namespace Axiotypic.Globalization;

/// <summary>
/// A monetary value.
/// </summary>
/// <remarks>
/// <para>
/// Use <see cref="Zero"/> for a no-currency zero and <see cref="IsDefault"/> to detect
/// uninitialized values. <c>default(Money)</c> has an uninitialized <see cref="CurrencyCode"/>
/// (three NUL bytes), so it differs from <see cref="Zero"/>, whose currency is
/// <see cref="CurrencyCode.NoCurrency"/> (ISO 4217 "XXX"). The default value cannot be
/// serialized or stored where a valid currency code is required.
/// </para>
/// <para>
/// <c>default</c> is reserved as the failure sentinel for <see cref="TryParse(string?, IFormatProvider?, out Money)"/>
/// and similar parsing methods.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
[JsonConverter(typeof(JsonObjectMoneyConverter))]
[DebuggerDisplay("{ToString(\"G\", null)}")]
public readonly struct Money
    : IComparable,
      IComparable<Money>,
      IEquatable<Money>,
      ISpanFormattable,
      ISpanParsable<Money>
{
    /// <summary>The maximum number of characters required to format a <see cref="Money"/> value.</summary>
    public const int MaxLengthAsString = 64;

    private static readonly decimal[] s_subUnitFactors =
    [
        1m,
        10m,
        100m,
        1000m,
        10000m,
        100000m,
        1000000m,
        10000000m,
        100000000m,
        1000000000m,
        10000000000m
    ];

    // Must equal s_subUnitFactors.Length - 1
    private const byte MaxSubUnitDecimals = 10;

    /// <summary>
    /// A zero, no-currency <see cref="Money"/> value with <see cref="CurrencyCode.NoCurrency"/>
    /// (ISO 4217 "XXX"). This is <em>not</em> the same as <c>default(Money)</c>, which has an
    /// uninitialized <see cref="CurrencyCode"/>; see <see cref="IsDefault"/>.
    /// </summary>
    public static readonly Money Zero = new(decimal.Zero, CurrencyCode.NoCurrency);

    private const NumberStyles AmountNumberStyle =
        NumberStyles.AllowDecimalPoint |
        NumberStyles.AllowLeadingSign |
        NumberStyles.AllowExponent |
        NumberStyles.AllowThousands |
        NumberStyles.AllowLeadingWhite |
        NumberStyles.AllowTrailingWhite;

    /// <summary>Initializes a no-currency <see cref="Money"/> with the specified amount.</summary>
    public Money(decimal amount) : this(amount, CurrencyCode.NoCurrency)
    {
    }

    /// <summary>Initializes a no-currency <see cref="Money"/>, rounding to the specified number of decimals.</summary>
    public Money(decimal amount, byte decimals) : this(amount, CurrencyCode.NoCurrency, decimals)
    {
    }

    /// <summary>Initializes a no-currency <see cref="Money"/>, rounding using the specified mode.</summary>
    public Money(decimal amount, byte decimals, MidpointRounding mode) : this(amount, CurrencyCode.NoCurrency, decimals, mode)
    {
    }

    /// <summary>Initializes a <see cref="Money"/> with the specified amount and <paramref name="currencyCode"/>.</summary>
    /// <remarks>
    /// The parameter name <c>currencyCode</c> matches the public <see cref="CurrencyCode"/>
    /// property so that a persistence mapping can bind both stored values.
    /// </remarks>
    public Money(decimal amount, CurrencyCode currencyCode)
    {
        Amount = amount;
        CurrencyCode = currencyCode;
    }

    /// <summary>Initializes a <see cref="Money"/> with the specified amount, currency and rounding to the specified decimals.</summary>
    public Money(decimal amount, CurrencyCode currencyCode, byte decimals)
    {
        Amount = Math.Round(amount, decimals);
        CurrencyCode = currencyCode;
    }

    /// <summary>Initializes a <see cref="Money"/> with the specified amount, currency and rounding mode.</summary>
    public Money(decimal amount, CurrencyCode currencyCode, byte decimals, MidpointRounding mode)
    {
        Amount = Math.Round(amount, decimals, mode);
        CurrencyCode = currencyCode;
    }

    /// <summary>
    /// Initializes a <see cref="Money"/> from a number of sub-units (e.g. cents) of <paramref name="currency"/>.
    /// </summary>
    /// <param name="units">The amount expressed in the smallest sub-unit.</param>
    /// <param name="decimals">The number of decimal digits the currency uses. Must be at most 10.</param>
    /// <param name="currency">The currency.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="decimals"/> is more than 10.
    /// </exception>
    public Money(long units, byte decimals, CurrencyCode currency)
    {
        Guard.IsLessThanOrEqualTo(decimals, MaxSubUnitDecimals);
        Amount = decimal.Divide(units, s_subUnitFactors[decimals]);
        CurrencyCode = currency;
    }

    /// <summary>Gets the monetary amount.</summary>
    public decimal Amount { get; }

    /// <summary>
    /// Gets the <see cref="CurrencyInfo" /> of the current value.
    /// </summary>
    public CurrencyInfo GetCurrencyInfo()
    {
        return CurrencyInfo.GetInfo(CurrencyCode);
    }

    /// <summary>
    /// Gets the <see cref="CurrencyCode" /> of the current value.
    /// </summary>
    public CurrencyCode CurrencyCode { get; }

    /// <summary>
    /// Gets a value indicating whether this <see cref="Money"/> is in its bitwise-default
    /// state (zero amount with an uninitialized <see cref="CurrencyCode"/>). This is the
    /// state produced by <c>default(Money)</c>, <c>new Money()</c>, or by failed
    /// <see cref="TryParse(string?, IFormatProvider?, out Money)"/> calls. Distinct from
    /// <see cref="Zero"/>, which has <see cref="CurrencyCode.NoCurrency"/> ("XXX").
    /// </summary>
    public bool IsDefault => Amount == decimal.Zero && CurrencyCode == default;

    /// <summary>Adds two <see cref="Money"/> values with matching currencies.</summary>
    public static Money Add(in Money baseValue, in Money m2)
    {
        EnsureCurrenciesMatch(in baseValue, in m2);
        return new Money(decimal.Add(baseValue.Amount, m2.Amount), baseValue.CurrencyCode);
    }

    /// <summary>Adds <paramref name="amount"/> to <paramref name="money"/>.</summary>
    public static Money Add(in Money money, decimal amount)
    {
        return new(decimal.Add(money.Amount, amount), money.CurrencyCode);
    }

    /// <summary>Adds a decimal <paramref name="amount"/> to <paramref name="money"/>.</summary>
    public static Money operator +(Money money, decimal amount)
    {
        return Add(money, amount);
    }

    /// <summary>
    /// Divides a <see cref="Money"/> value by a specified amount.
    /// </summary>
    /// <param name="dividend">A <see cref="Money"/> value (the dividend).</param>
    /// <param name="divisor">A <see cref="decimal"/> value (the divisor).</param>
    /// <returns>The quotient.</returns>
    public static Money Divide(in Money dividend, decimal divisor)
    {
        return new(decimal.Divide(dividend.Amount, divisor), dividend.CurrencyCode);
    }

    /// <summary>
    /// Divides a <see cref="Money"/> value by a specified amount.
    /// </summary>
    /// <param name="dividend">A <see cref="Money"/> value (the dividend).</param>
    /// <param name="divisor">A <see cref="decimal"/> value (the divisor).</param>
    public static Money operator /(Money dividend, decimal divisor)
    {
        return Divide(dividend, divisor);
    }

    /// <summary>
    /// Multiplies a <see cref="Money"/> value by a specified amount.
    /// </summary>
    /// <param name="money">A <see cref="Money"/> value.</param>
    /// <param name="multiple">A <see cref="decimal"/> multiple.</param>
    /// <returns>
    /// A <see cref="Money"/> value with an amount equal to the amount of the
    /// <paramref name="money" /> multiplied by <paramref name="multiple" /> with the same
    /// currency unit as <paramref name="money" />.
    /// </returns>
    public static Money Multiply(in Money money, decimal multiple)
    {
        return new(decimal.Multiply(money.Amount, multiple), money.CurrencyCode);
    }

    /// <summary>
    /// Multiplies a <see cref="Money"/> value by a specified amount.
    /// </summary>
    /// <param name="money">A <see cref="Money"/> value.</param>
    /// <param name="multiple">A <see cref="decimal"/> multiple.</param>
    /// <returns>
    ///     A <see cref="Money"/> value with an amount equal to the amount of the
    ///     <paramref name="money" /> multiplied by <paramref name="multiple" /> with the same
    ///     currency unit as
    ///     <paramref name="money" />.
    /// </returns>
    public static Money operator *(Money money, decimal multiple)
    {
        return Multiply(money, multiple);
    }

    /// <summary>Subtracts <paramref name="subtractionValue"/> from <paramref name="baseValue"/> with matching currencies.</summary>
    public static Money Subtract(in Money baseValue, in Money subtractionValue)
    {
        EnsureCurrenciesMatch(in baseValue, in subtractionValue);
        return Subtract(in baseValue, subtractionValue.Amount);
    }

    /// <summary>Subtracts a decimal <paramref name="amount"/> from <paramref name="money"/>.</summary>
    public static Money Subtract(in Money money, decimal amount)
    {
        return new(decimal.Subtract(money.Amount, amount), money.CurrencyCode);
    }

    /// <summary>
    /// Subtracts a specified amount from a <see cref="Money"/> value.
    /// </summary>
    public static Money operator -(Money money, decimal amount)
    {
        return Subtract(money, amount);
    }

    /// <summary>
    /// Compares two <see cref="Money"/> values. Both operands must share the same currency
    /// — comparison across currencies is not defined and throws.
    /// </summary>
    /// <param name="baseValue">The first value to compare.</param>
    /// <param name="comparison">The second value to compare.</param>
    /// <returns>
    /// A signed number indicating the relative values of the two amounts:
    /// negative if <paramref name="baseValue"/> is less, zero if equal, positive if greater.
    /// </returns>
    /// <exception cref="CurrencyMismatchException">
    /// <paramref name="baseValue"/> and <paramref name="comparison"/> have different currencies.
    /// Use <see cref="TryCompare"/> for a non-throwing alternative.
    /// </exception>
    public static int Compare(in Money baseValue, in Money comparison)
    {
        EnsureCurrenciesMatch(in baseValue, in comparison);
        return decimal.Compare(baseValue.Amount, comparison.Amount);
    }

    /// <summary>
    /// Attempts to compare two <see cref="Money"/> values, returning <see langword="false"/>
    /// if their currencies differ rather than throwing.
    /// </summary>
    /// <param name="m1">The first value to compare.</param>
    /// <param name="m2">The second value to compare.</param>
    /// <param name="result">
    /// On success, a signed number indicating the relative amounts (negative / zero / positive).
    /// On failure, <c>0</c>.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if the values share a currency and were compared;
    /// <see langword="false"/> if the currencies differ.
    /// </returns>
    public static bool TryCompare(in Money m1, in Money m2, out int result)
    {
        if (m1.CurrencyCode != m2.CurrencyCode)
        {
            result = 0;
            return false;
        }

        result = decimal.Compare(m1.Amount, m2.Amount);
        return true;
    }

    /// <summary>Compares this value to <paramref name="obj"/>.</summary>
    /// <param name="obj">The value to compare against.</param>
    /// <returns>
    /// A signed number indicating the relative amounts (negative / zero / positive).
    /// </returns>
    /// <exception cref="CurrencyMismatchException">
    /// This value and <paramref name="obj"/> have different currencies. Use
    /// <see cref="TryCompare"/> for a non-throwing alternative.
    /// </exception>
    public int CompareTo(Money obj)
    {
        return Compare(this, obj);
    }

    /// <inheritdoc cref="IComparable.CompareTo(object)" />
    /// <exception cref="ArgumentException"><paramref name="obj"/> is not a <see cref="Money"/>.</exception>
    /// <exception cref="CurrencyMismatchException">
    /// <paramref name="obj"/> is a <see cref="Money"/> with a different currency from this value.
    /// </exception>
    int IComparable.CompareTo(object? obj)
    {
        return obj switch
        {
            null => 1,
            Money money => Compare(this, money),
            _ => throw new ArgumentException("A Money value is required for comparison.")
        };
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is Money money && Equals(this, money);
    }

    /// <summary>Determines whether this value equals <paramref name="other"/>.</summary>
    public bool Equals(Money other)
    {
        return Equals(this, other);
    }

    /// <summary>Determines whether two <see cref="Money"/> values are equal.</summary>
    public static bool Equals(in Money m1, in Money m2)
    {
        return decimal.Equals(m1.Amount, m2.Amount) && m1.CurrencyCode == m2.CurrencyCode;
    }

    /// <summary>Determines whether two <see cref="Money"/> values are equal.</summary>
    public static bool operator ==(Money m1, Money m2)
    {
        return Equals(m1, m2);
    }

    /// <summary>Determines whether two <see cref="Money"/> values are not equal.</summary>
    public static bool operator !=(Money m1, Money m2)
    {
        return !Equals(m1, m2);
    }

    /// <summary>Rounds <paramref name="value"/> to the specified <paramref name="decimals"/> using <paramref name="mode"/>.</summary>
    public static Money Round(in Money value, byte decimals, MidpointRounding mode)
    {
        return new(value.Amount, value.CurrencyCode, decimals, mode);
    }

    /// <summary>Rounds <paramref name="value"/> to the specified <paramref name="decimals"/>.</summary>
    public static Money Round(in Money value, byte decimals)
    {
        return new(value.Amount, value.CurrencyCode, decimals);
    }

    /// <summary>
    /// Returns a <see cref="Money"/> rounded to the natural decimal precision of its
    /// <see cref="CurrencyCode"/> using <see cref="MidpointRounding.AwayFromZero"/>.
    /// </summary>
    /// <returns>
    /// The value rounded to <see cref="CurrencyInfo.DecimalDigits"/>, or the unmodified
    /// value if the <see cref="CurrencyCode"/> has no <see cref="CurrencyInfo"/> registered
    /// (e.g. <see cref="CurrencyCode.NoCurrency"/> or an uninitialized
    /// <c>default(CurrencyCode)</c>).
    /// </returns>
    public Money RoundToCurrencyPrecision()
    {
        return RoundToCurrencyPrecision(MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Returns a <see cref="Money"/> rounded to the natural decimal precision of its
    /// <see cref="CurrencyCode"/> using the specified <paramref name="mode"/>.
    /// </summary>
    /// <param name="mode">The rounding mode applied at currency-precision midpoints.</param>
    /// <returns>
    /// The value rounded to <see cref="CurrencyInfo.DecimalDigits"/>, or the unmodified
    /// value if the <see cref="CurrencyCode"/> has no <see cref="CurrencyInfo"/> registered.
    /// </returns>
    public Money RoundToCurrencyPrecision(MidpointRounding mode)
    {
        var info = CurrencyCode.TryGetCurrencyInfo();
        if (info is null)
        {
            return this;
        }

        return new Money(Amount, CurrencyCode, (byte)info.DecimalDigits, mode);
    }

    /// <summary>Creates a <see cref="Money"/> denominated in British Pounds.</summary>
    public static Money BritishPound(decimal amount)
    {
        return new(amount, CurrencyCode.BritishPound);
    }

    /// <summary>Creates a <see cref="Money"/> denominated in Euros.</summary>
    public static Money Euro(decimal amount)
    {
        return new(amount, CurrencyCode.Euro);
    }

    /// <summary>Creates a <see cref="Money"/> denominated in US Dollars.</summary>
    public static Money UsDollar(decimal amount)
    {
        return new(amount, CurrencyCode.UsDollar);
    }

    /// <summary>Sums an enumeration of <see cref="Money"/> values; all currencies must match.</summary>
    public static Money Sum(IEnumerable<Money> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var totalAmount = decimal.Zero;
        var code = CurrencyCode.NoCurrency;

        using var enumerator = values.GetEnumerator();

        if (enumerator.MoveNext())
        {
            code = enumerator.Current.CurrencyCode;
            totalAmount = enumerator.Current.Amount;

            while (enumerator.MoveNext())
            {
                EnsureCurrenciesMatch(code, enumerator.Current.CurrencyCode);
                totalAmount += enumerator.Current.Amount;
            }
        }

        return new Money(totalAmount, code);
    }

    /// <summary>Sums a list of <see cref="Money"/> values; all currencies must match.</summary>
    public static Money Sum(IList<Money> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var totalAmount = decimal.Zero;

        var code = CurrencyCode.NoCurrency;

        if (values.Count > 0)
        {
            code = values[0].CurrencyCode;

            foreach (var v in values)
            {
                EnsureCurrenciesMatch(code, v.CurrencyCode);
                totalAmount += v.Amount;
            }
        }

        return new Money(totalAmount, code);
    }

    /// <summary>Sums an array of <see cref="Money"/> values; all currencies must match.</summary>
    public static Money Sum(Money[] values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var totalAmount = decimal.Zero;

        var code = CurrencyCode.NoCurrency;

        if (values.Length > 0)
        {
            code = values[0].CurrencyCode;

            foreach (var v in values)
            {
                EnsureCurrenciesMatch(code, v.CurrencyCode);
                totalAmount += v.Amount;
            }
        }

        return new Money(totalAmount, code);
    }

    /// <summary>
    /// Returns a string representation of the <see cref="Money"/> value. The format is based on the
    /// default decimal digits for the currency. If the <see cref="Amount"/> is stored to a greater
    /// precision, then that precision will be lost. The output of this method is therefore not suitable
    /// for serialization/deserialization.
    /// </summary>
    /// <returns>The formatted value.</returns>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <summary>
    /// Returns a string representation of the <see cref="Money"/> value. If <paramref name="format"/>
    /// is <see langword="null"/>, then a default format is provided, based on the default decimal digits
    /// for the currency. If the <see cref="Amount"/> is stored to a greater precision, then that
    /// precision will be lost. The default output is therefore not suitable for
    /// serialization/deserialization.
    /// </summary>
    /// <param name="format">The format specifier, or <see langword="null"/> for the default format.</param>
    /// <param name="formatProvider">The format provider, or <see langword="null"/> for the current culture.</param>
    /// <returns>The formatted value.</returns>
    public string ToString(string? format, IFormatProvider? formatProvider = null)
    {
        Span<char> buffer = stackalloc char[MaxLengthAsString];

        if (!TryFormat(buffer, out var charsWritten, format, formatProvider))
        {
            var rented = ArrayPool<char>.Shared.Rent(256);
            try
            {
                if (TryFormat(rented, out charsWritten, format, formatProvider))
                {
                    return new string(rented, 0, charsWritten);
                }
            }
            finally
            {
                ArrayPool<char>.Shared.Return(rented);
            }

            ThrowHelper.ThrowInvalidOperationException("Could not format Money");
            return null; // unreachable
        }

        return buffer[..charsWritten].ToString();
    }

    private const char Space = ' ';

    /// <summary>
    /// Tries to format the value of this <see cref="Money"/> instance into the provided span.
    /// </summary>
    /// <param name="destination">The destination span to write to.</param>
    /// <param name="charsWritten">When this method returns, contains the number of characters written.</param>
    /// <param name="format">The format specifier; supports <c>C</c> (currency, default), <c>G</c> (general) and <c>N</c> (numeric) with optional precision.</param>
    /// <param name="provider">An optional format provider used for the numeric portion.</param>
    /// <returns><see langword="true"/> if formatting succeeded; otherwise <see langword="false"/>.</returns>
    /// <exception cref="FormatException">Thrown when the format string is too long or unsupported.</exception>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        // > For decimals with an absolute value greater than or equal to 1.0m, the value is exact to at least 28 digits.
        if (format.Length > 30)
        {
            throw new FormatException("The format string is too long.");
        }

        if (IsDefault)
        {
            charsWritten = 0;
            return true;
        }

        var hasCurrencyCode = CurrencyCode != default;

        // 3-letter currency code + space + 1 digit is minimum when a currency code is present
        if (hasCurrencyCode && destination.Length < 5)
        {
            charsWritten = 0;
            return false;
        }

        if (hasCurrencyCode)
        {
            if (!CurrencyCode.TryFormat(destination, out charsWritten, default, provider))
            {
                charsWritten = 0;
                return false;
            }

            destination[charsWritten] = Space;
            charsWritten++;
        }
        else
        {
            charsWritten = 0;
        }

        if (format.IsEmpty)
        {
            format = ['C'];
        }

        var formatSymbol = false;

        switch (format[0] | 32)
        {
            case 'p' or 'r' or 'x' or 'd' or 'b' or 'e':
                throw new FormatException($"The format '{format}' is not supported.");
            case 'g':
            {
                // Given "G" we want to format all the significant digits for round-trip formatting.
                // Given "G{X}" we want "X" significant digits. In both cases, we do not need to know the `CurrencyInfo`,
                // so special case this as a fast path.
                if (!Amount.TryFormat(destination[charsWritten..], out var written, format, provider))
                {
                    charsWritten = 0;
                    return false;
                }

                charsWritten += written;
                return true;
            }
            case 'c':
                formatSymbol = true;
                break;
        }

        CurrencyInfo? currencyInfo = null;
        var hasNoCurrencyInfo = false;
        Span<char> adjustedFormatBuffer = stackalloc char[30];
        scoped ReadOnlySpan<char> effectiveFormat = format;

        if (formatSymbol)
        {
            currencyInfo = CurrencyCode.TryGetCurrencyInfo();
            hasNoCurrencyInfo = currencyInfo is null;

            if (!hasNoCurrencyInfo && currencyInfo!.Symbol is not null)
            {
                if (destination.Length < charsWritten + currencyInfo.Symbol!.Length)
                {
                    charsWritten = 0;
                    return false;
                }

                currencyInfo.Symbol.AsSpan().CopyTo(destination[charsWritten..]);
                charsWritten += currencyInfo.Symbol.Length;
            }

            if (effectiveFormat.Length == 1)
            {
                effectiveFormat = "N";
            }
            else
            {
                adjustedFormatBuffer[0] = 'N';
                effectiveFormat[1..].CopyTo(adjustedFormatBuffer[1..]);
                effectiveFormat = adjustedFormatBuffer[..effectiveFormat.Length];
            }
        }

        // Only append the currency's default decimal places when a single-letter standard C/F/N specifier
        // is given without explicit precision; custom specifiers such as "0" or "#" must be passed verbatim.
        if (effectiveFormat.Length != 1 || effectiveFormat[0] is not ('C' or 'c' or 'F' or 'f' or 'N' or 'n'))
        {
            if (!Amount.TryFormat(destination[charsWritten..], out var written, effectiveFormat, provider))
            {
                charsWritten = 0;
                return false;
            }

            charsWritten += written;
            return true;
        }

        if (!hasNoCurrencyInfo)
        {
            currencyInfo ??= CurrencyCode.TryGetCurrencyInfo();
        }

        var precision = currencyInfo?.DecimalDigits ?? 2;
        Span<char> precisionFormat = stackalloc char[3];
        var fmtWritten = WriteFormatString(precisionFormat, effectiveFormat, precision);

        if (!Amount.TryFormat(destination[charsWritten..], out var writtenA, precisionFormat[..fmtWritten], provider))
        {
            charsWritten = 0;
            return false;
        }

        charsWritten += writtenA;
        return true;

        static int WriteFormatString(Span<char> buffer, ReadOnlySpan<char> format, int precision)
        {
            buffer[0] = format[0];

            _ = precision.TryFormat(buffer[1..],
                out var writtenP,
                "D",
                NumberFormatInfo.InvariantInfo);

            return writtenP + 1;
        }
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Amount, CurrencyCode);
    }

    private static void EnsureCurrenciesMatch(in Money baseValue, in Money m2)
    {
        EnsureCurrenciesMatch(baseValue.CurrencyCode, m2.CurrencyCode);
    }

    internal static void EnsureCurrenciesMatch(CurrencyCode c1, CurrencyCode c2)
    {
        if (c1 != c2)
        {
            CurrencyMismatchException.Throw(
                "Money values with different currencies cannot be combined or compared.");
        }
    }

    /// <summary>Returns whether <paramref name="left"/> is less than <paramref name="right"/>. Both operands must share the same currency.</summary>
    /// <exception cref="CurrencyMismatchException">
    /// <paramref name="left"/> and <paramref name="right"/> have different currencies.
    /// Use <see cref="TryCompare"/> for a non-throwing alternative.
    /// </exception>
    public static bool operator <(Money left, Money right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Returns whether <paramref name="left"/> is less than or equal to <paramref name="right"/>. Both operands must share the same currency.</summary>
    /// <exception cref="CurrencyMismatchException">
    /// <paramref name="left"/> and <paramref name="right"/> have different currencies.
    /// Use <see cref="TryCompare"/> for a non-throwing alternative.
    /// </exception>
    public static bool operator <=(Money left, Money right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Returns whether <paramref name="left"/> is greater than <paramref name="right"/>. Both operands must share the same currency.</summary>
    /// <exception cref="CurrencyMismatchException">
    /// <paramref name="left"/> and <paramref name="right"/> have different currencies.
    /// Use <see cref="TryCompare"/> for a non-throwing alternative.
    /// </exception>
    public static bool operator >(Money left, Money right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Returns whether <paramref name="left"/> is greater than or equal to <paramref name="right"/>. Both operands must share the same currency.</summary>
    /// <exception cref="CurrencyMismatchException">
    /// <paramref name="left"/> and <paramref name="right"/> have different currencies.
    /// Use <see cref="TryCompare"/> for a non-throwing alternative.
    /// </exception>
    public static bool operator >=(Money left, Money right)
    {
        return left.CompareTo(right) >= 0;
    }

    /// <summary>
    /// Parses a <see cref="Money"/> value from the specified string.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">An optional format provider used for the numeric portion.</param>
    /// <returns>The parsed <see cref="Money"/> value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">The input is not in the expected format.</exception>
    public static Money Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>
    /// Attempts to parse a <see cref="Money"/> value from the specified string.
    /// </summary>
    /// <param name="s">The string to parse.</param>
    /// <param name="provider">An optional format provider used for the numeric portion.</param>
    /// <param name="result">On success, the parsed value; otherwise the default value.</param>
    /// <returns><see langword="true"/> if parsing succeeded; otherwise <see langword="false"/>.</returns>
    public static bool TryParse(string? s, IFormatProvider? provider, out Money result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>
    /// Parses a <see cref="Money"/> value from the specified span.
    /// </summary>
    /// <param name="s">The span to parse.</param>
    /// <param name="provider">An optional format provider used for the numeric portion.</param>
    /// <returns>The parsed <see cref="Money"/> value.</returns>
    /// <exception cref="FormatException">The input is not in the expected format.</exception>
    public static Money Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var money))
        {
            return money;
        }

        return ThrowHelper.ThrowFormatException<Money>($"Could not parse {nameof(Money)}");
    }

    /// <summary>
    /// Attempts to parse a <see cref="Money"/> value from the specified span.
    /// </summary>
    /// <param name="s">The span to parse.</param>
    /// <param name="provider">An optional format provider used for the numeric portion.</param>
    /// <param name="result">On success, the parsed value; otherwise the default value.</param>
    /// <returns><see langword="true"/> if parsing succeeded; otherwise <see langword="false"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Money result)
    {
        return TryParse(s, AmountNumberStyle, provider, out result);
    }

    internal static bool TryParse(ReadOnlySpan<char> s, NumberStyles amountStyle, IFormatProvider? provider, out Money result)
    {
        if (decimal.TryParse(s, amountStyle, provider, out var noCurrencyAmount))
        {
            result = new Money(noCurrencyAmount, CurrencyCode.NoCurrency);
            return true;
        }

        s = s.Trim();

        if (s.Length < 4
            || !char.IsAsciiLetter(s[0])
            || !char.IsAsciiLetter(s[1])
            || !char.IsAsciiLetter(s[2])
            || char.IsAsciiLetter(s[3]))
        {
            return Failed(out result);
        }

        Span<char> currency =
        [
            char.ToUpperInvariant(s[0]),
            char.ToUpperInvariant(s[1]),
            char.ToUpperInvariant(s[2]),
        ];

        if (!CurrencyCode.TryParse(currency, null, out var currencyCode))
        {
            return Failed(out result);
        }

        var amountSpan = s[3..].TrimStart();
        var currencyInfo = currencyCode.TryGetCurrencyInfo();

        if (currencyInfo?.Symbol is { Length: > 0 } symbol
            && amountSpan.StartsWith(symbol.AsSpan(), StringComparison.Ordinal))
        {
            amountSpan = amountSpan[symbol.Length..].TrimStart();
        }

        if (!decimal.TryParse(amountSpan, amountStyle, provider, out var amount))
        {
            return Failed(out result);
        }

        result = new Money(amount, currencyCode);
        return true;

        static bool Failed(out Money result)
        {
            result = default;
            return false;
        }
    }
}
