// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Drawing.Tests;

public class SvgNumberTests
{
    // The most decimals that the fast path writes.
    private const int MostDecimals = 12;

    // The double nearest to 0.0055 is below it, so it rounds down, although a thousand times it rounds to exactly 5.5.
    [Theory]
    [InlineData(0, 3, "0")]
    [InlineData(-double.Epsilon, 3, "0")]
    [InlineData(-0.0004, 3, "0")]
    [InlineData(-0.0006, 3, "-0.001")]
    [InlineData(0.9996, 3, "1")]
    [InlineData(-10, 3, "-10")]
    [InlineData(1.05, 3, "1.05")]
    [InlineData(0.0055, 3, "0.005")]
    [InlineData(0.0625, 3, "0.062")]
    [InlineData(0.1875, 3, "0.188")]
    [InlineData(0.25, 1, "0.2")]
    [InlineData(1.75, 1, "1.8")]
    [InlineData(-9007.1992547409, 12, "-9007.199254740901")]
    public void ANumberIsWrittenLikeThis(double value, int decimals, string expected)
    {
        AssertWritten(expected, value, decimals);
    }

    [Fact]
    public void NegativeZeroHasNoMinusSign()
    {
        AssertWritten("0", -0.0, 3);
    }

    [Fact]
    public void CommonNumbersHaveTheDigitsThatDotNetGivesThem()
    {
        var numbers = new GeneratedNumbers(20261225);
        for (var i = 0; i < 100_000; i++)
        {
            var value = (i % 4) switch
            {
                0 => numbers.Next(-1000, 1000),
                1 => Math.Round(numbers.Next(-1000, 1000), 3),
                2 => Math.Round(numbers.Next(-10, 10), 4),
                _ => Math.ScaleB(numbers.Next(-1, 1), (int)numbers.Next(-60, 13)),
            };

            AssertWrittenAsDotNetDoes(value, 1 + (i % MostDecimals));
        }
    }

    [Fact]
    public void TiesGoToTheEvenDigitAndTheirNeighborsToTheNearest()
    {
        // An odd number of halves of 2^-decimals is exactly in the middle of two numbers with that many decimals.
        var numbers = new GeneratedNumbers(20261226);
        var (up, down) = (0, 0);
        for (var i = 0; i < 20_000; i++)
        {
            var decimals = 1 + (i % MostDecimals);
            var tie = Math.ScaleB((2 * Math.Floor(numbers.Next(0, 4000))) + 1, -decimals - 1);

            var written = AssertWrittenAsDotNetDoes(tie, decimals);
            _ = AssertWrittenAsDotNetDoes(-tie, decimals);
            _ = AssertWrittenAsDotNetDoes(Math.BitIncrement(tie), decimals);
            _ = AssertWrittenAsDotNetDoes(Math.BitDecrement(tie), decimals);
            up += written > (decimal)tie ? 1 : 0;
            down += written < (decimal)tie ? 1 : 0;
        }

        Assert.True(up > 5000 && down > 5000, $"{up} ties went up and {down} went down.");
    }

    [Fact]
    public void NumbersNearTheLimitOfTheFastPathHaveTheDigitsThatDotNetGivesThem()
    {
        var numbers = new GeneratedNumbers(20261227);
        for (var decimals = 1; decimals <= MostDecimals; decimals++)
        {
            var power = Math.Pow(10, decimals);
            var (fast, slow) = (0, 0);
            for (var i = 0; i < 2000; i++)
            {
                // The limit is 2^53 units of the last decimal.
                var value = Math.Round(Math.ScaleB(numbers.Next(1, 4), 52)) / power;
                var buffer = new char[SvgNumber.MaximumLength];
                if (SvgNumber.TryFormatWhole(value, decimals, buffer, out var length))
                {
                    Assert.Equal(WriteAsDotNetDoes(value, decimals), new(buffer, 0, length));
                    fast++;
                }
                else
                {
                    slow++;
                }

                Assert.Equal(WriteAsDotNetDoes(value, decimals), SvgNumber.Format(value, decimals));
            }

            Assert.True(fast > 500 && slow > 1000, $"{fast} fast and {slow} slow with {decimals} decimals.");
        }
    }

    [Theory]
    [InlineData(1.0 / 3, MostDecimals + 1)]
    [InlineData(1.0 / 3, 40)]
    [InlineData(1e300, 3)]
    [InlineData(-900719925474099.25, 1)]
    [InlineData(double.PositiveInfinity, 3)]
    [InlineData(double.NaN, 3)]
    public void OtherNumbersTakeTheSlowPath(double value, int decimals)
    {
        Assert.False(SvgNumber.TryFormatWhole(value, decimals, new char[SvgNumber.MaximumLength], out _));
        Assert.Equal(WriteAsDotNetDoes(value, decimals), SvgNumber.Format(value, decimals));
    }

    private static decimal AssertWrittenAsDotNetDoes(double value, int decimals)
    {
        var expected = WriteAsDotNetDoes(value, decimals);
        AssertWritten(expected, value, decimals);
        return decimal.Parse(expected, CultureInfo.InvariantCulture);
    }

    private static void AssertWritten(string expected, double value, int decimals)
    {
        Span<char> buffer = stackalloc char[SvgNumber.MaximumLength];
        Assert.True(SvgNumber.TryFormatWhole(value, decimals, buffer, out var length), $"{value:R} took the slow path.");
        if (!buffer[..length].SequenceEqual(expected))
        {
            Assert.Fail($"{value:R} with {decimals} decimals is {expected}, not {buffer[..length]}.");
        }
    }

    private static string WriteAsDotNetDoes(double value, int decimals)
    {
        var text = value.ToString($"F{decimals}", CultureInfo.InvariantCulture);
        text = text.TrimEnd('0').TrimEnd('.');
        return text == "-0" ? "0" : text;
    }
}
