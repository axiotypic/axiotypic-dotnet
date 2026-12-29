// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Numerics;

/// <summary>
/// The equality kernels of the span layer, which the series layer calls and which are the only
/// way to write an equality mask into a caller's buffer.
/// </summary>
public sealed class SpanEqualsCoverageTests
{
    [Fact]
    public void Equals_SpanSpan_WritesTheMaskToTheDestination()
    {
        var destination = new bool[4];

        SpanPrimitives.Equals<int>([1, 2, 3, 4], [1, 5, 3, 0], destination);

        Assert.Equal([true, false, true, false], destination);
    }

    [Fact]
    public void Equals_SpanScalar_WritesTheMaskToTheDestination()
    {
        bool[] destination = [true, true, true, true];

        SpanPrimitives.Equals(new ReadOnlySpan<int>([7, 2, 7, 4]), 7, destination);

        Assert.Equal([true, false, true, false], destination);
    }

    [Fact]
    public void Equals_UsesTheOperator_SoNaNIsNotEqualToItself()
    {
        var destination = new bool[3];

        SpanPrimitives.Equals<double>([double.NaN, 1.0, 2.0], [double.NaN, 1.0, 3.0], destination);
        Assert.Equal([false, true, false], destination);

        SpanPrimitives.Equals(new ReadOnlySpan<double>([double.NaN, 1.0, 2.0]), double.NaN, destination);
        Assert.Equal([false, false, false], destination);
    }

    [Fact]
    public void Equals_OfEmptySpans_DoesNotThrow()
    {
        SpanPrimitives.Equals<int>([], [], []);
        SpanPrimitives.Equals(ReadOnlySpan<int>.Empty, 1, []);
    }

    [Fact]
    public void Equals_RejectsSpansOfDifferentLengths()
    {
        int[] three = [1, 2, 3];
        int[] two = [1, 2];

        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.Equals<int>(three, two, new bool[3]));
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.Equals<int>(two, three, new bool[3]));
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.Equals<int>(three, three, new bool[2]));
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.Equals<int>(three, three, new bool[4]));
        _ = Assert.Throws<NumericsArgumentException>(
            () => SpanPrimitives.Equals(new ReadOnlySpan<int>(three), 1, new bool[2]));
        _ = Assert.Throws<NumericsArgumentException>(
            () => SpanPrimitives.Equals(new ReadOnlySpan<int>(three), 1, new bool[4]));
    }

    [Fact]
    public void EqualsAll_SpanSpan()
    {
        Assert.True(SpanPrimitives.EqualsAll<int>([1, 2, 3], [1, 2, 3]));
        Assert.False(SpanPrimitives.EqualsAll<int>([1, 2, 3], [0, 2, 3]));
        Assert.False(SpanPrimitives.EqualsAll<int>([1, 2, 3], [1, 2, 0]));
        Assert.True(SpanPrimitives.EqualsAll<int>([], []));
    }

    [Fact]
    public void EqualsAll_SpanScalar()
    {
        Assert.True(SpanPrimitives.EqualsAll<int>([5, 5, 5], 5));
        Assert.False(SpanPrimitives.EqualsAll<int>([4, 5, 5], 5));
        Assert.False(SpanPrimitives.EqualsAll<int>([5, 5, 4], 5));
        Assert.True(SpanPrimitives.EqualsAll<int>([], 5));
        Assert.False(SpanPrimitives.EqualsAll<double>([double.NaN], double.NaN));
    }

    [Fact]
    public void EqualsAny_SpanSpan()
    {
        Assert.True(SpanPrimitives.EqualsAny<int>([1, 2, 3], [1, 0, 0]));
        Assert.True(SpanPrimitives.EqualsAny<int>([1, 2, 3], [0, 0, 3]));
        Assert.False(SpanPrimitives.EqualsAny<int>([1, 2, 3], [3, 1, 2]));
        Assert.False(SpanPrimitives.EqualsAny<int>([], []));
    }

    [Fact]
    public void EqualsAny_SpanScalar()
    {
        Assert.True(SpanPrimitives.EqualsAny<int>([1, 2, 3], 1));
        Assert.True(SpanPrimitives.EqualsAny<int>([1, 2, 3], 3));
        Assert.False(SpanPrimitives.EqualsAny<int>([1, 2, 3], 4));
        Assert.False(SpanPrimitives.EqualsAny<int>([], 4));
    }

    [Fact]
    public void EqualsAllAndAny_RejectSpansOfDifferentLengths()
    {
        int[] three = [1, 2, 3];
        int[] two = [1, 2];

        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.EqualsAll<int>(three, two));
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.EqualsAll<int>(two, three));
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.EqualsAny<int>(three, two));
        _ = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.EqualsAny<int>(two, three));
    }

    [Fact]
    [Obsolete("Calls the reserved object overloads, which compile only in an obsolete context.")]
    public void Equals_ObjectOverloads_AreReservedAndNotSupported()
    {
        // The overloads hide object.Equals(object, object) so that a call with the wrong argument
        // types is a compile error instead of a reference comparison.
        _ = Assert.Throws<NotSupportedException>(() => SpanPrimitives.Equals(new object(), new object()));
        _ = Assert.Throws<NotSupportedException>(() => SeriesPrimitives.Equals(new object(), new object()));
    }
}
