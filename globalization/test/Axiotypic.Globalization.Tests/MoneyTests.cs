// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Globalization.Tests;

public class MoneyTests
{
    [Fact]
    public void Money_initializes_zero_amount()
    {
        var m1 = new Money();
        Assert.Equal(decimal.Zero, m1.Amount);
    }

    [Theory]
    [MemberData(nameof(TestValues))]
    public void Money_initializes_amount(decimal amount, string currencyCode)
    {
        var m1 = new Money(amount, CurrencyCode.Parse(currencyCode, CultureInfo.InvariantCulture));
        Assert.Equal(CurrencyCode.Parse(currencyCode, CultureInfo.InvariantCulture), m1.CurrencyCode);
        Assert.Equal(amount, m1.Amount);
    }

    // Use TheoryData (decimal end-to-end) — [InlineData] would compile midpoint
    // literals like 1.005 as `double` and convert to `decimal` at test time, which
    // can drift off the exact midpoint and silently mask the rounding behavior
    // under test.
    public static TheoryData<decimal, byte, MidpointRounding, decimal> RoundingModeCases => new()
    {
        { 2.5m, 0, MidpointRounding.AwayFromZero, 3m },
        { 2.5m, 0, MidpointRounding.ToEven, 2m },
        { -2.5m, 0, MidpointRounding.AwayFromZero, -3m },
        { -2.5m, 0, MidpointRounding.ToEven, -2m },
        { 1.005m, 2, MidpointRounding.AwayFromZero, 1.01m },
        { 1.005m, 2, MidpointRounding.ToEven, 1.00m },
        { -1.005m, 2, MidpointRounding.AwayFromZero, -1.01m },
        { -1.005m, 2, MidpointRounding.ToEven, -1.00m },
    };

    [Theory]
    [MemberData(nameof(RoundingModeCases))]
    public void Money_NoCurrency_HonorsRoundingMode(decimal amount, byte decimals, MidpointRounding mode, decimal expected)
    {
        var m = new Money(amount, decimals, mode);
        Assert.Equal(expected, m.Amount);
        Assert.Equal(CurrencyCode.NoCurrency, m.CurrencyCode);
    }

    [Theory]
    [MemberData(nameof(RoundingModeCases))]
    public void Money_WithCurrency_HonorsRoundingMode(decimal amount, byte decimals, MidpointRounding mode, decimal expected)
    {
        var m = new Money(amount, CurrencyCode.UsDollar, decimals, mode);
        Assert.Equal(expected, m.Amount);
        Assert.Equal(CurrencyCode.UsDollar, m.CurrencyCode);
    }

    public static TheoryData<decimal, byte, decimal> MidpointCases => new()
    {
        { 2.5m, 0, 3m },
        { -2.5m, 0, -3m },
        { 3.5m, 0, 4m },
        { 1.005m, 2, 1.01m },
        { -1.005m, 2, -1.01m },
        { 1.0049m, 2, 1.00m },
        { 0.00005m, 4, 0.0001m },
    };

    [Theory]
    [MemberData(nameof(MidpointCases))]
    public void Rounding_WithNoMode_TakesMidpointsAwayFromZero(decimal amount, byte decimals, decimal expected)
    {
        var money = Money.UsDollar(amount);

        Assert.Equal(new Money(expected), new Money(amount, decimals));
        Assert.Equal(Money.UsDollar(expected), new Money(amount, CurrencyCode.UsDollar, decimals));
        Assert.Equal(Money.UsDollar(expected), Money.Round(money, decimals));
        Assert.Equal(
            "USD " + expected.ToString($"F{decimals}", CultureInfo.InvariantCulture),
            money.ToString($"F{decimals}", CultureInfo.InvariantCulture));
    }

    [Theory]
    [MemberData(nameof(RoundingModeCases))]
    public void Round_WithAMode_UsesIt(decimal amount, byte decimals, MidpointRounding mode, decimal expected)
    {
        Assert.Equal(Money.UsDollar(expected), Money.Round(Money.UsDollar(amount), decimals, mode));
    }

    // Sum reads arrays and lists directly and enumerates the rest, so each case runs through all three.
    private static IEnumerable<Money>[] AsEachKindOfCollection(params Money[] values)
    {
        return [values, values.ToList(), values.Select(value => value)];
    }

    [Fact]
    public void Sum_AddsTheAmounts()
    {
        foreach (var values in AsEachKindOfCollection(Money.UsDollar(10.25m), Money.UsDollar(-20m), Money.UsDollar(30.5m)))
        {
            Assert.Equal(Money.UsDollar(20.75m), Money.Sum(values));
        }
    }

    [Fact]
    public void Sum_OfNoValues_IsZeroWithNoCurrency()
    {
        foreach (var values in AsEachKindOfCollection())
        {
            Assert.Equal(Money.Zero, Money.Sum(values));
        }
    }

    [Fact]
    public void Sum_OfDifferentCurrencies_Throws()
    {
        foreach (var values in AsEachKindOfCollection(Money.UsDollar(10m), Money.UsDollar(5m), Money.BritishPound(20m)))
        {
            _ = Assert.Throws<CurrencyMismatchException>(() => Money.Sum(values));
        }
    }

    [Fact]
    public void Sum_OfAListThatEnumeratesOtherValues_AddsThoseValues()
    {
        IEnumerable<Money> values = new ListOfPositives { Money.UsDollar(1m), Money.UsDollar(-3m) };

        Assert.Equal(Money.UsDollar(1m), Money.Sum(values));
        Assert.Equal(Money.UsDollar(1m), values.Sum(value => value));
    }

    private sealed class ListOfPositives : List<Money>, IEnumerable<Money>
    {
        IEnumerator<Money> IEnumerable<Money>.GetEnumerator()
        {
            return FindAll(value => value.Amount > 0).GetEnumerator();
        }
    }

    [Fact]
    public void Sum_OfNull_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>("values", () => Money.Sum(null!));
        _ = Assert.Throws<ArgumentNullException>("source", () => ((IEnumerable<int>)null!).Sum(value => new Money(value)));
        _ = Assert.Throws<ArgumentNullException>("selector", () => Enumerable.Range(1, 1).Sum((Func<int, Money>)null!));
    }

    [Fact]
    public void Sum_WithSelector_AddsTheSelectedAmounts()
    {
        int[] pounds = [10, 20, 30];

        Assert.Equal(Money.BritishPound(60m), pounds.Sum(value => Money.BritishPound(value)));
        Assert.Equal(Money.Zero, Array.Empty<int>().Sum(value => Money.BritishPound(value)));
        _ = Assert.Throws<CurrencyMismatchException>(
            () => pounds.Sum(value => value == 30 ? Money.Euro(value) : Money.BritishPound(value)));
    }

    [Fact]
    public void RoundToCurrencyPrecision_TwoDecimalCurrency_RoundsToTwoDecimals()
    {
        // USD has 2 decimal digits; default mode is AwayFromZero.
        var m = new Money(1.005m, CurrencyCode.UsDollar);
        var rounded = m.RoundToCurrencyPrecision();
        Assert.Equal(1.01m, rounded.Amount);
        Assert.Equal(CurrencyCode.UsDollar, rounded.CurrencyCode);
    }

    [Fact]
    public void RoundToCurrencyPrecision_HonorsRoundingMode()
    {
        var m = new Money(1.005m, CurrencyCode.UsDollar);
        Assert.Equal(1.00m, m.RoundToCurrencyPrecision(MidpointRounding.ToEven).Amount);
        Assert.Equal(1.01m, m.RoundToCurrencyPrecision(MidpointRounding.AwayFromZero).Amount);
    }

    [Fact]
    public void RoundToCurrencyPrecision_FourDecimalCurrency_KeepsFourDecimals()
    {
        // CLF (Unidad de Fomento) has 4 decimal digits.
        var clf = CurrencyCode.Parse("CLF", CultureInfo.InvariantCulture);
        var m = new Money(1.00005m, clf);
        var rounded = m.RoundToCurrencyPrecision();
        Assert.Equal(1.0001m, rounded.Amount);
    }

    [Fact]
    public void RoundToCurrencyPrecision_ZeroDecimalCurrency_RoundsToInteger()
    {
        // JPY has 0 decimal digits.
        var jpy = CurrencyCode.Parse("JPY", CultureInfo.InvariantCulture);
        var m = new Money(1.5m, jpy);
        var rounded = m.RoundToCurrencyPrecision();
        Assert.Equal(2m, rounded.Amount);
        Assert.Equal(jpy, rounded.CurrencyCode);
    }

    [Fact]
    public void RoundToCurrencyPrecision_NoCurrency_NoOp()
    {
        // CurrencyCode.NoCurrency ("XXX") has no CurrencyInfo registered;
        // RoundToCurrencyPrecision returns the value unchanged.
        var m = new Money(1.234567m, CurrencyCode.NoCurrency);
        var rounded = m.RoundToCurrencyPrecision();
        Assert.Equal(m.Amount, rounded.Amount);
        Assert.Equal(m.CurrencyCode, rounded.CurrencyCode);
    }

    [Fact]
    public void RoundToCurrencyPrecision_DefaultMoney_NoOp()
    {
        // default(CurrencyCode) has no CurrencyInfo; ensure we don't throw.
        var rounded = default(Money).RoundToCurrencyPrecision();
        Assert.Equal(default, rounded);
    }

    [Fact]
    public void IsDefault_TrueForDefaultMoney()
    {
        Assert.True(default(Money).IsDefault);
        Assert.True(new Money().IsDefault);
    }

    [Fact]
    public void IsDefault_FalseForMoneyZero()
    {
        // Zero has CurrencyCode.NoCurrency ("XXX"), not default(CurrencyCode).
        Assert.False(Money.Zero.IsDefault);
    }

    [Fact]
    public void IsDefault_FalseForAnyInitializedMoney()
    {
        Assert.False(new Money(0m, CurrencyCode.UsDollar).IsDefault);
        Assert.False(new Money(100m, CurrencyCode.NoCurrency).IsDefault);
    }

    [Fact]
    public void DefaultMoney_NotEqualToZero()
    {
        // Locks in the trap: default(Money) is a distinct value from Money.Zero
        // because default(CurrencyCode) (NUL bytes) != CurrencyCode.NoCurrency ("XXX").
        Assert.NotEqual(default(Money), Money.Zero);
    }

    [Fact]
    public void TryParse_FailureSentinel_IsDefaultMoney()
    {
        // TryParse returns `default` on failure; documenting via test that callers
        // can identify the failure sentinel via IsDefault.
        var ok = Money.TryParse("not a money value", null, out var result);

        Assert.False(ok);
        Assert.True(result.IsDefault);
    }

    [Fact]
    public void TryCompare_MatchingCurrencies_ReturnsTrueAndSign()
    {
        var ten = new Money(10m, CurrencyCode.UsDollar);
        var twenty = new Money(20m, CurrencyCode.UsDollar);

        Assert.True(Money.TryCompare(ten, twenty, out var lessResult));
        Assert.True(lessResult < 0);

        Assert.True(Money.TryCompare(twenty, ten, out var greaterResult));
        Assert.True(greaterResult > 0);

        Assert.True(Money.TryCompare(ten, ten, out var equalResult));
        Assert.Equal(0, equalResult);
    }

    [Fact]
    public void TryCompare_MismatchedCurrencies_ReturnsFalseAndZero_NoThrow()
    {
        var gbp = new Money(10m, CurrencyCode.BritishPound);
        var usd = new Money(10m, CurrencyCode.UsDollar);

        var ok = Money.TryCompare(gbp, usd, out var result);

        Assert.False(ok);
        Assert.Equal(0, result);
    }

    [Fact]
    public void Compare_MismatchedCurrencies_Throws()
    {
        var gbp = new Money(10m, CurrencyCode.BritishPound);
        var usd = new Money(10m, CurrencyCode.UsDollar);

        _ = Assert.Throws<CurrencyMismatchException>(() => Money.Compare(gbp, usd));
    }

    [Fact]
    public void LessThanOperator_MismatchedCurrencies_Throws()
    {
        var gbp = new Money(10m, CurrencyCode.BritishPound);
        var usd = new Money(10m, CurrencyCode.UsDollar);

        _ = Assert.Throws<CurrencyMismatchException>(() => _ = gbp < usd);
    }

    // Decimal end to end, as RoundingModeCases: .NET 11 converts an [InlineData] double such as
    // 123.45 to the decimal nearest it, 123.45000000000000284…, rather than back to 123.45.
    public static TheoryData<byte, long, decimal> SubUnitCases => new()
    {
        { 0, 100L, 100m },                    // 0 decimal places: 100 sub-units = 100 whole units
        { 2, 12345L, 123.45m },               // 2 decimal places: 12345 sub-units = 123.45
        { 4, 100005L, 10.0005m },             // 4 decimal places: 100005 sub-units = 10.0005
        { 28, long.MinValue, -0.0000000009223372036854775808m }, // the most that a decimal can hold
    };

    [Theory]
    [MemberData(nameof(SubUnitCases))]
    public void Money_FromSubUnits_ProducesExpectedAmount(byte decimals, long units, decimal expected)
    {
        var m = new Money(units, decimals, CurrencyCode.UsDollar);
        Assert.Equal(expected, m.Amount);
        Assert.Equal(CurrencyCode.UsDollar, m.CurrencyCode);
    }

    [Fact]
    public void Money_FromSubUnits_KeepsTheDecimalPlaces()
    {
        Assert.Equal("USD 12.50", new Money(1250L, 2, CurrencyCode.UsDollar).ToString("G", CultureInfo.InvariantCulture));
        Assert.Equal("USD 0.00", new Money(0L, 2, CurrencyCode.UsDollar).ToString("G", CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(29)]
    [InlineData(byte.MaxValue)]
    public void Money_FromSubUnits_MoreDecimalsThanADecimalHolds_Throws(byte decimals)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => new Money(100L, decimals, CurrencyCode.UsDollar));
    }

    [Fact]
    public void Arithmetic_KeepsTheCurrency()
    {
        var money = Money.UsDollar(143.45m);

        Assert.Equal(Money.UsDollar(792.02m), Money.Add(money, Money.UsDollar(648.57m)));
        Assert.Equal(Money.UsDollar(143.95m), money + 0.5m);
        Assert.Equal(Money.UsDollar(-505.12m), Money.Subtract(money, Money.UsDollar(648.57m)));
        Assert.Equal(Money.UsDollar(142.95m), money - 0.5m);
        Assert.Equal(Money.UsDollar(286.90m), money * 2m);
        Assert.Equal(Money.UsDollar(71.725m), money / 2m);
    }

    [Fact]
    public void Arithmetic_WithDifferentCurrencies_Throws()
    {
        _ = Assert.Throws<CurrencyMismatchException>(() => Money.Add(Money.UsDollar(1m), Money.Euro(1m)));
        _ = Assert.Throws<CurrencyMismatchException>(() => Money.Subtract(Money.UsDollar(1m), Money.Euro(1m)));
    }

    [Fact]
    public void CompareTo_OrdersByAmount()
    {
        IComparable ten = Money.UsDollar(10m);

        Assert.True(ten.CompareTo(Money.UsDollar(9m)) > 0);
        Assert.True(ten.CompareTo(Money.UsDollar(11m)) < 0);
        Assert.Equal(0, ten.CompareTo(Money.UsDollar(10.00m)));
        Assert.True(ten.CompareTo(null) > 0);
        _ = Assert.Throws<CurrencyMismatchException>(() => ten.CompareTo(Money.Euro(10m)));
        _ = Assert.Throws<ArgumentException>("obj", () => ten.CompareTo(10m));
    }

    [Fact]
    public void ToString_WithNullFormat_ShouldUseFallbackFormat()
    {
        // Arrange
        var money = new Money(1863.50m, CurrencyCode.UsDollar);

        // Act
        var result = money.ToString(null, null);
        var expected = money.ToString("C", null);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(1863.5026, "G2", "AUD 1.9E+03")]
    [InlineData(1863.5026, "G4", "AUD 1864")]
    [InlineData(1863.5026, "C2", "AUD $1,863.50")]
    [InlineData(-1863.5026, "C2", "AUD $-1,863.50")]
    [InlineData(1863.5026, "C4", "AUD $1,863.5026")]
    [InlineData(-1863.5026, "C4", "AUD $-1,863.5026")]
    [InlineData(1863.5026, "N2", "AUD 1,863.50")]
    [InlineData(1863.5026, "N4", "AUD 1,863.5026")]
    [InlineData(-1863.5026, "N4", "AUD -1,863.5026")]
    [InlineData(1863.5026, "F4", "AUD 1863.5026")]
    public void ToString_WithFormat_ShouldUseFormat(decimal value, string? format, string expected)
    {
        var m1 = new Money(value, CurrencyCode.AustralianDollar);
        Assert.Equal(expected, m1.ToString(format, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("GBP", 1863.5026, 'C', "GBP £1,863.50")] // GBP is 2 decimal places
    [InlineData("CLF", 1863.5026, 'C', "CLF 1,863.5026")] // CLF is 4 decimal places
    [InlineData("GBP", 1863.5026, 'N', "GBP 1,863.50")] // GBP is 2 decimal places
    [InlineData("CLF", 1863.5026, 'N', "CLF 1,863.5026")] // CLF is 4 decimal places
    [InlineData("GBP", 1863.5026, 'F', "GBP 1863.50")] // GBP is 2 decimal places
    [InlineData("CLF", 1863.5026, 'F', "CLF 1863.5026")] // CLF is 4 decimal places
    public void TryFormat_WithUnspecifiedPrecision_ShouldUseCurrencyInfoPrecision(
        string code,
        decimal amount,
        char format,
        string expected)
    {
        // Arrange
        var currencyCode = CurrencyCode.Parse(code, CultureInfo.InvariantCulture);
        var money = new Money(amount, currencyCode);
        Span<char> buffer = stackalloc char[32];

        // Act
        var result = money.TryFormat(buffer, out var charsWritten, [format], CultureInfo.InvariantCulture);

        // Assert
        Assert.True(result);
        Assert.Equal(expected, buffer[..charsWritten]);
    }

    [Fact]
    public void TryFormat_WithGeneralFormatStringWithNoPrecision_ShouldFormatRoundtrippable()
    {
        // Arrange
        const decimal value = 123456789123456789.123456789m;
        var initialMoney = new Money(value, CurrencyCode.UsDollar);
        Span<char> buffer = stackalloc char[32];

        // Act
        var result = initialMoney.TryFormat(buffer, out var charsWritten, "G", CultureInfo.InvariantCulture);
        Assert.True(result);
        var result2 = Money.TryParse(buffer[..charsWritten], CultureInfo.InvariantCulture, out var parsedMoney);
        Assert.True(result2);

        // Assert
        Assert.Equal(initialMoney, parsedMoney);
    }

    [Fact]
    public void TryFormat_WithFormatStringLength3_ShouldFormat()
    {
        // Arrange
        const string format = "N99";
        var money = new Money(123.45m, CurrencyCode.UsDollar);
        Span<char> buffer = stackalloc char[128];

        // Act
        var result = money.TryFormat(buffer, out var charsWritten, format, CultureInfo.InvariantCulture);

        // Assert
        Assert.True(result);
        // "XXX 123.0{99}"
        Assert.Equal(3 + 1 + 3 + 1 + 99, charsWritten);
    }

    [Theory]
    [InlineData("P")]
    [InlineData("R")]
    [InlineData("X")]
    [InlineData("D")]
    [InlineData("B")]
    [InlineData("E")]
    [InlineData("P2")]
    [InlineData("R2")]
    [InlineData("X2")]
    [InlineData("D2")]
    [InlineData("B2")]
    [InlineData("E2")]
    public void ToString_WithInvalidFormat_ShouldThrowFormatException(string format)
    {
        // Arrange
        var m1 = new Money(1863.5026m, CurrencyCode.AustralianDollar);

        // Act
        void Act() => _ = m1.ToString(format, CultureInfo.InvariantCulture);

        // Assert
        _ = Assert.Throws<FormatException>(Act);
    }

    [Fact]
    public void TryFormat_WithBufferTooSmall_ShouldReturnFalse()
    {
        Span<char> buffer = stackalloc char[1];
        var m1 = new Money(1863.5026m, CurrencyCode.AustralianDollar);
        Assert.False(m1.TryFormat(buffer, out _, null, null));
    }

    [Theory]
    [MemberData(nameof(ParseValues))]
    public void Parse(string value, decimal amount, string currencyCode)
    {
        var m1 = Money.Parse(value, CultureInfo.InvariantCulture);
        Assert.Equal(amount, m1.Amount);
        Assert.Equal(CurrencyCode.Parse(currencyCode, CultureInfo.InvariantCulture), m1.CurrencyCode);
    }

    [Theory]
    [MemberData(nameof(ParseValues))]
    public void TryParse(string value, decimal amount, string currencyCode)
    {
        Assert.True(Money.TryParse(value, CultureInfo.InvariantCulture, out var money));
        Assert.Equal(amount, money.Amount);
        Assert.Equal(CurrencyCode.Parse(currencyCode, CultureInfo.InvariantCulture), money.CurrencyCode);

        var text = money.ToString("G", CultureInfo.InvariantCulture);
        Assert.True(Money.TryParse(text, CultureInfo.InvariantCulture, out var parsed));
        Assert.Equal(money, parsed);
    }

    [Fact]
    public void Parse_WithNoProvider_UsesTheCurrentCulture()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

        try
        {
            Assert.Equal(Money.Euro(1234.5m), Money.Parse("EUR 1.234,50", null));
            Assert.True(Money.TryParse("EUR 1.234,50", null, out var money));
            Assert.Equal(Money.Euro(1234.5m), money);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Fact]
    public void Parse_IgnoresWhereTheThousandsSeparatorsAre()
    {
        Assert.Equal(Money.Euro(1250m), Money.Parse("EUR 12,50", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void TryParse_WithLowercaseCurrencyCode_ShouldReturnTrue()
    {
        var result = Money.TryParse("gbp 12.56", CultureInfo.InvariantCulture, out var money);

        Assert.True(result);
        Assert.Equal(12.56m, money.Amount);
        Assert.Equal(CurrencyCode.BritishPound, money.CurrencyCode);
    }

    [Fact]
    public void TryParse_WithCurrencySymbolAfterCode_ShouldReturnTrue()
    {
        var value = new Money(12.56m, CurrencyCode.BritishPound);
        var formatted = value.ToString("C", CultureInfo.InvariantCulture);

        var result = Money.TryParse(formatted, CultureInfo.InvariantCulture, out var parsed);

        Assert.True(result);
        Assert.Equal(value, parsed);
    }

    [Theory]
    [InlineData("1e3", 1000)]
    [InlineData("1E3", 1000)]
    public void TryParse_WithNoCurrencyExponent_ShouldReturnTrue(string value, decimal expected)
    {
        var result = Money.TryParse(value, CultureInfo.InvariantCulture, out var money);

        Assert.True(result);
        Assert.Equal(expected, money.Amount);
        Assert.Equal(CurrencyCode.NoCurrency, money.CurrencyCode);
    }

    [Fact]
    public void TryParse_WithNullValue_ShouldReturnFalse()
    {
        var result = Money.TryParse(null, null, out var money);
        Assert.False(result);
        Assert.Equal(default, money);
    }

    [Fact]
    public void TryParse_WithEmptyValue_ShouldReturnFalse()
    {
        var result = Money.TryParse(string.Empty, null, out var money);
        Assert.False(result);
        Assert.Equal(default, money);
    }

    [Fact]
    public void TryParse_WithInvalidValue_ShouldReturnFalse()
    {
        var result = Money.TryParse("ab 123", null, out var money);
        Assert.False(result);
        Assert.Equal(default, money);
    }

    [Theory]
    [InlineData("-GBP 10.00")]
    [InlineData("123USD 45.67")]
    public void TryParse_WithLeadingNonLetterBeforeCurrencyCode_ShouldReturnFalse(string value)
    {
        var result = Money.TryParse(value, CultureInfo.InvariantCulture, out var money);
        Assert.False(result);
        Assert.Equal(default, money);
    }

    [Fact]
    public void ToString_WithLargePrecisionFormat_ShouldNotThrow()
    {
        var money = new Money(123.45m, CurrencyCode.UsDollar);
        var formatted = money.ToString("N99", CultureInfo.InvariantCulture);
        Assert.Equal(3 + 1 + 3 + 1 + 99, formatted.Length);
    }

    [Theory]
    [InlineData("0", 5, "GBP 5")]
    [InlineData("#", 5, "GBP 5")]
    [InlineData("0", 0, "GBP 0")]
    [InlineData("#", 0, "GBP ")]
    public void ToString_WithSingleCharCustomNumericFormat_DoesNotAppendCurrencyPrecision(
        string format,
        decimal amount,
        string expected)
    {
        var money = new Money(amount, CurrencyCode.BritishPound);
        Assert.Equal(expected, money.ToString(format, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("C#,##0.00")]
    [InlineData("C2x")]
    [InlineData("Rs 0.00")]
    [InlineData("P0.0")]
    [InlineData("N999999999#")] // the largest precision
    [InlineData("N0000000000001#")]
    [InlineData("0.00;(0.00);zero")]
    [InlineData("#,##0.00 'a literal much longer than any standard format'")]
    public void ToString_WithCustomFormat_FormatsTheAmountAsDecimalDoes(string format)
    {
        foreach (var amount in new[] { 1234.5m, -1234.5m, 0m })
        {
            Assert.Equal(
                $"GBP {amount.ToString(format, CultureInfo.InvariantCulture)}",
                Money.BritishPound(amount).ToString(format, CultureInfo.InvariantCulture));
        }
    }

    [Theory]
    [InlineData("C300", "GBP £", "N300")]
    [InlineData("N300", "GBP ", "N300")]
    [InlineData("F5000", "GBP ", "F5000")]
    [InlineData("n002", "GBP ", "N2")]
    [InlineData("N3\0x", "GBP ", "N3")] // .NET reads no further than a NUL
    [InlineData("C\0", "GBP £", "N2")]
    public void ToString_WithPrecision_HasThatManyDecimals(string format, string prefix, string amountFormat)
    {
        const decimal amount = -1234.5m;

        Assert.Equal(
            prefix + amount.ToString(amountFormat, CultureInfo.InvariantCulture),
            Money.BritishPound(amount).ToString(format, CultureInfo.InvariantCulture));
        Assert.Equal(
            amount.ToString(amountFormat, CultureInfo.InvariantCulture),
            new Money(amount, default(CurrencyCode)).ToString(format, CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("P")]
    [InlineData("P\0")]
    [InlineData("e3")]
    [InlineData("Q2")]
    [InlineData("N1000000000")]
    [InlineData("G1000000000")]
    [InlineData("C99999999999999999999")]
    [InlineData("N1000000000#")] // .NET checks the precision before it finds that the format is custom
    [InlineData("Q1000000000 x")]
    public void TryFormat_WithUnsupportedFormat_ThrowsForAnyBufferAndValue(string format)
    {
        foreach (var money in new[] { Money.BritishPound(1m), Money.Zero, default })
        {
            _ = Assert.Throws<FormatException>(() => money.TryFormat([], out _, format, CultureInfo.InvariantCulture));
            _ = Assert.Throws<FormatException>(() => money.TryFormat(new char[128], out _, format, CultureInfo.InvariantCulture));
            _ = Assert.Throws<FormatException>(() => money.ToString(format, CultureInfo.InvariantCulture));
        }
    }

    [Theory]
    [InlineData("C", 1234.5)]
    [InlineData("N", 1234.5)]
    [InlineData("G", 1234.5)]
    [InlineData("0.0", 1234.5)]
    [InlineData("#", 0)]
    public void TryFormat_ReturnsFalseUntilTheBufferIsLongEnough(string format, decimal amount)
    {
        var money = Money.BritishPound(amount);
        var expected = money.ToString(format, CultureInfo.InvariantCulture);

        for (var length = 0; length < expected.Length; length++)
        {
            Assert.False(money.TryFormat(new char[length], out var none, format, CultureInfo.InvariantCulture));
            Assert.Equal(0, none);
        }

        var buffer = new char[expected.Length];
        Assert.True(money.TryFormat(buffer, out var written, format, CultureInfo.InvariantCulture));
        Assert.Equal(expected, buffer.AsSpan(0, written));
    }

    [Fact]
    public void MaxLengthAsString_HoldsEveryStandardFormatInEveryCulture()
    {
        // CLF has the most decimal digits, and GBP has a symbol.
        CurrencyCode[] currencies = [CurrencyCode.ParseInvariant("CLF"), CurrencyCode.BritishPound];
        decimal[] amounts = [decimal.MinValue, -0.0000000000000000000000000001m];
        var buffer = new char[Money.MaxLengthAsString];

        foreach (var culture in CultureInfo.GetCultures(CultureTypes.AllCultures))
        {
            foreach (var currency in currencies)
            {
                foreach (var amount in amounts)
                {
                    foreach (var format in new[] { "C", "N", "F", "G" })
                    {
                        Assert.True(
                            new Money(amount, currency).TryFormat(buffer, out _, format, culture),
                            $"{currency} {amount} in {format} for '{culture.Name}'");
                    }
                }
            }
        }
    }

    public static TheoryData<decimal, string> TestValues => new()
    {
        { decimal.Zero, CurrencyCode.BritishPound.ToString() },
        { decimal.Zero, CurrencyCode.UsDollar.ToString() },
        { decimal.MinValue, CurrencyCode.BritishPound.ToString() },
        { decimal.MinValue, CurrencyCode.UsDollar.ToString() },
        { decimal.MaxValue, CurrencyCode.BritishPound.ToString() },
        { decimal.MaxValue, CurrencyCode.UsDollar.ToString() },
        { decimal.MinValue, CurrencyCode.UsDollar.ToString() },
        { 1648.23m, CurrencyCode.BritishPound.ToString() },
        { 1m, CurrencyCode.UsDollar.ToString() }
    };

    public static TheoryData<string, decimal, string> ParseValues => new()
    {
        { "GBP 12.56", 12.56m, CurrencyCode.BritishPound.ToString() },
        { "GBP 0.00", 0m, CurrencyCode.BritishPound.ToString() },
        { "GBP 0", 0m, CurrencyCode.BritishPound.ToString() },
        { "0", 0m, CurrencyCode.NoCurrency.ToString() },
        { "0.01234567", 0.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "50000.01234567", 50000.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "50,000.01234567", 50000.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "USD 156789", 156789m, CurrencyCode.UsDollar.ToString() },
        { "    USD 156789    ", 156789m, CurrencyCode.UsDollar.ToString() },
        { "USD 156,789", 156789m, CurrencyCode.UsDollar.ToString() },
        { "    USD 156,789    ", 156789m, CurrencyCode.UsDollar.ToString() },
        { "EUR         .01", 0.01m, CurrencyCode.Euro.ToString() },
        { "  AUD     1,100  ", 1100m, CurrencyCode.AustralianDollar.ToString() },
        { "  NZD     9,506,100.23  ", 9506100.23m, CurrencyCode.NewZealandDollar.ToString() },
        { "GBP -12.56", -12.56m, CurrencyCode.BritishPound.ToString() },
        { "-0.01234567", -0.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "-50000.01234567", -50000.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "-50,000.01234567", -50000.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "USD -156789", -156789m, CurrencyCode.UsDollar.ToString() },
        { "    USD -156789    ", -156789m, CurrencyCode.UsDollar.ToString() },
        { "USD -156,789", -156789m, CurrencyCode.UsDollar.ToString() },
        { "    USD -156,789    ", -156789m, CurrencyCode.UsDollar.ToString() },
        { "EUR         -.01", -0.01m, CurrencyCode.Euro.ToString() },
        { "  AUD     -1,100  ", -1100m, CurrencyCode.AustralianDollar.ToString() },
        { "  NZD     -9,506,100.23  ", -9506100.23m, CurrencyCode.NewZealandDollar.ToString() },
        { string.Create(CultureInfo.InvariantCulture, $"  NZD     {decimal.MinValue}  "), decimal.MinValue, CurrencyCode.NewZealandDollar.ToString() },
        { string.Create(CultureInfo.InvariantCulture, $"  NZD     {decimal.MaxValue}  "), decimal.MaxValue, CurrencyCode.NewZealandDollar.ToString() }
    };
}
