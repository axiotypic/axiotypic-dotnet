// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

public class ValueCollectionExtensionsTests
{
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
