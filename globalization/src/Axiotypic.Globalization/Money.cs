// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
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
/// <see cref="Zero"/> has the ISO 4217 code for no currency, XXX. The default value has no code at all, so the two are
/// not equal, and <see cref="IsDefault"/> tells them apart. The default value formats as empty text, which cannot be
/// parsed, but the JSON converters write it and read it back.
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
    /// Zero with no currency, whose code is <see cref="CurrencyCode.NoCurrency"/>. This is not the default value.
    /// </summary>
    public static readonly Money Zero = new(decimal.Zero, CurrencyCode.NoCurrency);

    private const NumberStyles AmountNumberStyle =
        NumberStyles.AllowDecimalPoint |
        NumberStyles.AllowLeadingSign |
        NumberStyles.AllowExponent |
        NumberStyles.AllowThousands |
        NumberStyles.AllowLeadingWhite |
        NumberStyles.AllowTrailingWhite;

    /// <summary>Initializes an amount with no currency.</summary>
    public Money(decimal amount) : this(amount, CurrencyCode.NoCurrency)
    {
    }

    /// <summary>
    /// Initializes an amount with no currency, rounded to a number of decimal places, with midpoints away from zero.
    /// </summary>
    public Money(decimal amount, byte decimals) : this(amount, CurrencyCode.NoCurrency, decimals)
    {
    }

    /// <summary>Initializes an amount with no currency, rounded to a number of decimal places.</summary>
    public Money(decimal amount, byte decimals, MidpointRounding mode) : this(amount, CurrencyCode.NoCurrency, decimals, mode)
    {
    }

    /// <summary>Initializes an amount in a currency.</summary>
    /// <remarks>The parameters have the names of the properties, so that EF Core can use this constructor.</remarks>
    public Money(decimal amount, CurrencyCode currencyCode)
    {
        Amount = amount;
        CurrencyCode = currencyCode;
    }

    /// <summary>
    /// Initializes an amount in a currency, rounded to a number of decimal places, with midpoints away from zero.
    /// </summary>
    public Money(decimal amount, CurrencyCode currencyCode, byte decimals)
        : this(amount, currencyCode, decimals, MidpointRounding.AwayFromZero)
    {
    }

    /// <summary>Initializes an amount in a currency, rounded to a number of decimal places.</summary>
    public Money(decimal amount, CurrencyCode currencyCode, byte decimals, MidpointRounding mode)
    {
        Amount = Math.Round(amount, decimals, mode);
        CurrencyCode = currencyCode;
    }

    /// <summary>Initializes an amount from a number of minor units, such as cents.</summary>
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
    public bool IsDefault => Amount == decimal.Zero && CurrencyCode == default;

    /// <summary>Adds two amounts in the same currency.</summary>
    /// <exception cref="CurrencyMismatchException">The currencies are different.</exception>
    public static Money Add(in Money left, in Money right)
    {
        EnsureCurrenciesMatch(left.CurrencyCode, right.CurrencyCode);
        return new Money(decimal.Add(left.Amount, right.Amount), left.CurrencyCode);
    }

    /// <summary>Adds a number to an amount and keeps its currency.</summary>
    public static Money Add(in Money money, decimal amount)
    {
        return new(decimal.Add(money.Amount, amount), money.CurrencyCode);
    }

    /// <inheritdoc cref="Add(in Money, decimal)"/>
    public static Money operator +(Money money, decimal amount)
    {
        return Add(money, amount);
    }

    /// <summary>Divides an amount by a number and keeps its currency.</summary>
    /// <exception cref="DivideByZeroException"><paramref name="divisor"/> is zero.</exception>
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
    public static Money Subtract(in Money left, in Money right)
    {
        EnsureCurrenciesMatch(left.CurrencyCode, right.CurrencyCode);
        return Subtract(in left, right.Amount);
    }

    /// <summary>Subtracts a number from an amount and keeps its currency.</summary>
    public static Money Subtract(in Money money, decimal amount)
    {
        return new(decimal.Subtract(money.Amount, amount), money.CurrencyCode);
    }

    /// <inheritdoc cref="Subtract(in Money, decimal)"/>
    public static Money operator -(Money money, decimal amount)
    {
        return Subtract(money, amount);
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
    /// <exception cref="ArgumentException"><paramref name="obj"/> is not a <see cref="Money"/>.</exception>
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
    public static Money Round(in Money value, byte decimals, MidpointRounding mode)
    {
        return new(value.Amount, value.CurrencyCode, decimals, mode);
    }

    /// <summary>
    /// Rounds an amount to a number of decimal places, with midpoints away from zero.
    /// </summary>
    public static Money Round(in Money value, byte decimals)
    {
        return new(value.Amount, value.CurrencyCode, decimals);
    }

    /// <summary>
    /// Rounds the amount to the decimal digits of its currency, with midpoints away from zero.
    /// </summary>
    /// <returns>The rounded value, or this value if ISO 4217 gives the currency no minor unit.</returns>
    public Money RoundToCurrencyPrecision()
    {
        return RoundToCurrencyPrecision(MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Rounds the amount to the decimal digits of its currency.
    /// </summary>
    /// <param name="mode">How to round a midpoint.</param>
    /// <returns>The rounded value, or this value if ISO 4217 gives the currency no minor unit.</returns>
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

    /// <summary>Adds <see cref="Money"/> values. All of them must have the same currency.</summary>
    /// <param name="values">The values to add.</param>
    /// <returns>The total, or <see cref="Zero"/> if there are no values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="CurrencyMismatchException">The values have different currencies.</exception>
    public static Money Sum(IEnumerable<Money> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        // An enumerator can take three times as long, once a process has added up more than one type of collection.
        // A type that derives from List<Money> can enumerate other values than it stores.
        return values switch
        {
            Money[] array => Sum(array.AsSpan()),
            List<Money> list when list.GetType() == typeof(List<Money>) => Sum(CollectionsMarshal.AsSpan(list)),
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
            throw new FormatException($"The format '{format}' is not supported.");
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
    /// <c>GBP 1234.50</c> or <c>GBP £1,234.50</c>. A number without a code has the currency
    /// <see cref="CurrencyCode.NoCurrency"/>.
    /// </para>
    /// <para>
    /// The number can have an exponent and thousands separators. .NET ignores where the separators are, so with the
    /// invariant culture <c>EUR 12,50</c> is 1250 euros.
    /// </para>
    /// </remarks>
    public static Money Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>
    /// Reads an amount and its currency, if the text has them.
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

        return ThrowHelper.ThrowFormatException<Money>($"Could not parse {nameof(Money)}");
    }

    /// <inheritdoc cref="TryParse(string?, IFormatProvider?, out Money)"/>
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
