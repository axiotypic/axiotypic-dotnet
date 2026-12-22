// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

public class ValueCollectionExtensionsTests
{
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
