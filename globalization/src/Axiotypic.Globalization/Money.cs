// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    /// <summary>
    /// A length that holds any value in a standard format with no precision, in any culture that .NET provides.
    /// </summary>
    /// <remarks>A format with a precision, or a custom format, can need more.</remarks>
    public const int MaxLengthAsString = 64;

    /// <summary>The largest precision that .NET accepts in a standard numeric format.</summary>
    private const int MaxPrecision = 999_999_999;

    /// <summary>The length of a standard format with the largest precision.</summary>
    private const int MaxStandardFormatLength = 10;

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
    /// Initializes a <see cref="Money"/> from a number of minor units, such as cents.
    /// </summary>
    /// <param name="units">The amount in minor units.</param>
    /// <param name="decimals">The number of decimal digits in the minor unit, such as 2 for cents.</param>
    /// <param name="currencyCode">The currency.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="decimals"/> is more than 28, the most that a <see cref="decimal"/> can hold.
    /// </exception>
    public Money(long units, byte decimals, CurrencyCode currencyCode)
    {
        Guard.IsLessThanOrEqualTo(decimals, (byte)28);

        // One minor unit. The product is exact, because it has the same digits as units.
        Amount = units * new decimal(1, 0, 0, false, decimals);
        CurrencyCode = currencyCode;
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
    public static Money Add(in Money left, in Money right)
    {
        EnsureCurrenciesMatch(left.CurrencyCode, right.CurrencyCode);
        return new Money(decimal.Add(left.Amount, right.Amount), left.CurrencyCode);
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
    /// <param name="multiplier">A <see cref="decimal"/> multiplier.</param>
    /// <returns>
    /// A <see cref="Money"/> value with an amount equal to the amount of the
    /// <paramref name="money" /> multiplied by <paramref name="multiplier" /> with the same
    /// currency unit as <paramref name="money" />.
    /// </returns>
    public static Money Multiply(in Money money, decimal multiplier)
    {
        return new(decimal.Multiply(money.Amount, multiplier), money.CurrencyCode);
    }

    /// <summary>
    /// Multiplies a <see cref="Money"/> value by a specified amount.
    /// </summary>
    /// <param name="money">A <see cref="Money"/> value.</param>
    /// <param name="multiplier">A <see cref="decimal"/> multiplier.</param>
    /// <returns>
    ///     A <see cref="Money"/> value with an amount equal to the amount of the
    ///     <paramref name="money" /> multiplied by <paramref name="multiplier" /> with the same
    ///     currency unit as
    ///     <paramref name="money" />.
    /// </returns>
    public static Money operator *(Money money, decimal multiplier)
    {
        return Multiply(money, multiplier);
    }

    /// <summary>Subtracts <paramref name="right"/> from <paramref name="left"/> with matching currencies.</summary>
    public static Money Subtract(in Money left, in Money right)
    {
        EnsureCurrenciesMatch(left.CurrencyCode, right.CurrencyCode);
        return Subtract(in left, right.Amount);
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
    /// <param name="left">The first value to compare.</param>
    /// <param name="right">The second value to compare.</param>
    /// <returns>
    /// A signed number indicating the relative values of the two amounts:
    /// negative if <paramref name="left"/> is less, zero if equal, positive if greater.
    /// </returns>
    /// <exception cref="CurrencyMismatchException">
    /// <paramref name="left"/> and <paramref name="right"/> have different currencies.
    /// Use <see cref="TryCompare"/> for a non-throwing alternative.
    /// </exception>
    public static int Compare(in Money left, in Money right)
    {
        EnsureCurrenciesMatch(left.CurrencyCode, right.CurrencyCode);
        return decimal.Compare(left.Amount, right.Amount);
    }

    /// <summary>
    /// Attempts to compare two <see cref="Money"/> values, returning <see langword="false"/>
    /// if their currencies differ rather than throwing.
    /// </summary>
    /// <param name="left">The first value to compare.</param>
    /// <param name="right">The second value to compare.</param>
    /// <param name="result">
    /// On success, a signed number indicating the relative amounts (negative / zero / positive).
    /// On failure, <c>0</c>.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if the values share a currency and were compared;
    /// <see langword="false"/> if the currencies differ.
    /// </returns>
    public static bool TryCompare(in Money left, in Money right, out int result)
    {
        if (left.CurrencyCode != right.CurrencyCode)
        {
            result = 0;
            return false;
        }

        result = decimal.Compare(left.Amount, right.Amount);
        return true;
    }

    /// <summary>Compares this value to <paramref name="other"/>.</summary>
    /// <param name="other">The value to compare against.</param>
    /// <returns>
    /// A signed number indicating the relative amounts (negative / zero / positive).
    /// </returns>
    /// <exception cref="CurrencyMismatchException">
    /// This value and <paramref name="other"/> have different currencies. Use
    /// <see cref="TryCompare"/> for a non-throwing alternative.
    /// </exception>
    public int CompareTo(Money other)
    {
        return Compare(this, other);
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
            _ => throw new ArgumentException("A Money value is required for comparison.", nameof(obj))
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
    public static bool Equals(in Money left, in Money right)
    {
        return decimal.Equals(left.Amount, right.Amount) && left.CurrencyCode == right.CurrencyCode;
    }

    /// <summary>Determines whether two <see cref="Money"/> values are equal.</summary>
    public static bool operator ==(Money left, Money right)
    {
        return Equals(left, right);
    }

    /// <summary>Determines whether two <see cref="Money"/> values are not equal.</summary>
    public static bool operator !=(Money left, Money right)
    {
        return !Equals(left, right);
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
        return CurrencyCode.TryGetCurrencyInfo() is { } info
            ? new Money(Math.Round(Amount, info.DecimalDigits, mode), CurrencyCode)
            : this;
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

    /// <summary>Adds <see cref="Money"/> values. All of them must have the same currency.</summary>
    /// <param name="values">The values to add.</param>
    /// <returns>The total, or <see cref="Zero"/> if there are no values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="CurrencyMismatchException">The values have different currencies.</exception>
    public static Money Sum(IEnumerable<Money> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        // An enumerator can take three times as long, once a process has added up more than one type of collection.
        return values switch
        {
            Money[] array => Sum(array.AsSpan()),
            List<Money> list => Sum(CollectionsMarshal.AsSpan(list)),
            _ => values.Sum(static value => value),
        };
    }

    private static Money Sum(ReadOnlySpan<Money> values)
    {
        if (values.IsEmpty)
        {
            return Zero;
        }

        var currencyCode = values[0].CurrencyCode;
        var amount = decimal.Zero;

        foreach (var value in values)
        {
            EnsureCurrenciesMatch(currencyCode, value.CurrencyCode);
            amount += value.Amount;
        }

        return new Money(amount, currencyCode);
    }

    /// <summary>
    /// Returns the value in the <c>C</c> format and the current culture, such as <c>GBP £1,234.50</c>.
    /// </summary>
    /// <remarks>
    /// This rounds the amount to the decimal digits of the currency. Use the <c>G</c> format to keep every digit.
    /// </remarks>
    public override string ToString()
    {
        return ToString(null, null);
    }

    /// <summary>
    /// Returns the value in the given format.
    /// </summary>
    /// <param name="format">
    /// A format that <see cref="TryFormat"/> accepts, or <see langword="null"/> for <c>C</c>.
    /// </param>
    /// <param name="formatProvider">The culture of the amount, or <see langword="null"/> for the current culture.</param>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider = null)
    {
        Span<char> buffer = stackalloc char[MaxLengthAsString];

        if (TryFormat(buffer, out var charsWritten, format, formatProvider))
        {
            return new string(buffer[..charsWritten]);
        }

        // Only a precision or a custom format gets here, and the text can have any length.
        Span<char> formatBuffer = stackalloc char[MaxStandardFormatLength];
        var amountFormat = GetAmountFormat(format, formatBuffer, out var symbol).ToString();
        var code = CurrencyCode == default ? "" : $"{CurrencyCode} ";
        return string.Concat(code, symbol, Amount.ToString(amountFormat, formatProvider));
    }

    /// <summary>
    /// Tries to write the currency code, a space and the amount. The default value has no text.
    /// </summary>
    /// <param name="destination">The span to write to.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <param name="format">One of the formats in the remarks. An empty format is <c>C</c>.</param>
    /// <param name="provider">The culture of the amount, or <see langword="null"/> for the current culture.</param>
    /// <returns>Whether <paramref name="destination"/> is long enough.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    /// <remarks>
    /// <list type="table">
    /// <listheader><term>Format</term><description>Text for 1234.5 pounds, in the invariant culture</description></listheader>
    /// <item><term><c>C</c></term><description><c>GBP £1,234.50</c>, with the symbol if <see cref="CurrencyInfo"/> has one.</description></item>
    /// <item><term><c>N</c></term><description><c>GBP 1,234.50</c></description></item>
    /// <item><term><c>F</c></term><description><c>GBP 1234.50</c></description></item>
    /// <item><term><c>G</c></term><description><c>GBP 1234.5</c>, with every digit that is stored.</description></item>
    /// </list>
    /// <para>
    /// <c>C</c>, <c>N</c> and <c>F</c> round to the decimal digits of the currency, or to two if it has no minor unit. A
    /// precision overrides that, as in <c>N4</c>. For <c>G</c>, a precision is the number of significant digits. Other
    /// standard formats, such as <c>P</c> and <c>E</c>, are not supported. A custom format, such as <c>0.00</c>, applies to
    /// the amount as it does to a <see cref="decimal"/>.
    /// </para>
    /// </remarks>
    public bool TryFormat(
        Span<char> destination,
        out int charsWritten,
        ReadOnlySpan<char> format,
        IFormatProvider? provider)
    {
        charsWritten = 0;

        // This checks the format before the buffer, so false always means that a longer buffer will do.
        Span<char> formatBuffer = stackalloc char[MaxStandardFormatLength];
        var amountFormat = GetAmountFormat(format, formatBuffer, out var symbol);

        if (IsDefault)
        {
            return true;
        }

        var length = 0;

        if (CurrencyCode != default)
        {
            if (destination.Length <= CurrencyCode.Length
                || !CurrencyCode.TryFormat(destination, out length, default, provider))
            {
                return false;
            }

            destination[length++] = ' ';
        }

        if (!symbol.TryCopyTo(destination[length..]))
        {
            return false;
        }

        length += symbol.Length;

        if (!Amount.TryFormat(destination[length..], out var amountLength, amountFormat, provider))
        {
            return false;
        }

        charsWritten = length + amountLength;
        return true;
    }

    /// <summary>
    /// Gets the format to give <see cref="Amount"/>, and the symbol to write before it.
    /// </summary>
    private ReadOnlySpan<char> GetAmountFormat(
        ReadOnlySpan<char> format,
        Span<char> buffer,
        out ReadOnlySpan<char> symbol)
    {
        symbol = default;

        // As in .NET, a NUL ends the format.
        if (format.IndexOf('\0') is >= 0 and var end)
        {
            format = format[..end];
        }

        if (format.IsEmpty)
        {
            format = "C";
        }

        // As in .NET, a standard format is one letter with an optional precision, and anything else is a custom format.
        var digits = format[1..];
        if (!char.IsAsciiLetter(format[0]) || digits.ContainsAnyExceptInRange('0', '9'))
        {
            return format;
        }

        var specifier = char.ToUpperInvariant(format[0]);
        var precision = 0;

        if (specifier is not ('C' or 'F' or 'G' or 'N')
            || (!digits.IsEmpty
                && (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out precision)
                    || precision > MaxPrecision)))
        {
            throw new FormatException($"The format '{format}' is not supported.");
        }

        // The case of G sets the case of an exponent, so keep it.
        if (specifier == 'G')
        {
            return format;
        }

        if (specifier == 'C' || digits.IsEmpty)
        {
            var info = CurrencyCode.TryGetCurrencyInfo();

            if (specifier == 'C')
            {
                specifier = 'N';
                symbol = info?.Symbol;
            }

            if (digits.IsEmpty)
            {
                precision = info?.DecimalDigits ?? 2;
            }
        }

        buffer[0] = specifier;
        _ = precision.TryFormat(buffer[1..], out var precisionLength, default, CultureInfo.InvariantCulture);
        return buffer[..(precisionLength + 1)];
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Amount, CurrencyCode);
    }

    internal static void EnsureCurrenciesMatch(CurrencyCode left, CurrencyCode right)
    {
        if (left != right)
        {
            throw new CurrencyMismatchException("Money values with different currencies cannot be combined or compared.");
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
        if (decimal.TryParse(s, amountStyle, provider, out var amount))
        {
            result = new Money(amount, CurrencyCode.NoCurrency);
            return true;
        }

        result = default;
        s = s.Trim();

        if (s.Length <= CurrencyCode.Length
            || !CurrencyCode.TryParse(s[..CurrencyCode.Length], provider, out var currencyCode))
        {
            return false;
        }

        s = s[CurrencyCode.Length..].TrimStart();

        if (currencyCode.TryGetCurrencyInfo()?.Symbol is { } symbol && s.StartsWith(symbol, StringComparison.Ordinal))
        {
            s = s[symbol.Length..].TrimStart();
        }

        if (!decimal.TryParse(s, amountStyle, provider, out amount))
        {
            return false;
        }

        result = new Money(amount, currencyCode);
        return true;
    }
}
