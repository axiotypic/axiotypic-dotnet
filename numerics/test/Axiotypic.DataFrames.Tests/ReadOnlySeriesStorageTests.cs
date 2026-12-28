// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames;

public sealed class ReadOnlySeriesStorageTests
{
    private static void TestCreate<T>(T[] elements)
        where T : notnull, IEquatable<T>
    {
        var series = Series.Create(elements).AsReadOnly();

        Assert.NotNull(series);
        Assert.Equal(elements.Length, series.Length);
        Assert.Equal(elements, series.ToArray());
    }

    private static void AssertRoundTrips<T>(T[] elements, JsonSerializerOptions options)
        where T : struct, INumber<T>
    {
        var series = Series.Create(elements).AsReadOnly();
        var json = JsonSerializer.Serialize(series, options);
        RoundTrip.AssertSeries(series, JsonSerializer.Deserialize<Series<T>>(json, options));
        RoundTrip.AssertSeries(series, JsonSerializer.Deserialize<ReadOnlySeries<T>>(json, options));
    }

    [Fact]
    public void Create_Char()
    {
        TestCreate(['a', 'b', 'c', 'd', 'e']);
    }

    [Fact]
    public void CreateString()
    {
        TestCreate(["one", "two", "three", "four", "five"]);
    }

    [Fact]
    public void CreateInt32()
    {
        TestCreate([0, 1, 2, 3, 4]);
    }

    [Fact]
    public void CreateFloat()
    {
        TestCreate([0.496f, 1.235f, 200.8469874f, -4682.169845f, 981635.123548715f]);
    }

    [Fact]
    public void CreateDouble()
    {
        TestCreate([0.496, 1.235, 200.8469874, -4682.169845, 981635.123548715]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NumericSeriesRoundTripAsMutableAndReadOnly(bool generated)
    {
        var options = generated ? DataFrameJsonSharedOptions.SourceGenerated : DataFrameJsonSharedOptions.Reflected;
        AssertRoundTrips([0.496f, 1.235f, 200.8469874f, -4682.169845f, 981635.123548715f], options);
        var dates = Enumerable.Range(1, 20).Select(i => new DateTime64(i * 365L * 86_400_000)).ToArray();
        AssertRoundTrips(dates, options);
    }

    [Fact]
    public void Init()
    {
        ReadOnlySeries<int> v1 = [1, 2, 3, 4, 5, 6];
        var v2 = ReadOnlySeries.Create([1, 2, 3, 4, 5, 6]);

        Assert.Equal(6, v1.Length);
        Assert.Equal(6, v2.Length);

        Assert.True(v1.AsReadOnlySpan().SequenceEqual(v2.AsReadOnlySpan()));
    }

    [Fact]
    public void EqualsObject_ReadOnlySeriesWithSameData_ReturnsTrue()
    {
        ReadOnlySeries<int> a = [1, 2, 3];
        ReadOnlySeries<int> b = [1, 2, 3];

        Assert.True(a.Equals((object)b));
    }

    [Fact]
    public void JsonRoundtrip()
    {
        var series = ReadOnlySeries.Create([1, 2, 3, 4, 5, 6]);
        var json = JsonSerializer.Serialize(series);
        RoundTrip.AssertSeries(series, JsonSerializer.Deserialize<ReadOnlySeries<int>>(json));
    }
}
