// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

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

public class CoverageDataDataPointCollectionExtensionsTests
{
    private static readonly DataPoint<int>[] s_points = [new(1, 4), new(2, 5), new(3, 6)];

    [Fact]
    public void ToMemory_CopiesThePointsInOrder()
    {
        var source = new List<DataPoint<int>>(s_points);

        var memory = source.ToMemory();
        source[0] = new(100, 100);

        Assert.Equal(s_points, memory.ToArray());
    }

    [Fact]
    public void ToMemory_OfALazySequence_EnumeratesItOnce()
    {
        var enumerations = 0;

        IEnumerable<DataPoint<double>> Source()
        {
            enumerations++;
            yield return new DataPoint<double>(1.5, 2.5);
            yield return new DataPoint<double>(3.5, 4.5);
        }

        var memory = Source().ToMemory();

        Assert.Equal(1, enumerations);
        Assert.Equal([new DataPoint<double>(1.5, 2.5), new DataPoint<double>(3.5, 4.5)], memory.ToArray());
    }

    [Fact]
    public void ToMemory_OfNoPoints_IsEmpty()
    {
        Assert.True(Array.Empty<DataPoint<int>>().ToMemory().IsEmpty);
        Assert.True(Enumerable.Empty<DataPoint<int>>().ToMemory().IsEmpty);
    }

    [Fact]
    public void ToMemory_OfManyPoints_KeepsEveryPoint()
    {
        var source = Enumerable.Range(0, 5000).Select(static i => new DataPoint<int>(i, -i));

        var memory = source.ToMemory();

        Assert.Equal(5000, memory.Length);
        Assert.Equal(new DataPoint<int>(0, 0), memory.Span[0]);
        Assert.Equal(new DataPoint<int>(4999, -4999), memory.Span[4999]);
    }

    [Fact]
    public void NullSource_ThrowsArgumentNullException()
    {
        IEnumerable<DataPoint<int>> source = null!;

        _ = Assert.Throws<ArgumentNullException>(() => source.ToMemory());
        _ = Assert.Throws<ArgumentNullException>(() => source.ToTensor());
        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            _ = source.ToTensorSpan();
        });
    }

    [Fact]
    public void ToTensor_OfACollectionThatIsOnlyReadOnly_HasOneRowPerPoint()
    {
        // A queue is an IReadOnlyCollection<T> but not an ICollection<T>.
        var source = new Queue<DataPoint<int>>(s_points);

        var tensor = source.ToTensor();

        Assert.Equal([3, 2], tensor.Lengths.ToArray());
        var flat = new int[6];
        tensor.FlattenTo(flat);
        Assert.Equal([1, 4, 2, 5, 3, 6], flat);
    }

    [Fact]
    public void ToTensorSpan_OfACollectionThatIsOnlyReadOnly_HasOneRowPerPoint()
    {
        var source = new Queue<DataPoint<int>>(s_points);

        var span = source.ToTensorSpan();

        Assert.Equal([3, 2], span.Lengths.ToArray());
        var flat = new int[6];
        span.FlattenTo(flat);
        Assert.Equal([1, 4, 2, 5, 3, 6], flat);
    }

    [Fact]
    public void ToTensor_OfAnEmptyReadOnlyCollection_HasNoRows()
    {
        var tensor = new Queue<DataPoint<double>>().ToTensor();

        Assert.Equal([0, 2], tensor.Lengths.ToArray());
        Assert.Equal(0, tensor.FlattenedLength);
    }

    [Fact]
    public void ToTensorSpan_OfManyLazyPoints_GrowsPastItsInitialCapacity()
    {
        var source = Enumerable.Range(0, 1000).Select(static i => new DataPoint<int>(i, i * 2));

        var span = source.ToTensorSpan();

        Assert.Equal([1000, 2], span.Lengths.ToArray());
        Assert.Equal(999, span[999, 0]);
        Assert.Equal(1998, span[999, 1]);
    }
}
