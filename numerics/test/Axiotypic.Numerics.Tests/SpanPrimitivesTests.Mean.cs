// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SpanPrimitivesTests
{
    [Fact]
    public void Mean_Span_Int32_Int32()
    {
        ReadOnlySpan<int> sequence = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
        var mean = SpanPrimitives.Mean<int, int>(sequence);
        Assert.Equal(5, mean);
    }

    [Fact]
    public void Mean_Span_Int32_Double()
    {
        ReadOnlySpan<int> sequence = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];
        var mean = SpanPrimitives.Mean<int, double>(sequence);
        Assert.Equal(5.5, mean);
    }
}
