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
}
