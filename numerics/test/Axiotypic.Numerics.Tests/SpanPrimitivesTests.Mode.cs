// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SpanPrimitivesTests
{
    [Fact]
    public void Mode_LargeRepeatedSpan_ReturnsExpectedMode()
    {
        var values = new int[4096];
        Array.Fill(values, 7);
        values[0] = 1;
        values[1] = 2;

        Assert.Equal(7, SpanPrimitives.Mode<int>(values));
    }
}
