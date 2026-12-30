// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Text.Json;
using Axiotypic.Globalization.Text.Json;
using Axiotypic.Testing;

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

    // Keep midpoints such as 1.005 exact. InlineData would pass them through double.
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

    [Fact]
    public void Money_WithoutACurrency_MustBeZero()
    {
        Assert.Equal(default, new Money(0m, default));
        _ = Assert.Throws<ArgumentException>("currencyCode", () => new Money(5m, default));
        _ = Assert.Throws<ArgumentException>("currencyCode", () => new Money(5m, default, 2));
        _ = Assert.Throws<ArgumentException>("currencyCode", () => new Money(-5m, default, 2, MidpointRounding.ToEven));
        _ = Assert.Throws<ArgumentException>("currencyCode", () => new Money(0.004m, default, 2)); // rounds to zero
        _ = Assert.Throws<ArgumentException>("currencyCode", () => new Money(-0.4m, default, 0));
        _ = Assert.Throws<ArgumentException>(
            "currencyCode",
            () => new Money(0.005m, default, 2, MidpointRounding.ToEven));
        _ = Assert.Throws<ArgumentException>("currencyCode", () => Money.FromMinorUnits(5, default, 2));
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
            Assert.Equal(Money.UsDollar(20.75m), Money.Sum(values, CurrencyCode.UsDollar));
        }
    }

    [Fact]
    public void Sum_OfNoValues_IsZeroInTheCurrency()
    {
        foreach (var values in AsEachKindOfCollection())
        {
            var total = Money.Sum(values, CurrencyCode.UsDollar);

            Assert.Equal(Money.UsDollar(0m), total);
            Assert.Equal(Money.UsDollar(5m), total + Money.UsDollar(5m));
        }
    }

    [Fact]
    public void Sum_OfDifferentCurrencies_Throws()
    {
        foreach (var values in AsEachKindOfCollection(Money.UsDollar(10m), Money.UsDollar(5m), Money.BritishPound(20m)))
        {
            _ = Assert.Throws<CurrencyMismatchException>(() => Money.Sum(values, CurrencyCode.UsDollar));
        }
    }

    [Fact]
    public void Sum_OfValuesInAnotherCurrency_Throws()
    {
        foreach (var values in AsEachKindOfCollection(Money.UsDollar(10m), Money.UsDollar(5m)))
        {
            _ = Assert.Throws<CurrencyMismatchException>(() => Money.Sum(values, CurrencyCode.BritishPound));
        }
    }

    [Fact]
    public void Sum_OfAListThatEnumeratesOtherValues_AddsThoseValues()
    {
        IEnumerable<Money> values = new ListOfPositives { Money.UsDollar(1m), Money.UsDollar(-3m) };

        Assert.Equal(Money.UsDollar(1m), Money.Sum(values, CurrencyCode.UsDollar));
        Assert.Equal(Money.UsDollar(1m), values.Sum(value => value, CurrencyCode.UsDollar));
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
        _ = Assert.Throws<ArgumentNullException>("values", () => Money.Sum(null!, CurrencyCode.Euro));
        _ = Assert.Throws<ArgumentNullException>(
            "source",
            () => ((IEnumerable<int>)null!).Sum(value => Money.Euro(value), CurrencyCode.Euro));
        _ = Assert.Throws<ArgumentNullException>(
            "selector",
            () => Enumerable.Range(1, 1).Sum((Func<int, Money>)null!, CurrencyCode.Euro));
    }

    [Fact]
    public void Sum_WithSelector_AddsTheSelectedAmounts()
    {
        int[] pounds = [10, 20, 30];

        Assert.Equal(
            Money.BritishPound(60m),
            pounds.Sum(value => Money.BritishPound(value), CurrencyCode.BritishPound));
        Assert.Equal(
            Money.BritishPound(0m),
            Array.Empty<int>().Sum(value => Money.BritishPound(value), CurrencyCode.BritishPound));
        _ = Assert.Throws<CurrencyMismatchException>(() => pounds.Sum(
            value => value == 30 ? Money.Euro(value) : Money.BritishPound(value),
            CurrencyCode.BritishPound));
    }

    [Fact]
    public void RoundToCurrencyPrecision_TwoDecimalCurrency_RoundsToTwoDecimals()
    {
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
        var m = new Money(1.234567m, CurrencyCode.NoCurrency);
        var rounded = m.RoundToCurrencyPrecision();
        Assert.Equal(m.Amount, rounded.Amount);
        Assert.Equal(m.CurrencyCode, rounded.CurrencyCode);
    }

    [Fact]
    public void RoundToCurrencyPrecision_DefaultMoney_NoOp()
    {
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
    public void IsDefault_FalseForAnyMoneyWithACurrency()
    {
        Assert.False(new Money(0m, CurrencyCode.UsDollar).IsDefault);
        Assert.False(new Money(0m, CurrencyCode.NoCurrency).IsDefault);
        Assert.False(new Money(100m, CurrencyCode.NoCurrency).IsDefault);
    }

    [Fact]
    public void AnAmountThatLostItsCurrency_IsNeverTakenForZero()
    {
        // The constructors refuse this value, but EF Core's change tracker sets the fields one at a time.
        object boxed = default(Money);
        typeof(Money)
            .GetField("<Amount>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(boxed, 5m);
        var money = (Money)boxed;
        var asText = new JsonSerializerOptions { Converters = { JsonStringMoneyConverter.Default } };

        Assert.False(money.IsDefault);
        Assert.Equal("5", money.ToString("G", CultureInfo.InvariantCulture));
        Assert.Equal("5.000", money.ToString("F3", CultureInfo.InvariantCulture));
        Assert.Equal("5." + new string('0', 99), money.ToString("F99", CultureInfo.InvariantCulture));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(money));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(money, asText));
    }

    [Fact]
    public void Zero_IsInTheCurrency()
    {
        var zero = Money.Zero(CurrencyCode.UsDollar);

        Assert.Equal(Money.UsDollar(0m), zero);
        Assert.Equal(Money.UsDollar(5m), zero + Money.UsDollar(5m));
        Assert.True(Money.UsDollar(5m) > zero);
        Assert.NotEqual(Money.Zero(CurrencyCode.Euro), zero);
        Assert.NotEqual(default, Money.Zero(CurrencyCode.NoCurrency));
    }

    [Fact]
    public void Sign_IsTheSameInEveryCurrency()
    {
        foreach (var currency in new[] { CurrencyCode.UsDollar, CurrencyCode.NoCurrency })
        {
            AssertSign(new Money(0.00m, currency), isNegative: false, isZero: true, isPositive: false);
            AssertSign(new Money(-0.0m, currency), isNegative: false, isZero: true, isPositive: false);
            AssertSign(new Money(0.001m, currency), isNegative: false, isZero: false, isPositive: true);
            AssertSign(new Money(-0.001m, currency), isNegative: true, isZero: false, isPositive: false);
        }

        AssertSign(default, isNegative: false, isZero: true, isPositive: false);

        static void AssertSign(Money money, bool isNegative, bool isZero, bool isPositive)
        {
            Assert.Equal((isNegative, isZero, isPositive), (money.IsNegative, money.IsZero, money.IsPositive));
        }
    }

    [Fact]
    public void TryParse_FailureSentinel_IsDefaultMoney()
    {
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

    // As in RoundingModeCases, passing these amounts through double can change them.
    public static TheoryData<byte, long, decimal> MinorUnitCases => new()
    {
        { 0, 100L, 100m },
        { 2, 12345L, 123.45m },
        { 2, -1L, -0.01m },
        { 4, 100005L, 10.0005m },
        { 0, long.MaxValue, 9223372036854775807m },
        { 0, long.MinValue, -9223372036854775808m },
        { 28, long.MinValue, -0.0000000009223372036854775808m }, // the most decimals that a decimal can hold
    };

    [Theory]
    [MemberData(nameof(MinorUnitCases))]
    public void MinorUnits_WithDecimals_ConvertBothWays(byte decimals, long units, decimal amount)
    {
        var money = Money.FromMinorUnits(units, CurrencyCode.UsDollar, decimals);

        Assert.Equal(Money.UsDollar(amount), money);
        Assert.Equal(units, money.ToMinorUnits(decimals));
    }

    [Theory]
    [InlineData("USD", "USD 12.50")]
    [InlineData("JPY", "JPY 1250")]
    [InlineData("KWD", "KWD 1.250")]
    [InlineData("CLF", "CLF 0.1250")]
    public void MinorUnits_WithNoDecimals_HaveTheSizeInIso4217(string code, string expected)
    {
        var money = Money.FromMinorUnits(1250, CurrencyCode.ParseInvariant(code));

        Assert.Equal(expected, money.ToString("G", CultureInfo.InvariantCulture));
        Assert.Equal(1250, money.ToMinorUnits());
    }

    [Fact]
    public void ToMinorUnits_IgnoresTrailingZeros()
    {
        Assert.Equal(1250, Money.UsDollar(12.5m).ToMinorUnits());
        Assert.Equal(1250, Money.UsDollar(12.5000m).ToMinorUnits());
        Assert.Equal(100, Money.UsDollar(1.0000000000000000000000000000m).ToMinorUnits());
        Assert.Equal(0, Money.UsDollar(0.0000m).ToMinorUnits());
    }

    [Fact]
    public void ToMinorUnits_OfAnAmountThatWouldLoseDigits_Throws()
    {
        var yen = CurrencyCode.ParseInvariant("JPY");

        _ = Assert.Throws<InvalidOperationException>(() => Money.UsDollar(12.345m).ToMinorUnits());
        _ = Assert.Throws<InvalidOperationException>(() => Money.UsDollar(-0.001m).ToMinorUnits());
        _ = Assert.Throws<InvalidOperationException>(() => new Money(0.5m, yen).ToMinorUnits());
        _ = Assert.Throws<InvalidOperationException>(
            () => Money.UsDollar(0.0099999999999999999999999999m).ToMinorUnits());
        Assert.Equal(1235, Money.UsDollar(12.345m).RoundToCurrencyPrecision().ToMinorUnits());
    }

    [Fact]
    public void ToMinorUnits_OfAnAmountTooLargeForALong_Throws()
    {
        Assert.Equal(long.MaxValue, Money.UsDollar(92233720368547758.07m).ToMinorUnits());
        _ = Assert.Throws<OverflowException>(() => Money.UsDollar(92233720368547758.08m).ToMinorUnits());
        _ = Assert.Throws<OverflowException>(() => Money.UsDollar(decimal.MinValue).ToMinorUnits());
        _ = Assert.Throws<OverflowException>(() => Money.UsDollar(decimal.MaxValue).ToMinorUnits(28));
    }

    [Fact]
    public void MinorUnits_OfACurrencyWithNone_NeedDecimals()
    {
        var gold = CurrencyCode.ParseInvariant("XAU");

        foreach (var currency in new[] { CurrencyCode.NoCurrency, gold, default })
        {
            _ = Assert.Throws<InvalidOperationException>(() => Money.FromMinorUnits(0, currency));
            _ = Assert.Throws<InvalidOperationException>(() => Money.Zero(currency).ToMinorUnits());
        }

        Assert.Contains(
            "XAU no minor unit",
            Assert.Throws<InvalidOperationException>(() => Money.FromMinorUnits(0, gold)).Message,
            StringComparison.Ordinal);
        Assert.Contains(
            "no currency",
            Assert.Throws<InvalidOperationException>(() => Money.FromMinorUnits(0, default)).Message,
            StringComparison.Ordinal);

        Assert.Equal(new Money(1.25m, gold), Money.FromMinorUnits(1250, gold, 3));
        Assert.Equal(1250, new Money(1.25m, gold).ToMinorUnits(3));
    }

    [Theory]
    [InlineData(29)]
    [InlineData(byte.MaxValue)]
    public void MinorUnits_WithMoreDecimalsThanADecimalHolds_Throws(byte decimals)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => Money.FromMinorUnits(100, CurrencyCode.UsDollar, decimals));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Money.UsDollar(1m).ToMinorUnits(decimals));
    }

    [Theory]
    [InlineData("USD 100", 3, "33.34 33.33 33.33")]
    [InlineData("USD -100", 3, "-33.34 -33.33 -33.33")]
    [InlineData("USD 0.05", 2, "0.03 0.02")]
    [InlineData("USD 0.01", 3, "0.01 0.00 0.00")]
    [InlineData("USD 0", 2, "0.00 0.00")]
    [InlineData("USD 12.5", 1, "12.50")]
    [InlineData("USD 100", 4, "25.00 25.00 25.00 25.00")]
    [InlineData("JPY 100", 3, "34 33 33")]
    [InlineData("KWD 1", 3, "0.334 0.333 0.333")]
    public void Split_GivesTheFirstSharesTheUnitsLeftOver(string text, int count, string expected)
    {
        var money = Money.Parse(text, CultureInfo.InvariantCulture);

        AssertShares(money, expected, money.Split(count));
    }

    [Theory]
    [InlineData("USD 0.05", "70 30", "0.04 0.01")] // 3.5 and 1.5 cents, so the earlier share comes first
    [InlineData("USD 0.05", "30 70", "0.02 0.03")]
    [InlineData("USD 0.10", "3 3 1", "0.04 0.04 0.02")] // 4.29, 4.29 and 1.43 cents, so the last share lost most
    [InlineData("USD -0.10", "3 3 1", "-0.04 -0.04 -0.02")]
    [InlineData("USD 100", "0.7 0.30", "70.00 30.00")]
    [InlineData("USD 100", "1 0 2", "33.33 0.00 66.67")]
    [InlineData("USD 0.01", "0 0.5 0.5", "0.00 0.01 0.00")]
    [InlineData("USD 7.31", "5", "7.31")]
    [InlineData("USD 0", "1 2", "0.00 0.00")]
    [InlineData("JPY 100", "1 1 1", "34 33 33")]
    [InlineData("USD 100", "30000000.00 10000000.00", "75.00 25.00")] // too large for an int without the decimal point
    [InlineData("USD 100", "100000000000000000.00 300000000000000000.00", "25.00 75.00")] // more than 64 bits
    [InlineData("USD 0.01", "0.1111111111111111111 0.1111111111111111112", "0.00 0.01")] // the same as a double
    [InlineData("USD 0.01", "1 1.0000000000000000000000000001", "0.00 0.01")] // each is half of the sum as a decimal
    [InlineData("USD 1", "79228162514264337593543950335 0.0000000000000000000000000001", "1.00 0.00")]
    [InlineData("USD 1", "0.0000000000000000000000000001 0.0000000000000000000000000003", "0.25 0.75")]
    public void SplitByRatio_GivesTheUnitsLeftOverToTheSharesThatLostMost(string text, string ratio, string expected)
    {
        ArgumentNullException.ThrowIfNull(ratio);

        var money = Money.Parse(text, CultureInfo.InvariantCulture);
        decimal[] numbers = [.. ratio.Split(' ').Select(number => decimal.Parse(number, CultureInfo.InvariantCulture))];

        AssertShares(money, expected, money.SplitByRatio(numbers));
    }

    private static void AssertShares(Money money, string expected, Money[] shares)
    {
        var amounts = shares.Select(share => share.Amount.ToString(CultureInfo.InvariantCulture));

        Assert.Equal(expected, string.Join(' ', amounts));
        Assert.Equal(money, Money.Sum(shares, money.CurrencyCode));
    }

    [Theory]
    [InlineData("USD")]
    [InlineData("JPY")] // no decimals
    [InlineData("KWD")] // three decimals
    public void SplitByRatio_OfEverySmallCase_AddsUpAndIsFair(string currency)
    {
        var currencyCode = CurrencyCode.ParseInvariant(currency);

        for (var units = -20; units <= 20; units++)
        {
            var money = Money.FromMinorUnits(units, currencyCode);

            // Three numbers from 0 to 6, except three zeros.
            for (var ratios = 1; ratios < 7 * 7 * 7; ratios++)
            {
                decimal[] ratio = [ratios / 49, ratios / 7 % 7, ratios % 7];
                var shares = money.SplitByRatio(ratio);

                Assert.Equal(money, Money.Sum(shares, currencyCode));
                Assert.Equal(shares.Select(share => -share), (-money).SplitByRatio(ratio));
                Assert.Equal(shares, money.SplitByRatio([ratio[0] * 0.3m, ratio[1] * 0.3m, ratio[2] * 0.3m]));

                for (var i = 0; i < ratio.Length; i++)
                {
                    // The exact share is units * ratio[i] / ratio.Sum().
                    var difference = (shares[i].ToMinorUnits() * ratio.Sum()) - (units * ratio[i]);
                    Assert.True(decimal.Abs(difference) < ratio.Sum(), $"{units} in {string.Join(':', ratio)}");
                }
            }

            Assert.Equal(money.SplitByRatio([1, 1, 1]), money.Split(3));
        }
    }

    [Fact]
    public void SplitByRatio_WithManySharesThatLoseTheSame_GivesTheUnitsLeftOverToTheFirst()
    {
        // Array.Sort can change the order of equal items when there are more than 16.
        const int count = 100;
        const int left = 37;
        var money = Money.FromMinorUnits((2 * count) + left, CurrencyCode.UsDollar);
        decimal[] ratio = [.. Enumerable.Repeat(1m, count)];
        var expected = Enumerable.Range(0, count).Select(i => Money.UsDollar(i < left ? 0.03m : 0.02m));

        Assert.Equal(expected, money.SplitByRatio(ratio));
        Assert.Equal(expected, money.Split(count));
    }

    [Fact]
    public void Split_AtTheLimitsOfALong_AddsUp()
    {
        foreach (var units in new[] { long.MaxValue, long.MinValue })
        {
            var money = Money.FromMinorUnits(units, CurrencyCode.UsDollar);

            Assert.Equal([money], money.Split(1));
            Assert.Equal([money], money.SplitByRatio([1]));
            Assert.Equal(money, Money.Sum(money.Split(7), CurrencyCode.UsDollar));
            Assert.Equal(money, Money.Sum(money.SplitByRatio([0.1m, 7m, 13m]), CurrencyCode.UsDollar));
        }
    }

    [Fact]
    public void Split_WithDecimals_UsesUnitsOfThatSize()
    {
        var gold = new Money(1m, CurrencyCode.ParseInvariant("XAU"));

        AssertShares(gold, "0.334 0.333 0.333", gold.Split(3, 3));
        AssertShares(gold, "0.667 0.333", gold.SplitByRatio([2, 1], 3));
        AssertShares(Money.UsDollar(1m), "0.3334 0.3333 0.3333", Money.UsDollar(1m).Split(3, 4));
        _ = Assert.Throws<InvalidOperationException>(() => gold.Split(3));
        _ = Assert.Throws<InvalidOperationException>(() => gold.SplitByRatio([2, 1]));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => gold.Split(3, 29));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => gold.SplitByRatio([2, 1], 29));
    }

    [Fact]
    public void Split_OfAnAmountThatIsNotInWholeUnits_Throws()
    {
        var money = Money.UsDollar(10.005m);

        _ = Assert.Throws<InvalidOperationException>(() => money.Split(2));
        _ = Assert.Throws<InvalidOperationException>(() => money.SplitByRatio([1, 1]));
        AssertShares(Money.UsDollar(10.01m), "5.01 5.00", money.RoundToCurrencyPrecision().Split(2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Split_IntoNoShares_Throws(int count)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(nameof(count), () => Money.UsDollar(1m).Split(count));
    }

    [Fact]
    public void SplitByRatio_WithNoUsableRatio_Throws()
    {
        var money = Money.UsDollar(1m);

        _ = Assert.Throws<ArgumentException>("ratio", () => money.SplitByRatio([]));
        _ = Assert.Throws<ArgumentException>("ratio", () => money.SplitByRatio([0, 0]));
        _ = Assert.Throws<ArgumentException>("ratio", () => money.SplitByRatio([2, -1]));
        _ = Assert.Throws<ArgumentException>("ratio", () => Money.UsDollar(0m).SplitByRatio([0]));
    }

    [Fact]
    public void Split_WithABadArgument_ReportsItBeforeABadAmount()
    {
        Money[] unsplittable = [Money.UsDollar(10.005m), new(1m, CurrencyCode.ParseInvariant("XAU"))];

        foreach (var money in unsplittable)
        {
            _ = Assert.Throws<ArgumentOutOfRangeException>("count", () => money.Split(0));
            _ = Assert.Throws<ArgumentOutOfRangeException>("count", () => money.Split(0, 2));
            _ = Assert.Throws<ArgumentException>("ratio", () => money.SplitByRatio([-1]));
            _ = Assert.Throws<ArgumentException>("ratio", () => money.SplitByRatio([0], 2));
        }
    }

    [Fact]
    public void Arithmetic_KeepsTheCurrency()
    {
        var money = Money.UsDollar(143.45m);

        Assert.Equal(Money.UsDollar(792.02m), Money.Add(money, Money.UsDollar(648.57m)));
        Assert.Equal(Money.UsDollar(792.02m), money + Money.UsDollar(648.57m));
        Assert.Equal(Money.UsDollar(-505.12m), Money.Subtract(money, Money.UsDollar(648.57m)));
        Assert.Equal(Money.UsDollar(-505.12m), money - Money.UsDollar(648.57m));
        Assert.Equal(Money.UsDollar(-143.45m), Money.Negate(money));
        Assert.Equal(money, Money.Negate(Money.UsDollar(-143.45m)));
        Assert.Equal(Money.UsDollar(-143.45m), -money);
        Assert.Equal(Money.UsDollar(286.90m), money * 2m);
        Assert.Equal(Money.UsDollar(71.725m), money / 2m);
    }

    [Fact]
    public void Arithmetic_WithDifferentCurrencies_Throws()
    {
        _ = Assert.Throws<CurrencyMismatchException>(() => Money.Add(Money.UsDollar(1m), Money.Euro(1m)));
        _ = Assert.Throws<CurrencyMismatchException>(() => Money.Subtract(Money.UsDollar(1m), Money.Euro(1m)));
        _ = Assert.Throws<CurrencyMismatchException>(() => Money.UsDollar(1m) + Money.Euro(1m));
        _ = Assert.Throws<CurrencyMismatchException>(() => Money.UsDollar(1m) - Money.Euro(1m));

        var error = Assert.Throws<CurrencyMismatchException>(() => Money.UsDollar(1m) + default(Money));
        Assert.EndsWith("USD and no currency.", error.Message, StringComparison.Ordinal);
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
        var money = new Money(1863.50m, CurrencyCode.UsDollar);

        var result = money.ToString(null, null);
        var expected = money.ToString("C", null);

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
        var currencyCode = CurrencyCode.Parse(code, CultureInfo.InvariantCulture);
        var money = new Money(amount, currencyCode);
        Span<char> buffer = stackalloc char[32];

        var result = money.TryFormat(buffer, out var charsWritten, [format], CultureInfo.InvariantCulture);

        Assert.True(result);
        Assert.Equal(expected, buffer[..charsWritten]);
    }

    [Fact]
    public void TryFormat_WithGeneralFormatStringWithNoPrecision_ShouldFormatRoundtrippable()
    {
        const decimal value = 123456789123456789.123456789m;
        var initialMoney = new Money(value, CurrencyCode.UsDollar);
        Span<char> buffer = stackalloc char[32];

        var result = initialMoney.TryFormat(buffer, out var charsWritten, "G", CultureInfo.InvariantCulture);
        Assert.True(result);
        var result2 = Money.TryParse(buffer[..charsWritten], CultureInfo.InvariantCulture, out var parsedMoney);
        Assert.True(result2);

        Assert.Equal(initialMoney, parsedMoney);
    }

    [Fact]
    public void TryFormat_WithFormatStringLength3_ShouldFormat()
    {
        const string format = "N99";
        var money = new Money(123.45m, CurrencyCode.UsDollar);
        Span<char> buffer = stackalloc char[128];

        var result = money.TryFormat(buffer, out var charsWritten, format, CultureInfo.InvariantCulture);

        Assert.True(result);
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
        var m1 = new Money(1863.5026m, CurrencyCode.AustralianDollar);

        _ = Assert.Throws<FormatException>(() => m1.ToString(format, CultureInfo.InvariantCulture));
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

    [Theory]
    [InlineData("", "EUR 1,250")]
    [InlineData("", "EUR €-1,250.00")]
    [InlineData("", "EUR 1,250e0")]
    [InlineData("", "EUR 1,250\0\0")] // .NET ignores NUL characters at the end, as in a buffer that is not full
    [InlineData("", "EUR 1,250 \0")]
    [InlineData("de-DE", "EUR 1.250,00")]
    [InlineData("fr-FR", "EUR 1\u202F250,00")]
    [InlineData("fr-FR", "EUR 1 250,00")] // .NET reads a space as the culture's no-break space
    public void Parse_WithTheUsualSeparators_ReadsThem(string culture, string text)
    {
        Assert.Equal(1250m, Math.Abs(Money.Parse(text, CultureInfo.GetCultureInfo(culture)).Amount));
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\u00A0")]
    [InlineData("\u202F")]
    public void Parse_ChecksTheGroupsForEverySpaceThatDecimalAccepts(string separator)
    {
        var format = new NumberFormatInfo { NumberGroupSeparator = separator };

        foreach (var space in " \u00A0\u202F")
        {
            Assert.Equal(Money.Euro(1250m), Money.Parse($"EUR 1{space}250", format));
            Assert.False(Money.TryParse($"EUR 12{space}50", format, out var money));
            Assert.True(money.IsDefault);
        }
    }

    [Fact]
    public void Parse_ExcludesDigitsInTheSignWhenCheckingGroups()
    {
        var format = new NumberFormatInfo { NegativeSign = "v2-" };

        Assert.Equal(Money.Euro(-1250m), Money.Parse("EUR v2-1,250", format));
        Assert.False(Money.TryParse("EUR v2-12,50", format, out _));
    }

    [Fact]
    public void TryParse_ReadOnlyGroupSizesAllocateNothingAfterFirstUse()
    {
        Check("GBP -1,234,567.89", NumberFormatInfo.InvariantInfo);
        Check("GBP -12,34,567.89", NumberFormatInfo.ReadOnly(new NumberFormatInfo { NumberGroupSizes = [3, 2] }));

        static void Check(string text, NumberFormatInfo format)
        {
            var expected = Money.BritishPound(-1234567.89m);
            Assert.Equal(expected, Money.Parse(text, format));

            var before = AllocationCounter.Start();
            var success = Money.TryParse(text, format, out var money);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.True(success);
            Assert.Equal(expected, money);
            Assert.Equal(0, allocated);
        }
    }

    [Fact]
    public void TryParse_UsesTheCurrentGroupSizesAndExcludesDigitsInSeparators()
    {
        var format = new NumberFormatInfo { NumberGroupSeparator = "_1", NumberGroupSizes = [3] };
        const string Uniform = "GBP 1_1234_1567.89";
        const string Variable = "GBP 12_134_1567.89";
        var expected = Money.BritishPound(1234567.89m);

        Assert.Equal(expected, Money.Parse(Uniform, format));
        Assert.False(Money.TryParse(Variable, format, out _));

        format.NumberGroupSizes = [3, 2];
        Assert.Equal(expected, Money.Parse(Variable, format));
        Assert.False(Money.TryParse(Uniform, format, out _));
    }

    [Fact]
    public void TryParse_ChecksTheGroupsWithTheSameFormatThatReadTheAmount()
    {
        // Only the first format takes a comma as a group separator.
        Assert.False(Money.TryParse("EUR 12,50", new ChangingNumberFormatProvider(), out var money));
        Assert.True(money.IsDefault);
    }

    private sealed class ChangingNumberFormatProvider : IFormatProvider
    {
        public int Requests { get; private set; }

        public object? GetFormat(Type? formatType)
        {
            if (formatType != typeof(NumberFormatInfo))
            {
                return null;
            }

            Requests++;
            return Requests == 1
                ? NumberFormatInfo.InvariantInfo
                : new NumberFormatInfo { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };
        }
    }

    [Theory]
    [InlineData("3", ",")]
    [InlineData("3 2", ",")]
    [InlineData("3 0", ",")]
    [InlineData("0", ",")]
    [InlineData("", ",")]
    [InlineData("1", "'")]
    [InlineData("2", " · ")] // the largest amount takes 71 characters
    [InlineData("4 3", "\u00A0")]
    [InlineData("3", "E")] // can also be the start of an exponent, as in 1E000
    [InlineData("3", ".")] // the same as the decimal separator, which .NET reads first
    public void Parse_WithAnyGroupSizes_ReadsWhatDecimalReads(string sizes, string separator)
    {
        ArgumentNullException.ThrowIfNull(sizes);

        var format = new NumberFormatInfo
        {
            NumberGroupSeparator = separator,
            NumberGroupSizes = [.. sizes.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)],
        };

        for (var amount = 0m; amount < decimal.MaxValue / 20; amount = (amount * 10) + 7)
        {
            var text = amount.ToString("N0", format);

            Assert.Equal(
                decimal.TryParse(text, NumberStyles.Number, format, out var expected),
                Money.TryParse($"JPY {text}", format, out var money));
            Assert.Equal(expected, money.Amount);
        }

        var largest = Money.Euro(decimal.MaxValue).ToString("N", format);
        Assert.Equal(decimal.TryParse(largest[4..], format, out _), Money.TryParse(largest, format, out _));
    }

    [Fact]
    public void Parse_ChecksTheGroupsOfANumberThatFitsOnlyWithItsExponent()
    {
        const string groups = "000,000,000,000,000,000,000,000,000";

        Assert.Equal(8m, Money.Parse($"USD 80,{groups}e-28", CultureInfo.InvariantCulture).Amount);
        Assert.False(Money.TryParse($"USD 8,0{groups}e-28", CultureInfo.InvariantCulture, out _));
        Assert.False(Money.TryParse($"USD 8000,{groups}e-30", CultureInfo.InvariantCulture, out _));
    }

    [Theory]
    [InlineData("", "USD 5-")]
    [InlineData("", "USD (5)")]
    [InlineData("de-DE", "EUR 5,-")] // a usual way to write a price of 5 euros
    [InlineData("de-DE", "EUR 1.250,-")]
    [InlineData("de-CH", "CHF 5.-")]
    public void Parse_WithASignAfterTheNumber_IsRefused(string culture, string text)
    {
        Assert.False(Money.TryParse(text, CultureInfo.GetCultureInfo(culture), out _));
    }

    [Fact]
    public void Parse_UsesTheSeparatorsForNumbers_NotTheOnesForCurrency()
    {
        // The separators of en-NL, whatever version of the culture data this computer has.
        var format = new NumberFormatInfo
        {
            NumberDecimalSeparator = ",",
            NumberGroupSeparator = ".",
            CurrencyDecimalSeparator = ".",
            CurrencyGroupSeparator = ",",
        };

        Assert.Equal("EUR €1.250,00", Money.Euro(1250m).ToString("C", format));
        Assert.Equal(1250m, Money.Parse("EUR 1.250,00", format).Amount);
        Assert.Equal(1.25m, Money.Parse("EUR 1,250", format).Amount);
        Assert.False(Money.TryParse("EUR 1,250.00", format, out _));

        // The way to read currency text that the README gives.
        format.NumberDecimalSeparator = format.CurrencyDecimalSeparator;
        format.NumberGroupSeparator = format.CurrencyGroupSeparator;

        Assert.Equal(1250m, Money.Parse("EUR 1,250", format).Amount);
    }

    [Theory]
    [InlineData("", "EUR 12,50")]
    [InlineData("", "EUR -12,50")]
    [InlineData("", "EUR €12,50")]
    [InlineData("", "EUR 0,500")] // .NET reads 500
    [InlineData("", "EUR 01,250")]
    [InlineData("", "EUR 1,2,3,4")]
    [InlineData("", "EUR 1,,250")]
    [InlineData("", "EUR 1,250,")]
    [InlineData("", "EUR 1250,000")]
    [InlineData("", "EUR 1,250,.00")]
    [InlineData("", "EUR 12,50e2")]
    [InlineData("", "EUR 12,50\0\0")]
    [InlineData("", "EUR 1,250\0 \0")]
    [InlineData("", "EUR 0,001.50")]
    [InlineData("de-DE", "EUR 12.50")]
    [InlineData("de-DE", "EUR 1.25,00")]
    [InlineData("fr-FR", "EUR 12 50")]
    [InlineData("fr-FR", "EUR 1\u202F250\u202Fe1")]
    [InlineData("en-IN", "EUR 1,234,567")]
    public void Parse_WithSeparatorsInOtherPlaces_IsRefused(string culture, string text)
    {
        var provider = CultureInfo.GetCultureInfo(culture);

        Assert.False(Money.TryParse(text, provider, out var money));
        Assert.True(money.IsDefault);
        _ = Assert.Throws<FormatException>(() => Money.Parse(text, provider));
    }

    [Fact]
    public void Parse_UsesTheGroupSizesOfTheCulture()
    {
        Assert.Equal(1234567m, Money.Parse("INR 12,34,567", CultureInfo.GetCultureInfo("en-IN")).Amount);

        var ungrouped = new NumberFormatInfo { NumberGroupSizes = [0] };
        Assert.Equal(1250m, Money.Parse("EUR 1250", ungrouped).Amount);
        Assert.False(Money.TryParse("EUR 1,250", ungrouped, out _));
    }

    [Fact]
    public void Parse_ReadsEveryStandardFormatInEveryCulture()
    {
        decimal[] amounts = [1234567.25m, -1234567.25m, 999m, -0.5m];
        var failures = new List<string>();

        foreach (var culture in CultureInfo.GetCultures(CultureTypes.AllCultures))
        {
            foreach (var amount in amounts)
            {
                // A Windows culture, mn-Mong-MN, has a comma for both separators, so decimal cannot read 1,234,567,25.
                // Money refuses a sign after the number, so this does not ask it to read one.
                const NumberStyles style = NumberStyles.Number & ~NumberStyles.AllowTrailingSign;
                var separated = amount.ToString("N2", culture);
                var canReadSeparators =
                    decimal.TryParse(separated, style, culture, out var number) && number == amount;

                foreach (var format in canReadSeparators ? ["C", "N", "F", "G"] : new[] { "F", "G" })
                {
                    var text = Money.Euro(amount).ToString(format, culture);

                    if (!Money.TryParse(text, culture, out var parsed) || parsed != Money.Euro(amount))
                    {
                        failures.Add($"{text} for '{culture.Name}'");
                    }
                }
            }
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void Parse_WithOneCharacterForBothSeparators_ReadsItAsTheDecimalPoint()
    {
        var format = new NumberFormatInfo { NumberGroupSeparator = ",", NumberDecimalSeparator = "," };

        Assert.Equal(1234567.25m, Money.Parse("EUR 1234567,25", format).Amount);
        Assert.False(Money.TryParse("EUR 1,234,567,25", format, out _));
    }

    [Fact]
    public void TryParse_NormalizesEveryAcceptedCurrencyCode()
    {
        foreach (var code in CurrencyInfoTests.AcceptedCodes)
        {
            var text = $"{code.ToLowerInvariant()} 12.56";
            Assert.True(Money.TryParse(text, CultureInfo.InvariantCulture, out var money), code);
            Assert.Equal(code, money.CurrencyCode.ToString());
            Assert.Equal(12.56m, money.Amount);
        }
    }

    [Theory]
    [InlineData("ZZZ 1.25")]
    [InlineData("G\uFF22P 1.25")] // Fullwidth B.
    [InlineData("U$D 1.25")]
    [InlineData("gbp $1.25")]
    [InlineData("xau £1.25")]
    public void TryParse_RejectsInvalidCodesAndMismatchedSymbols(string text)
    {
        Assert.False(Money.TryParse(text, CultureInfo.InvariantCulture, out var money));
        Assert.True(money.IsDefault);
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
    [InlineData("USD 1e3")]
    [InlineData("USD 1E3")]
    public void TryParse_WithExponent_ShouldReturnTrue(string value)
    {
        Assert.True(Money.TryParse(value, CultureInfo.InvariantCulture, out var money));
        Assert.Equal(Money.UsDollar(1000m), money);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("12.50")]
    [InlineData("1,250.00")]
    [InlineData("-12.50")]
    [InlineData("1e3")]
    [InlineData("$12.50")]
    public void TryParse_WithNoCurrency_ShouldReturnFalse(string value)
    {
        Assert.False(Money.TryParse(value, CultureInfo.InvariantCulture, out var money));
        Assert.Equal(default, money);
        _ = Assert.Throws<FormatException>(() => Money.Parse(value, CultureInfo.InvariantCulture));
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
    }

    [Theory]
    [InlineData("C5000")]
    [InlineData("F5000")]
    [InlineData("N5000")]
    public void TryFormat_WhenTheFractionAloneCannotFit_SkipsFormattingTheAmount(string format)
    {
        var provider = new ChangingNumberFormatProvider();
        Span<char> buffer = stackalloc char[16];

        Assert.False(Money.BritishPound(5m).TryFormat(buffer, out var written, format, provider));
        Assert.Equal(0, written);
        Assert.Equal(0, provider.Requests);
    }

    [Fact]
    public void TryFormat_WithGeneralFormat_CanUseFewerDigitsThanThePrecision()
    {
        Span<char> buffer = stackalloc char[5];

        Assert.True(Money.BritishPound(5m).TryFormat(buffer, out var written, "G5000", CultureInfo.InvariantCulture));
        Assert.Equal("GBP 5", buffer[..written]);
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
        foreach (var money in new[] { Money.BritishPound(1m), Money.Zero(CurrencyCode.NoCurrency), default })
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
        { 1648.23m, CurrencyCode.BritishPound.ToString() },
        { 1m, CurrencyCode.UsDollar.ToString() }
    };

    public static TheoryData<string, decimal, string> ParseValues => new()
    {
        { "GBP 12.56", 12.56m, CurrencyCode.BritishPound.ToString() },
        { "GBP 0.00", 0m, CurrencyCode.BritishPound.ToString() },
        { "GBP 0", 0m, CurrencyCode.BritishPound.ToString() },
        { "XXX 0", 0m, CurrencyCode.NoCurrency.ToString() },
        { "XXX 0.01234567", 0.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "XXX 50000.01234567", 50000.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "XXX 50,000.01234567", 50000.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "USD 156789", 156789m, CurrencyCode.UsDollar.ToString() },
        { "    USD 156789    ", 156789m, CurrencyCode.UsDollar.ToString() },
        { "USD 156,789", 156789m, CurrencyCode.UsDollar.ToString() },
        { "    USD 156,789    ", 156789m, CurrencyCode.UsDollar.ToString() },
        { "EUR         .01", 0.01m, CurrencyCode.Euro.ToString() },
        { "  AUD     1,100  ", 1100m, CurrencyCode.AustralianDollar.ToString() },
        { "  NZD     9,506,100.23  ", 9506100.23m, CurrencyCode.NewZealandDollar.ToString() },
        { "GBP -12.56", -12.56m, CurrencyCode.BritishPound.ToString() },
        { "XXX -0.01234567", -0.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "XXX -50000.01234567", -50000.01234567m, CurrencyCode.NoCurrency.ToString() },
        { "XXX -50,000.01234567", -50000.01234567m, CurrencyCode.NoCurrency.ToString() },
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
