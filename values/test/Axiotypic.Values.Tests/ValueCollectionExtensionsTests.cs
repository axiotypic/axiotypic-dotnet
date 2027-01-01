// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

public class ValueCollectionExtensionsTests
{
    [Fact]
    public void Average_OfIntegers_KeepsTheFractionForEverySource()
    {
        AddableInt32Value[] positive = [(AddableInt32Value)1, (AddableInt32Value)2];
        AddableInt32Value[] negative = [(AddableInt32Value)(-1), (AddableInt32Value)(-2)];

        AssertMean(1.5, positive);
        AssertMean(-1.5, negative);

        static void AssertMean(double expected, AddableInt32Value[] values)
        {
            Assert.Equal(expected, ValueCollectionExtensions.Average(values.AsSpan(), static v => (int)v));
            Assert.Equal(expected, ValueCollectionExtensions.Average(values.AsSpan(), static v => (long)v));
            Assert.Equal(expected, ValueCollectionExtensions.Average(values, static v => (int)v));
            Assert.Equal(expected, values.Average(static v => (int)v));
            Assert.Equal(expected, values.ToList().Average(static v => (int)v));
            Assert.Equal(expected, values.Where(_ => true).Average(static v => (int)v));
        }
    }

    [Fact]
    public void AveragePrimitives_WithAnyAccumulator_StillTruncatesIntegersForEverySource()
    {
        AddableInt32Value[] positive = [(AddableInt32Value)1, (AddableInt32Value)2];
        AddableInt32Value[] negative = [(AddableInt32Value)(-1), (AddableInt32Value)(-2)];

        AssertMean(1, positive);
        AssertMean(-1, negative);

        static void AssertMean(int expected, AddableInt32Value[] values)
        {
            Assert.Equal(expected, ValueCollectionExtensions.AveragePrimitives<AddableInt32Value, int>(values));
            Assert.Equal(expected, ValueCollectionExtensions.AveragePrimitives<AddableInt32Value, int, double>(values.AsSpan()));
            Assert.Equal(expected, values.AveragePrimitives<AddableInt32Value, int, long>());
            Assert.Equal(expected, values.AveragePrimitives<AddableInt32Value, int, double>());
            Assert.Equal(expected, values.ToList().AveragePrimitives<AddableInt32Value, int, double>());
            Assert.Equal(expected, values.Where(_ => true).AveragePrimitives<AddableInt32Value, int, double>());
        }
    }

    [Fact]
    public void AveragePrimitives_WithIntegerAccumulator_DropsTheFractionOfEveryValue()
    {
        Percentage[] values = [(Percentage)1.5f, (Percentage)2.5f];

        // 1 and 2 add up to 3, and 3 / 2 is 1. The mean of the values is 2.
        Assert.Equal(1f, values.AveragePrimitives<Percentage, float, int>());
        Assert.Equal(2f, values.AveragePrimitives<Percentage, float, double>());
    }

    [Fact]
    public void AveragePrimitives_WithAWiderAccumulator_CanStillOverflow()
    {
        // 32,769 * 65,535 is 2,147,516,415, which is more than an int holds.
        UInt16Value[] values = [.. Enumerable.Repeat((UInt16Value)ushort.MaxValue, 32_769)];

        Assert.Throws<OverflowException>(
            () => ValueCollectionExtensions.AveragePrimitives<UInt16Value, ushort, int>(values.AsSpan()));
        Assert.Throws<OverflowException>(() => values.Where(_ => true).AveragePrimitives<UInt16Value, ushort, int>());
        Assert.Equal(ushort.MaxValue, values.AveragePrimitives<UInt16Value, ushort, long>());
    }

    [Fact]
    public void Average_OfAnEmptySource_ThrowsInvalidOperationException()
    {
        AddableInt32Value[] empty = [];

        Assert.Throws<InvalidOperationException>(() => ValueCollectionExtensions.Average(empty.AsSpan(), static v => (int)v));
        Assert.Throws<InvalidOperationException>(() => ValueCollectionExtensions.Average(empty.AsSpan(), static v => (long)v));
        Assert.Throws<InvalidOperationException>(() => ValueCollectionExtensions.Average(empty.AsSpan(), static v => (float)v));
        Assert.Throws<InvalidOperationException>(() => ValueCollectionExtensions.Average(empty.AsSpan(), static v => (double)v));
        Assert.Throws<InvalidOperationException>(() => ValueCollectionExtensions.Average(empty.AsSpan(), static v => (decimal)v));
        Assert.Throws<InvalidOperationException>(() => empty.Average(static v => (int)v));
        Assert.Throws<InvalidOperationException>(() => empty.ToList().Average(static v => (int)v));
        Assert.Throws<InvalidOperationException>(() => empty.Where(_ => true).Average(static v => (int)v));
    }

    [Fact]
    public void Average_WithoutASelector_ThrowsArgumentNullException()
    {
        AddableInt32Value[] empty = [];

        var exception = Assert.Throws<ArgumentNullException>(
            () => ValueCollectionExtensions.Average(empty.AsSpan(), (Func<AddableInt32Value, int>)null!));
        Assert.Equal("selector", exception.ParamName);
    }

    [Fact]
    public void Average_OfIntegers_DoesNotOverflowOnALargeSum()
    {
        AddableInt32Value[] integers =
        [
            (AddableInt32Value)int.MaxValue,
            (AddableInt32Value)int.MaxValue,
            (AddableInt32Value)(int.MaxValue - 1)
        ];

        // (3 * 2147483647 - 1) / 3
        Assert.Equal(2147483646.6666667, ValueCollectionExtensions.Average(integers.AsSpan(), static v => (int)v));
        Assert.Equal(2147483646.6666667, integers.Average(static v => (int)v));

        NumericKeys.Int64Key[] highest = [(NumericKeys.Int64Key)long.MaxValue, (NumericKeys.Int64Key)long.MaxValue];
        NumericKeys.Int64Key[] lowest = [(NumericKeys.Int64Key)long.MinValue, (NumericKeys.Int64Key)long.MinValue];

        // long.MaxValue is one less than 2 to the power of 63, which is the nearest double.
        Assert.Equal(9223372036854775808.0, ValueCollectionExtensions.Average(highest.AsSpan(), static v => (long)v));
        Assert.Equal(-9223372036854775808.0, ValueCollectionExtensions.Average(lowest.AsSpan(), static v => (long)v));
        Assert.Equal(9223372036854775807m, ValueCollectionExtensions.Average(highest.AsSpan(), static v => (decimal)(long)v));
        Assert.Throws<OverflowException>(() => highest.Average(static v => (long)v));

        // The exact sum is -2. Adding in double would give zero.
        NumericKeys.Int64Key[] mixed = [.. highest, .. lowest];
        Assert.Equal(-0.5, ValueCollectionExtensions.Average(mixed.AsSpan(), static v => (long)v));
    }

    [Fact]
    public void Average_OfNegativeZeros_IsNegativeZeroForEverySource()
    {
        Percentage[] values = [(Percentage)(-0f), (Percentage)(-0f)];

        Assert.True(float.IsNegative(ValueCollectionExtensions.Average(values.AsSpan(), static v => (float)v)));
        Assert.True(double.IsNegative(ValueCollectionExtensions.Average(values.AsSpan(), static v => (double)v)));
        Assert.True(float.IsNegative(values.Average(static v => (float)v)));
        Assert.True(float.IsNegative(values.ToList().Average(static v => (float)v)));
        Assert.True(float.IsNegative(values.Where(_ => true).Average(static v => (float)v)));

        Percentage[] mixed = [(Percentage)(-0f), (Percentage)0f];
        Assert.False(float.IsNegative(ValueCollectionExtensions.Average(mixed.AsSpan(), static v => (float)v)));
    }

    [Fact]
    public void Average_OfDecimals_StaysInDecimalArithmetic()
    {
        // The first two need more digits than a double holds. In binary, 0.1 + 0.2 is not 0.3.
        AssertMean(1.00000000000000000000000001m, [1.00000000000000000000000000m, 1.00000000000000000000000002m]);
        AssertMean(1.3333333333333333333333333333m, [1m, 1m, 2m]);
        AssertMean(0.15m, [0.1m, 0.2m]);

        // The exact mean is 0.1, but the first addition has no digit left for 0.3.
        AssertMean(0m, [1e28m, 0.3m, -1e28m]);

        NumericKeys.DecimalKey[] large = [(NumericKeys.DecimalKey)decimal.MaxValue, (NumericKeys.DecimalKey)decimal.MaxValue];
        Assert.Throws<OverflowException>(() => ValueCollectionExtensions.Average(large.AsSpan(), static v => (decimal)v));
        Assert.Throws<OverflowException>(() => large.Average(static v => (decimal)v));

        static void AssertMean(decimal expected, decimal[] numbers)
        {
            NumericKeys.DecimalKey[] values = [.. numbers.Select(static n => (NumericKeys.DecimalKey)n)];

            Assert.Equal(expected, ValueCollectionExtensions.Average(values.AsSpan(), static v => (decimal)v));
            Assert.Equal(expected, values.Average(static v => (decimal)v));
            Assert.Equal(expected, values.ToList().Average(static v => (decimal)v));
            Assert.Equal(expected, values.Where(_ => true).Average(static v => (decimal)v));
        }
    }

    [Fact]
    public void Average_OfASpan_MatchesLinqForEveryNumberType()
    {
        AddableInt32Value[] values =
        [
            .. Enumerable.Range(1, 1_000)
                .Select(static i => (AddableInt32Value)((i * 7_919 % 1_000_003) * ((i % 3) - 1)))
        ];

        Assert.Equal(values.Average(static v => (int)v), ValueCollectionExtensions.Average(values.AsSpan(), static v => (int)v));
        Assert.Equal(values.Average(static v => (long)v), ValueCollectionExtensions.Average(values.AsSpan(), static v => (long)v));
        Assert.Equal(
            values.Average(static v => (int)v / 7f),
            ValueCollectionExtensions.Average(values.AsSpan(), static v => (int)v / 7f));
        Assert.Equal(values.Average(static v => (int)v / 7.0), ValueCollectionExtensions.Average(values.AsSpan(), static v => (int)v / 7.0));
        Assert.Equal(values.Average(static v => (int)v / 7m), ValueCollectionExtensions.Average(values.AsSpan(), static v => (int)v / 7m));
    }

    [Fact]
    public void AveragePrimitives_PreservesNegativeZeroForEverySource()
    {
        Percentage[] values = [(Percentage)(-0f), (Percentage)(-0f)];

        Assert.True(float.IsNegative(ValueCollectionExtensions.AveragePrimitives<Percentage, float>(values)));
        Assert.True(float.IsNegative(values.AveragePrimitives<Percentage, float, double>()));
        Assert.True(float.IsNegative(values.ToList().AveragePrimitives<Percentage, float, double>()));
        Assert.True(float.IsNegative(values.Where(_ => true).AveragePrimitives<Percentage, float, double>()));
    }

    [Fact]
    public void AveragePrimitives_UsesCheckedArithmeticAndTruncatesTowardZero()
    {
        AddableInt32Value[] values = [(AddableInt32Value)int.MinValue, (AddableInt32Value)(-1)];

        Assert.Throws<OverflowException>(() => ValueCollectionExtensions.AveragePrimitives<AddableInt32Value, int>(values));
        Assert.Throws<OverflowException>(() => values.Where(_ => true).AveragePrimitives<AddableInt32Value, int, int>());
        Assert.Equal(-1_073_741_824, values.AveragePrimitives<AddableInt32Value, int, long>());
        Assert.Equal(-1_073_741_824, values.Where(_ => true).AveragePrimitives<AddableInt32Value, int, long>());
    }

    [Fact]
    public void AveragePrimitives_WithEmptySpan_ShouldThrowInvalidOperationException()
    {
        static void Average()
        {
            _ = ValueCollectionExtensions.AveragePrimitives<Percentage, float>(ReadOnlySpan<Percentage>.Empty);
        }

        _ = Assert.Throws<InvalidOperationException>(Average);
    }

    [Fact]
    public void AveragePrimitives_WithValues_ShouldReturnAverage()
    {
        var values = new[] { (Percentage)10f, (Percentage)20f };

        var average = ValueCollectionExtensions.AveragePrimitives<Percentage, float>(values);

        Assert.Equal(15f, average);
    }

    [Fact]
    public void AveragePrimitives_WithAccumulatorAndArray_ShouldAccumulateInAccumulator()
    {
        var values = new[]
        {
            (AddableInt32Value)int.MaxValue,
            (AddableInt32Value)int.MaxValue
        };

        var average = values.AveragePrimitives<AddableInt32Value, int, long>();

        Assert.Equal(int.MaxValue, average);
    }
    [Fact]
    public void Sum_GivesTheSameTotalForEverySource()
    {
        AddableInt32Value[] values = [(AddableInt32Value)5, (AddableInt32Value)(-7), (AddableInt32Value)4];
        var iterator = new CollectionConversionTests.CountingSource<AddableInt32Value>(values);

        Assert.Equal(2, values.SumPrimitives<AddableInt32Value, int>());
        Assert.Equal(2, values.ToList().SumPrimitives<AddableInt32Value, int>());
        Assert.Equal(2, ValueCollectionExtensions.SumPrimitives<AddableInt32Value, int>(values.AsSpan()));
        Assert.Equal(2, iterator.SumPrimitives<AddableInt32Value, int>());
        Assert.Equal((1, 3), (iterator.Enumerations, iterator.Reads));

        Assert.Equal((AddableInt32Value)2, values.Sum<AddableInt32Value, int>());
        Assert.Equal((AddableInt32Value)2, values.ToList().Sum<AddableInt32Value, int>());
        Assert.Equal((AddableInt32Value)2, ValueCollectionExtensions.Sum<AddableInt32Value, int>(values.AsSpan()));
        Assert.Equal((AddableInt32Value)2, iterator.Sum<AddableInt32Value, int>());
        Assert.Equal((2, 6), (iterator.Enumerations, iterator.Reads));
    }

    [Fact]
    public void Sum_ChecksForOverflowInTheUnderlyingType()
    {
        UInt16Value[] values = [(UInt16Value)ushort.MaxValue, (UInt16Value)1];

        Assert.Throws<OverflowException>(() => values.SumPrimitives<UInt16Value, ushort>());
        Assert.Throws<OverflowException>(() => values.ToList().SumPrimitives<UInt16Value, ushort>());
        Assert.Throws<OverflowException>(() => values.Where(_ => true).SumPrimitives<UInt16Value, ushort>());
        Assert.Throws<OverflowException>(() => ValueCollectionExtensions.SumPrimitives<UInt16Value, ushort>(values.AsSpan()));
        Assert.Throws<OverflowException>(() => values.Sum<UInt16Value, ushort>());

        // LINQ has no sum for ushort. It adds these as int.
        Assert.Equal(65_536, values.Sum(static v => (ushort)v));
    }

    [Fact]
    public void Sum_OfAnEmptySourceIsZero()
    {
        AddableInt32Value[] values = [];

        Assert.Equal(0, values.SumPrimitives<AddableInt32Value, int>());
        Assert.Equal(0, values.Where(_ => true).SumPrimitives<AddableInt32Value, int>());
        Assert.Equal(0, ValueCollectionExtensions.SumPrimitives<AddableInt32Value, int>(ReadOnlySpan<AddableInt32Value>.Empty));
        Assert.Equal((AddableInt32Value)0, values.Sum<AddableInt32Value, int>());
        Assert.Equal((AddableInt32Value)0, ValueCollectionExtensions.Sum<AddableInt32Value, int>(ReadOnlySpan<AddableInt32Value>.Empty));
    }

    [Fact]
    public void Sum_OfAnEmptySourceThrowsWhenTheTypeRejectsZero()
    {
        NonzeroBalance[] values = [];

        Assert.Equal(0, values.SumPrimitives<NonzeroBalance, int>());
        Assert.Throws<ArgumentOutOfRangeException>(() => values.Sum<NonzeroBalance, int>());
    }

    [Fact]
    public void Sum_ValidatesOnlyTheTotal()
    {
        NonzeroBalance[] values = [(NonzeroBalance)80, (NonzeroBalance)80, (NonzeroBalance)(-100)];

        Assert.Equal((NonzeroBalance)60, values.Sum<NonzeroBalance, int>());
        Assert.Throws<ArgumentOutOfRangeException>(() => values[0] + values[1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => values.Take(2).Sum<NonzeroBalance, int>());
        Assert.Equal(160, values.Take(2).SumPrimitives<NonzeroBalance, int>());
    }

    [Fact]
    public void Sum_RefusesANullSource()
    {
        IEnumerable<AddableInt32Value> missing = null!;

        Assert.Throws<ArgumentNullException>("source", () => missing.Sum<AddableInt32Value, int>());
        Assert.Throws<ArgumentNullException>("source", () => missing.SumPrimitives<AddableInt32Value, int>());

        // The static call takes the span overload, and a null array converts to an empty span.
        AddableInt32Value[] missingArray = null!;
        Assert.Equal(0, ValueCollectionExtensions.SumPrimitives<AddableInt32Value, int>(missingArray));
        Assert.Equal((AddableInt32Value)0, ValueCollectionExtensions.Sum<AddableInt32Value, int>(missingArray));

        NonzeroBalance[] missingBalances = null!;
        Assert.Equal(0, ValueCollectionExtensions.SumPrimitives<NonzeroBalance, int>(missingBalances));
        Assert.Throws<ArgumentOutOfRangeException>(() => ValueCollectionExtensions.Sum<NonzeroBalance, int>(missingBalances));
    }

    [Fact]
    public void SumPrimitives_RoundsEachStepToTheUnderlyingType()
    {
        // Floats near 64 are 2^-17 apart. Each 2^-18 is half of that and rounds away, but LINQ adds floats as doubles.
        var half = (Percentage)MathF.ScaleB(1, -18);
        Percentage[] values = [(Percentage)64, half, half];

        Assert.Equal(64f, values.SumPrimitives<Percentage, float>());
        Assert.Equal(64f + MathF.ScaleB(1, -17), values.Sum(static v => (float)v));
    }
}

[AddableValue(MaxSerializedCharLength = 4)]
internal readonly partial struct NonzeroBalance : IAddableValue<NonzeroBalance, int>
{
    public static bool IsValidValue(int value)
    {
        return value is >= -100 and <= 100 and not 0;
    }
}
