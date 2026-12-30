// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.Globalization.Text.Json;

namespace Axiotypic.Globalization;

/// <summary>
/// An amount in a currency.
/// </summary>
/// <remarks>
/// <para>
/// The amount is a <see cref="decimal"/>, which holds 28 or 29 significant digits. Arithmetic and parsing round to that
/// if they must. Only the members that say so round further, and they take midpoints away from zero, so 2.5 becomes 3,
/// unless you give them another mode.
/// </para>
/// <para>
/// Every value has a currency, except the default value, which is zero and which <see cref="IsDefault"/> reports. The
/// default value formats as empty text, which cannot be parsed, but the JSON converters write it and read it back. For
/// an amount that is in no currency, name <see cref="CurrencyCode.NoCurrency"/>.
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

    // NumberGroupSizes returns a copy. Reuse it for read-only formats without keeping the formats alive.
    private static readonly ConditionalWeakTable<NumberFormatInfo, int[]> s_groupSizes = new();

    internal const NumberStyles AmountNumberStyle =
        NumberStyles.AllowDecimalPoint |
        NumberStyles.AllowLeadingSign |
        NumberStyles.AllowExponent |
        NumberStyles.AllowThousands |
        NumberStyles.AllowLeadingWhite |
        NumberStyles.AllowTrailingWhite;

    /// <summary>Initializes an amount in a currency.</summary>
    /// <remarks>The parameters have the names of the properties, so that EF Core can use this constructor.</remarks>
    /// <exception cref="ArgumentException">
    /// <paramref name="currencyCode"/> is the default value, and <paramref name="amount"/> is not zero.
    /// </exception>
    public Money(decimal amount, CurrencyCode currencyCode)
    {
        if (currencyCode == default && amount != decimal.Zero)
        {
            throw new ArgumentException("An amount that is not zero needs a currency.", nameof(currencyCode));
        }

        Amount = amount;
        CurrencyCode = currencyCode;
    }

    /// <summary>
    /// Initializes an amount in a currency, rounded to a number of decimal places, with midpoints away from zero.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="decimals"/> exceeds 28.</exception>
    /// <inheritdoc cref="Money(decimal, CurrencyCode)" path="/exception"/>
    public Money(decimal amount, CurrencyCode currencyCode, byte decimals)
        : this(amount, currencyCode, decimals, MidpointRounding.AwayFromZero)
    {
    }

    /// <summary>Initializes an amount in a currency, rounded to a number of decimal places.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="decimals"/> exceeds 28.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="mode"/> is invalid, or <paramref name="currencyCode"/> is the default value and
    /// <paramref name="amount"/> is nonzero before rounding.
    /// </exception>
    public Money(decimal amount, CurrencyCode currencyCode, byte decimals, MidpointRounding mode)
        : this(amount, currencyCode)
    {
        // The other constructor has checked the amount before rounding, which can make it zero.
        Amount = Math.Round(amount, decimals, mode);
    }

    /// <summary>Gets the amount.</summary>
    public decimal Amount { get; }

    /// <summary>Gets the numeric code, decimal digits and symbol of the currency.</summary>
    /// <exception cref="InvalidOperationException">
    /// There are none, because ISO 4217 gives the code no minor unit or this is the default value.
    /// </exception>
    public CurrencyInfo GetCurrencyInfo()
    {
        return CurrencyInfo.GetInfo(CurrencyCode);
    }

    /// <summary>Gets the currency.</summary>
    public CurrencyCode CurrencyCode { get; }

    /// <summary>
    /// Gets whether this is the default value: zero, with no currency code. It is what a parse that fails returns.
    /// </summary>
    /// <remarks>
    /// The constructors refuse an amount that is not zero and has no currency. Code that sets the fields itself, such
    /// as EF Core's change tracker, can still make one. That is not the default value. It formats without a code, and
    /// the JSON converters refuse to write it.
    /// </remarks>
    public bool IsDefault => Amount == decimal.Zero && CurrencyCode == default;

    /// <summary>Gets whether the amount is zero, in any currency.</summary>
    public bool IsZero => Amount == decimal.Zero;

    /// <summary>Gets whether the amount is more than zero.</summary>
    public bool IsPositive => Amount > decimal.Zero;

    /// <summary>Gets whether the amount is less than zero.</summary>
    public bool IsNegative => Amount < decimal.Zero;

    /// <summary>Creates zero in a currency.</summary>
    /// <param name="currencyCode">
    /// The currency. If unset, the result is the default value, which cannot be added to an amount with a currency.
    /// </param>
    public static Money Zero(CurrencyCode currencyCode)
    {
        return new(decimal.Zero, currencyCode);
    }

    /// <summary>
    /// Creates an amount from a number of minor units, such as cents. ISO 4217 gives the size of the unit, so 1250 is
    /// 12.50 US dollars but 1250 yen.
    /// </summary>
    /// <param name="units">The amount in minor units.</param>
    /// <param name="currencyCode">The currency.</param>
    /// <exception cref="InvalidOperationException">
    /// ISO 4217 gives the currency no minor unit, or <paramref name="currencyCode"/> is the default value.
    /// </exception>
    public static Money FromMinorUnits(long units, CurrencyCode currencyCode)
    {
        return FromMinorUnits(units, currencyCode, GetMinorUnitDecimals(currencyCode));
    }

    /// <summary>
    /// Creates an amount from a number of minor units of a given size, for a system that does not use the size in
    /// ISO 4217.
    /// </summary>
    /// <param name="units">The amount in minor units.</param>
    /// <param name="currencyCode">The currency.</param>
    /// <param name="decimals">The number of decimal digits in the minor unit, such as 2 for cents.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="decimals"/> is more than 28, the most that a <see cref="decimal"/> can hold.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="currencyCode"/> is the default value, and <paramref name="units"/> is not zero.
    /// </exception>
    public static Money FromMinorUnits(long units, CurrencyCode currencyCode, byte decimals)
    {
        // The product is exact, because it has the same digits as units.
        return new(units * GetMinorUnit(decimals), currencyCode);
    }

    /// <summary>
    /// Gets the amount as a number of minor units, such as cents. ISO 4217 gives the size of the unit, so 12.50 US
    /// dollars is 1250, and so is 1250 yen.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The amount is not a whole number of minor units, so <see cref="RoundToCurrencyPrecision()"/> would change it. Or
    /// ISO 4217 gives the currency no minor unit, or this is the default value.
    /// </exception>
    /// <exception cref="OverflowException">The number is too large for a <see cref="long"/>.</exception>
    public long ToMinorUnits()
    {
        return ToMinorUnits(GetMinorUnitDecimals(CurrencyCode));
    }

    /// <summary>
    /// Gets the amount as a number of minor units of a given size, for a system that does not use the size in ISO 4217.
    /// </summary>
    /// <param name="decimals">The number of decimal digits in the minor unit, such as 2 for cents.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="decimals"/> is more than 28, the most that a <see cref="decimal"/> can hold.
    /// </exception>
    /// <exception cref="InvalidOperationException">The amount is not a whole number of minor units.</exception>
    /// <exception cref="OverflowException">The number is too large for a <see cref="long"/>.</exception>
    public long ToMinorUnits(byte decimals)
    {
        var minorUnit = GetMinorUnit(decimals);
        var units = decimal.ToInt64(Amount / minorUnit);

        // Converting back is exact, so this finds any digits that the conversion lost.
        return units * minorUnit == Amount
            ? units
            : throw new InvalidOperationException(
                $"The amount has more than {decimals} decimal places. Round it before converting it to minor units.");
    }

    /// <summary>
    /// Splits the amount into equal shares in whole minor units, such as cents, that add up to it. If there are units
    /// left over, the first shares have one more each, so 100 US dollars in three shares is 33.34, 33.33 and 33.33.
    /// A negative amount gives the same shares with the sign changed.
    /// </summary>
    /// <param name="count">The number of shares.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than one.</exception>
    /// <inheritdoc cref="ToMinorUnits()" path="/exception"/>
    public Money[] Split(int count)
    {
        // Check the argument before the amount and its currency, as the other overload does.
        Guard.IsGreaterThan(count, 0);
        return Split(count, GetMinorUnitDecimals(CurrencyCode));
    }

    /// <summary>
    /// Splits the amount into equal shares that add up to it, in whole units of a given size. If there are units left
    /// over, the first shares have one more each. A negative amount gives the same shares with the sign changed. To
    /// split in a ratio such as 3 to 1, use <see cref="SplitByRatio(ReadOnlySpan{decimal})"/>.
    /// </summary>
    /// <param name="count">The number of shares.</param>
    /// <param name="decimals">The number of decimal digits in the unit, such as 2 for cents.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="count"/> is less than one, or <paramref name="decimals"/> is more than 28.
    /// </exception>
    /// <exception cref="InvalidOperationException">The amount is not a whole number of units.</exception>
    /// <exception cref="OverflowException">The number of units is too large for a <see cref="long"/>.</exception>
    public Money[] Split(int count, byte decimals)
    {
        Guard.IsGreaterThan(count, 0);

        // The remainder has the sign of the amount.
        var (units, left) = Math.DivRem(ToMinorUnits(decimals), count);
        var shares = new Money[count];
        var larger = shares.AsSpan(0, (int)Math.Abs(left));

        larger.Fill(FromMinorUnits(units + Math.Sign(left), CurrencyCode, decimals));
        shares.AsSpan(larger.Length).Fill(FromMinorUnits(units, CurrencyCode, decimals));
        return shares;
    }

    /// <summary>
    /// Splits the amount in a ratio, into shares in whole minor units, such as cents, that add up to it. Each share is
    /// less than one minor unit from its exact size.
    /// </summary>
    /// <param name="ratio">
    /// The size of each share compared with the others, so 70 and 30 give the same shares as 0.7 and 0.3. They can be
    /// amounts, such as the lines of an order that share a discount. A share of zero gets nothing.
    /// </param>
    /// <remarks>
    /// Each exact share is cut to whole units. The units left over go one each to the shares that lost most, the
    /// earlier one first if two lost the same. In the ratio 3 to 3 to 1, ten units is 4, 4 and 2. A negative amount
    /// gives the same shares with the sign changed.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <paramref name="ratio"/> has a negative number, or none that is more than zero.
    /// </exception>
    /// <inheritdoc cref="ToMinorUnits()" path="/exception"/>
    public Money[] SplitByRatio(ReadOnlySpan<decimal> ratio)
    {
        // A params overload would interpret SplitByRatio(70, 30, 2) as three shares.
        return SplitByRatioCore(ratio, null);
    }

    /// <summary>
    /// Splits the amount in a ratio, into shares that add up to it, in whole units of a given size. Each share is less
    /// than one unit from its exact size.
    /// </summary>
    /// <param name="ratio">The size of each share compared with the others.</param>
    /// <param name="decimals">The number of decimal digits in the unit, such as 2 for cents.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="ratio"/> has a negative number, or none that is more than zero.
    /// </exception>
    /// <inheritdoc cref="SplitByRatio(ReadOnlySpan{decimal})" path="/remarks"/>
    /// <inheritdoc cref="ToMinorUnits(byte)" path="/exception"/>
    public Money[] SplitByRatio(ReadOnlySpan<decimal> ratio, byte decimals)
    {
        return SplitByRatioCore(ratio, decimals);
    }

    private Money[] SplitByRatioCore(ReadOnlySpan<decimal> ratio, byte? decimals)
    {
        // Report a bad ratio before looking up the currency or converting the amount.
        LargestRemainder.CheckRatio(ratio);
        var digits = decimals ?? GetMinorUnitDecimals(CurrencyCode);
        var units = LargestRemainder.Divide(ToMinorUnits(digits), ratio);
        var shares = new Money[units.Length];

        for (var i = 0; i < shares.Length; i++)
        {
            shares[i] = FromMinorUnits(units[i], CurrencyCode, digits);
        }

        return shares;
    }

    private static byte GetMinorUnitDecimals(CurrencyCode currencyCode)
    {
        return CurrencyInfo.TryGetInfo(currencyCode, out var info)
            ? (byte)info.DecimalDigits
            : throw new InvalidOperationException(
                currencyCode == default
                    ? "An amount with no currency has no minor unit. Give the number of decimals."
                    : $"ISO 4217 gives {currencyCode} no minor unit. Give the number of decimals.");
    }

    private static decimal GetMinorUnit(byte decimals)
    {
        Guard.IsLessThanOrEqualTo(decimals, (byte)28);
        return new decimal(1, 0, 0, false, decimals);
    }

    /// <summary>Adds two amounts in the same currency.</summary>
    /// <exception cref="CurrencyMismatchException">The currencies are different.</exception>
    /// <exception cref="OverflowException">The sum exceeds the range of a <see cref="decimal"/>.</exception>
    public static Money Add(in Money left, in Money right)
    {
        EnsureCurrenciesMatch(left.CurrencyCode, right.CurrencyCode);
        return new Money(decimal.Add(left.Amount, right.Amount), left.CurrencyCode);
    }

    /// <inheritdoc cref="Add"/>
    public static Money operator +(Money left, Money right)
    {
        return Add(left, right);
    }

    /// <summary>Divides an amount by a number and keeps its currency.</summary>
    /// <exception cref="DivideByZeroException"><paramref name="divisor"/> is zero.</exception>
    /// <exception cref="OverflowException">The quotient exceeds the range of a <see cref="decimal"/>.</exception>
    public static Money Divide(in Money dividend, decimal divisor)
    {
        return new(decimal.Divide(dividend.Amount, divisor), dividend.CurrencyCode);
    }

    /// <inheritdoc cref="Divide"/>
    public static Money operator /(Money dividend, decimal divisor)
    {
        return Divide(dividend, divisor);
    }

    /// <summary>Multiplies an amount by a number and keeps its currency.</summary>
    /// <exception cref="OverflowException">The product exceeds the range of a <see cref="decimal"/>.</exception>
    public static Money Multiply(in Money money, decimal multiplier)
    {
        return new(decimal.Multiply(money.Amount, multiplier), money.CurrencyCode);
    }

    /// <inheritdoc cref="Multiply"/>
    public static Money operator *(Money money, decimal multiplier)
    {
        return Multiply(money, multiplier);
    }

    /// <summary>Subtracts <paramref name="right"/> from <paramref name="left"/>, which has the same currency.</summary>
    /// <exception cref="CurrencyMismatchException">The currencies are different.</exception>
    /// <exception cref="OverflowException">The difference exceeds the range of a <see cref="decimal"/>.</exception>
    public static Money Subtract(in Money left, in Money right)
    {
        EnsureCurrenciesMatch(left.CurrencyCode, right.CurrencyCode);
        return new Money(decimal.Subtract(left.Amount, right.Amount), left.CurrencyCode);
    }

    /// <inheritdoc cref="Subtract"/>
    public static Money operator -(Money left, Money right)
    {
        return Subtract(left, right);
    }

    /// <summary>Changes the sign of an amount and keeps its currency.</summary>
    public static Money Negate(in Money value)
    {
        return new(decimal.Negate(value.Amount), value.CurrencyCode);
    }

    /// <inheritdoc cref="Negate"/>
    public static Money operator -(Money value)
    {
        return Negate(value);
    }

    /// <summary>
    /// Compares two amounts in the same currency.
    /// </summary>
    /// <returns>
    /// Less than zero if <paramref name="left"/> is less, zero if the amounts are equal, and more than zero if
    /// <paramref name="left"/> is more.
    /// </returns>
    /// <exception cref="CurrencyMismatchException">
    /// The currencies are different. <see cref="TryCompare"/> returns <see langword="false"/> instead.
    /// </exception>
    public static int Compare(in Money left, in Money right)
    {
        EnsureCurrenciesMatch(left.CurrencyCode, right.CurrencyCode);
        return decimal.Compare(left.Amount, right.Amount);
    }

    /// <summary>
    /// Compares two amounts if they have the same currency.
    /// </summary>
    /// <param name="left">The first amount.</param>
    /// <param name="right">The second amount.</param>
    /// <param name="result">
    /// Less than zero if <paramref name="left"/> is less, zero if the amounts are equal, and more than zero if
    /// <paramref name="left"/> is more. Zero if the currencies are different.
    /// </param>
    /// <returns>Whether the currencies are the same.</returns>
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

    /// <summary>Compares this amount with another in the same currency.</summary>
    /// <exception cref="CurrencyMismatchException">
    /// The currencies are different. <see cref="TryCompare"/> returns <see langword="false"/> instead.
    /// </exception>
    public int CompareTo(Money other)
    {
        return Compare(this, other);
    }

    /// <inheritdoc cref="IComparable.CompareTo(object)" />
    /// <exception cref="ArgumentException">
    /// <paramref name="obj"/> is neither a <see cref="Money"/> nor <see langword="null"/>.
    /// </exception>
    /// <exception cref="CurrencyMismatchException"><paramref name="obj"/> has a different currency.</exception>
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

    /// <summary>
    /// Returns whether the amounts and the currencies are the same. The scale does not matter, so 1.5 equals 1.50.
    /// </summary>
    public bool Equals(Money other)
    {
        return Equals(this, other);
    }

    /// <inheritdoc cref="Equals(Money)"/>
    public static bool Equals(in Money left, in Money right)
    {
        return decimal.Equals(left.Amount, right.Amount) && left.CurrencyCode == right.CurrencyCode;
    }

    /// <inheritdoc cref="Equals(Money)"/>
    public static bool operator ==(Money left, Money right)
    {
        return Equals(left, right);
    }

    /// <summary>Returns whether the amounts or the currencies are different.</summary>
    public static bool operator !=(Money left, Money right)
    {
        return !Equals(left, right);
    }

    /// <summary>Rounds an amount to a number of decimal places.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="decimals"/> exceeds 28.</exception>
    /// <exception cref="ArgumentException"><paramref name="mode"/> is invalid.</exception>
    public static Money Round(in Money value, byte decimals, MidpointRounding mode)
    {
        return new(value.Amount, value.CurrencyCode, decimals, mode);
    }

    /// <summary>
    /// Rounds an amount to a number of decimal places, with midpoints away from zero.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="decimals"/> exceeds 28.</exception>
    public static Money Round(in Money value, byte decimals)
    {
        return new(value.Amount, value.CurrencyCode, decimals);
    }

    /// <summary>
    /// Rounds the amount to the decimal digits of its currency, with midpoints away from zero.
    /// </summary>
    /// <returns>The rounded value, or this value if it has no currency or the currency has no minor unit.</returns>
    public Money RoundToCurrencyPrecision()
    {
        return RoundToCurrencyPrecision(MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Rounds the amount to the decimal digits of its currency.
    /// </summary>
    /// <param name="mode">The rounding rule.</param>
    /// <returns>The rounded value, or this value if it has no currency or the currency has no minor unit.</returns>
    /// <exception cref="ArgumentException">
    /// The currency has a minor unit and <paramref name="mode"/> is invalid.
    /// </exception>
    public Money RoundToCurrencyPrecision(MidpointRounding mode)
    {
        return CurrencyCode.TryGetCurrencyInfo() is { } info
            ? new Money(Math.Round(Amount, info.DecimalDigits, mode), CurrencyCode)
            : this;
    }

    /// <summary>Creates an amount in British pounds.</summary>
    public static Money BritishPound(decimal amount)
    {
        return new(amount, CurrencyCode.BritishPound);
    }

    /// <summary>Creates an amount in euros.</summary>
    public static Money Euro(decimal amount)
    {
        return new(amount, CurrencyCode.Euro);
    }

    /// <summary>Creates an amount in US dollars.</summary>
    public static Money UsDollar(decimal amount)
    {
        return new(amount, CurrencyCode.UsDollar);
    }

    /// <summary>Adds <see cref="Money"/> values that are all in one currency.</summary>
    /// <param name="values">The values to add.</param>
    /// <param name="currencyCode">
    /// The currency of the values and of the total. If it was never set, the sum of no values is the default value.
    /// </param>
    /// <returns>The total, which is zero in the currency if there are no values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="CurrencyMismatchException">A value has another currency.</exception>
    /// <exception cref="OverflowException">A running total exceeds the range of a <see cref="decimal"/>.</exception>
    public static Money Sum(IEnumerable<Money> values, CurrencyCode currencyCode)
    {
        ArgumentNullException.ThrowIfNull(values);

        // Avoid an enumerator for arrays and lists. A derived list may enumerate different values from those it stores.
        return values switch
        {
            Money[] array => Sum(array.AsSpan(), currencyCode),
            List<Money> list when list.GetType() == typeof(List<Money>)
                => Sum(CollectionsMarshal.AsSpan(list), currencyCode),
            _ => values.Sum(static value => value, currencyCode),
        };
    }

    private static Money Sum(ReadOnlySpan<Money> values, CurrencyCode currencyCode)
    {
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
    /// This rounds to the currency's minor unit, or to two decimals if it has none. Use <c>G</c> to keep every digit.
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
    /// <remarks>Use a trusted format. A large precision can require a very long string.</remarks>
    public string ToString(string? format, IFormatProvider? formatProvider = null)
    {
        Span<char> buffer = stackalloc char[MaxLengthAsString];

        if (TryFormat(buffer, out var charsWritten, format, formatProvider))
        {
            return new string(buffer[..charsWritten]);
        }

        // A precision, a custom format or long separators can overflow the fixed buffer.
        Span<char> formatBuffer = stackalloc char[MaxStandardFormatLength];
        var amountFormat = GetAmountFormat(format, formatBuffer, out var symbol, out _).ToString();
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
        var amountFormat = GetAmountFormat(format, formatBuffer, out var symbol, out var minimumLength);

        if (IsDefault)
        {
            return true;
        }

        var length = 0;

        // Only a value that skipped the constructors has an amount and no code. See IsDefault.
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

        // Decimal can build the full text in a temporary buffer even when the destination is small.
        if (destination.Length - length < minimumLength
            || !Amount.TryFormat(destination[length..], out var amountLength, amountFormat, provider))
        {
            return false;
        }

        charsWritten = length + amountLength;
        return true;
    }

    /// <summary>
    /// Gets the format for <see cref="Amount"/>, the symbol to write before it and a lower bound on its length.
    /// </summary>
    private ReadOnlySpan<char> GetAmountFormat(
        ReadOnlySpan<char> format,
        Span<char> buffer,
        out ReadOnlySpan<char> symbol,
        out int minimumLength)
    {
        symbol = default;
        minimumLength = 0;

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
        if (!char.IsAsciiLetter(format[0]))
        {
            return format;
        }

        var specifier = char.ToUpperInvariant(format[0]);
        var digits = format[1..];
        var isCustom = false;

        if (digits.IndexOfAnyExceptInRange('0', '9') is >= 0 and var digitCount)
        {
            digits = digits[..digitCount];
            isCustom = true;
        }

        var precision = 0;

        // As in .NET, the digits after the letter have the same limit in a custom format.
        if ((!isCustom && specifier is not ('C' or 'F' or 'G' or 'N'))
            || (!digits.IsEmpty
                && (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out precision)
                    || precision > MaxPrecision)))
        {
            throw new FormatException("Unsupported Money format or precision.");
        }

        if (isCustom)
        {
            return format;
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

        // C, N and F need an integer digit and, if there is a fraction, at least one separator character.
        minimumLength = precision == 0 ? 1 : precision + 2;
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
            ThrowCurrencyMismatch(left, right);
        }
    }

    [DoesNotReturn]
    private static void ThrowCurrencyMismatch(CurrencyCode left, CurrencyCode right)
    {
        throw new CurrencyMismatchException(
            $"Money values with different currencies cannot be combined or compared: {Name(left)} and {Name(right)}.");

        static string Name(CurrencyCode currencyCode)
        {
            return currencyCode == default ? "no currency" : currencyCode.ToString();
        }
    }

    /// <summary>Returns whether <paramref name="left"/> is less than <paramref name="right"/>.</summary>
    /// <inheritdoc cref="Compare" path="/exception"/>
    public static bool operator <(Money left, Money right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Returns whether <paramref name="left"/> is less than or equal to <paramref name="right"/>.</summary>
    /// <inheritdoc cref="Compare" path="/exception"/>
    public static bool operator <=(Money left, Money right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Returns whether <paramref name="left"/> is greater than <paramref name="right"/>.</summary>
    /// <inheritdoc cref="Compare" path="/exception"/>
    public static bool operator >(Money left, Money right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Returns whether <paramref name="left"/> is greater than or equal to <paramref name="right"/>.</summary>
    /// <inheritdoc cref="Compare" path="/exception"/>
    public static bool operator >=(Money left, Money right)
    {
        return left.CompareTo(right) >= 0;
    }

    /// <summary>
    /// Reads an amount and its currency.
    /// </summary>
    /// <param name="s">The text to read.</param>
    /// <param name="provider">The culture of the amount, or <see langword="null"/> for the current culture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not in a form that the remarks describe.</exception>
    /// <remarks>
    /// <para>
    /// The text is a currency code in either case, the symbol of that currency if you want one, and a number, such as
    /// <c>GBP 1234.50</c> or <c>GBP £1,234.50</c>. A number without a code is refused.
    /// </para>
    /// <para>
    /// The number can have an exponent, or thousands separators where the culture writes them. With the invariant
    /// culture, <c>EUR 1,250</c> is 1250 euros, and <c>EUR 12,50</c> is refused because it probably has a decimal
    /// comma. So is <c>EUR 0,125</c>, because a grouped number cannot start with a zero. <c>KWD 1,234</c> can mean
    /// either 1234 or 1.234, so give a culture that writes numbers in the same way.
    /// </para>
    /// <para>
    /// A minus sign goes before the number. <c>USD 5-</c> and <c>USD (5)</c> are refused, even with a culture that
    /// writes negative numbers so, because <c>EUR 5,-</c> is a usual way to write a whole price.
    /// </para>
    /// <para>
    /// The separators are those that the culture has for numbers, as they are in every format that
    /// <see cref="TryFormat"/> writes. A few cultures have others for currency. In <c>en-NL</c>, .NET writes 1250 euros
    /// as <c>€1,250</c>, but <c>EUR 1,250</c> is read as 1.25 euros.
    /// </para>
    /// </remarks>
    public static Money Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>
    /// Tries to read an amount and its currency.
    /// </summary>
    /// <param name="s">The text to read.</param>
    /// <param name="provider">The culture of the amount, or <see langword="null"/> for the current culture.</param>
    /// <param name="result">The value, or the default value if the text is not in the right form.</param>
    /// <returns>Whether the text is in the right form.</returns>
    /// <inheritdoc cref="Parse(string, IFormatProvider?)" path="/remarks"/>
    public static bool TryParse(string? s, IFormatProvider? provider, out Money result)
    {
        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>
    /// Reads an amount and its currency.
    /// </summary>
    /// <param name="s">The text to read.</param>
    /// <param name="provider">The culture of the amount, or <see langword="null"/> for the current culture.</param>
    /// <exception cref="FormatException"><paramref name="s"/> is not in a form that the remarks describe.</exception>
    /// <inheritdoc cref="Parse(string, IFormatProvider?)" path="/remarks"/>
    public static Money Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (TryParse(s, provider, out var money))
        {
            return money;
        }

        return ThrowHelper.ThrowFormatException<Money>(
            $"Could not parse {nameof(Money)}. The text needs a currency code, then a number with the separators of "
            + "the culture, such as 'EUR 1250.00'.");
    }

    /// <inheritdoc cref="TryParse(string?, IFormatProvider?, out Money)"/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Money result)
    {
        return TryParse(s, AmountNumberStyle, provider, out result);
    }

    internal static bool TryParse(ReadOnlySpan<char> s, NumberStyles amountStyle, IFormatProvider? provider, out Money result)
    {
        result = default;
        s = s.Trim();

        // One lookup validates the code and supplies its uppercase form and optional symbol.
        if (s.Length <= CurrencyCode.Length
            || !AsciiChar3.TryParse(s[..CurrencyCode.Length], provider, out var code)
            || Iso4217.Find(code) is not { } currency)
        {
            return false;
        }

        s = s[CurrencyCode.Length..].TrimStart();

        if (currency.Symbol is { } symbol && s.StartsWith(symbol, StringComparison.Ordinal))
        {
            s = s[symbol.Length..].TrimStart();
        }

        // Use the same separators for both checks, even if the provider can return different formats.
        var format = NumberFormatInfo.GetInstance(provider);
        if (!decimal.TryParse(s, amountStyle, format, out var amount)
            || ((amountStyle & NumberStyles.AllowThousands) != 0 && !HasUsualSeparators(s, format)))
        {
            return false;
        }

        result = new Money(amount, currency.Code);
        return true;
    }

    /// <summary>
    /// Returns whether the thousands separators in a number are where the culture writes them, because .NET ignores
    /// where they are.
    /// </summary>
    /// <param name="number">A number that .NET can parse with thousands separators.</param>
    /// <param name="format">The number format used to parse the amount.</param>
    private static bool HasUsualSeparators(ReadOnlySpan<char> number, NumberFormatInfo format)
    {
        // A custom sign can itself contain digits. As in decimal.TryParse, try the positive sign first.
        if (StartsWithSymbol(number, format.PositiveSign))
        {
            number = number[format.PositiveSign.Length..];
        }
        else if (StartsWithSymbol(number, format.NegativeSign))
        {
            number = number[format.NegativeSign.Length..];
        }

        // Decimal has already found a digit. Skip any remaining sign or space before it.
        while (!char.IsAsciiDigit(number[0]))
        {
            number = number[1..];
        }

        // The input is trimmed, but .NET also ignores spaces before trailing NULs.
        if (number[^1] == '\0')
        {
            number = number.TrimEnd('\0').TrimEnd();
        }

        var (digits, separators) = CountIntegerPart(number, format);

        if (separators == 0)
        {
            return true;
        }

        // The sizes of the groups from the right. The last size repeats, and zero means that the rest is one group.
        var sizes = format.IsReadOnly
            ? s_groupSizes.GetValue(format, static info => info.NumberGroupSizes)
            : format.NumberGroupSizes;
        var digitsAfter = 0L;

        for (var i = 0; i < separators; i++)
        {
            var size = GetSize(i);

            if (size == 0)
            {
                return false;
            }

            digitsAfter += size;
        }

        var digitsBefore = digits - digitsAfter;
        var mostBefore = GetSize(separators) is > 0 and var last ? last : digits;

        // A zero at the start is refused, because 0,125 is more likely to have a decimal comma.
        if (number[0] == '0' || digitsBefore < 1 || digitsBefore > mostBefore)
        {
            return false;
        }

        // There are as many separators as there should be, so check that each one has the right digits after it.
        while (separators > 0)
        {
            if (char.IsAsciiDigit(number[0]))
            {
                digits--;
                number = number[1..];
                continue;
            }

            if (digits != digitsAfter)
            {
                return false;
            }

            separators--;
            digitsAfter -= GetSize(separators);
            number = number[format.NumberGroupSeparator.Length..];
        }

        return true;

        int GetSize(int index)
        {
            return sizes.Length == 0 ? 0 : sizes[Math.Min(index, sizes.Length - 1)];
        }
    }

    /// <summary>
    /// Counts the digits and the thousands separators before the decimal separator, the exponent or the end.
    /// </summary>
    private static (int Digits, int Separators) CountIntegerPart(ReadOnlySpan<char> number, NumberFormatInfo format)
    {
        var digits = 0;
        var separators = 0;

        while (!number.IsEmpty)
        {
            if (char.IsAsciiDigit(number[0]))
            {
                digits++;
                number = number[1..];
            }

            // As in .NET, text that can be either separator is the decimal separator.
            else if (!StartsWithSymbol(number, format.NumberDecimalSeparator)
                && StartsWithSymbol(number, format.NumberGroupSeparator))
            {
                separators++;
                number = number[format.NumberGroupSeparator.Length..];
            }
            else
            {
                break;
            }
        }

        return (digits, separators);
    }

    /// <summary>
    /// Matches signs and separators as the decimal parser does. It treats ordinary, no-break and narrow no-break spaces as
    /// interchangeable, so the group sizes must be checked for all three.
    /// </summary>
    private static bool StartsWithSymbol(ReadOnlySpan<char> text, string symbol)
    {
        if (symbol.Length == 0 || text.Length < symbol.Length)
        {
            return false;
        }

        for (var i = 0; i < symbol.Length; i++)
        {
            if (text[i] != symbol[i] && !(IsSpace(text[i]) && IsSpace(symbol[i])))
            {
                return false;
            }
        }

        return true;

        static bool IsSpace(char c) => c is ' ' or '\u00A0' or '\u202F';
    }
}
