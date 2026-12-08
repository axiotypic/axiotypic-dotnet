// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SeriesComparisonTests
{
    [Fact]
    public void GreaterThan_ReturnsTrue_Int32()
    {
        var v1 = Series.Create([2, 200, 4000, 30000]);
        var v2 = Series.Create([1, 100, 2000, 10000]);
        var result = v1.GreaterThan(v2);
        Assert.Equal([true, true, true, true], [.. result]);
    }

    [Fact]
    public void GreaterThan_ReturnsFalse_Int32()
    {
        var v1 = Series.Create([2, 200, 4000, 30000]);
        var v2 = Series.Create([3, 300, 5000, 40000]);
        var result = v1.GreaterThan(v2);
        Assert.Equal([false, false, false, false], [.. result]);
    }
}
