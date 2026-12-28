// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public class CoverageDataDataPointTests
{
    [Fact]
    public void Create_ReturnsThePoint()
    {
        var point = DataPoint.Create(1.5, -2.5);
        var point3D = DataPoint.Create(1, 2, 3);

        Assert.Equal(new DataPoint<double>(1.5, -2.5), point);
        Assert.Equal(1.5, point.X);
        Assert.Equal(-2.5, point.Y);
        Assert.Equal(new DataPoint3D<int>(1, 2, 3), point3D);
        Assert.Equal(3, point3D.Z);
    }

    [Fact]
    public void CreateRange_PairsTheCoordinatesByIndex()
    {
        int[] x = [1, 2, 3];
        var y = new List<int> { 10, 20, 30 };

        var points = DataPoint.CreateRange(x, y).ToArray();

        Assert.Equal([new DataPoint<int>(1, 10), new DataPoint<int>(2, 20), new DataPoint<int>(3, 30)], points);
    }

    [Fact]
    public void CreateRange_3D_CombinesTheCoordinatesByIndex()
    {
        double[] x = [1, 2];
        double[] y = [10, 20];
        double[] z = [100, 200];

        var points = DataPoint.CreateRange(x, y, z).ToArray();

        Assert.Equal([new DataPoint3D<double>(1, 10, 100), new DataPoint3D<double>(2, 20, 200)], points);
    }

    [Fact]
    public void CreateRange_OfNoCoordinates_IsEmpty()
    {
        int[] none = [];

        Assert.Empty(DataPoint.CreateRange(none, none));
        Assert.Empty(DataPoint.CreateRange(none, none, none));
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(3, 2)]
    [InlineData(0, 1)]
    public void CreateRange_WithDifferentNumbersOfCoordinates_ThrowsNumericsArgumentException(int x, int y)
    {
        var ex = Assert.Throws<NumericsArgumentException>(() => DataPoint.CreateRange(new int[x], new int[y]).ToArray());

        Assert.Equal("Collections must be the same length.", ex.Message);
    }

    [Theory]
    [InlineData(2, 3, 2)]
    [InlineData(2, 2, 3)]
    [InlineData(3, 2, 2)]
    public void CreateRange_3D_WithDifferentNumbersOfCoordinates_ThrowsNumericsArgumentException(int x, int y, int z)
    {
        var ex = Assert.Throws<NumericsArgumentException>(
            () => DataPoint.CreateRange(new int[x], new int[y], new int[z]).ToArray());

        Assert.Equal("Collections must be the same length.", ex.Message);
    }

    [Fact]
    public void CreateRange_WithInvalidCoordinates_ThrowsBeforeItIsEnumerated()
    {
        int[] one = [1];
        int[] two = [1, 2];

        _ = Assert.Throws<NumericsArgumentException>(() => DataPoint.CreateRange(one, two));
        _ = Assert.Throws<NumericsArgumentException>(() => DataPoint.CreateRange(one, one, two));
        _ = Assert.Throws<ArgumentNullException>(() => DataPoint.CreateRange(null!, one));
        _ = Assert.Throws<ArgumentNullException>(() => DataPoint.CreateRange(one, one, null!));
    }

    [Fact]
    public void CreateRange_WithNullCoordinates_ThrowsArgumentNullException()
    {
        int[] values = [1];

        _ = Assert.Throws<ArgumentNullException>(() => DataPoint.CreateRange(null!, values).ToArray());
        _ = Assert.Throws<ArgumentNullException>(() => DataPoint.CreateRange(values, null!).ToArray());
        _ = Assert.Throws<ArgumentNullException>(() => DataPoint.CreateRange(null!, values, values).ToArray());
        _ = Assert.Throws<ArgumentNullException>(() => DataPoint.CreateRange(values, null!, values).ToArray());
        _ = Assert.Throws<ArgumentNullException>(() => DataPoint.CreateRange(values, values, null!).ToArray());
    }
}
