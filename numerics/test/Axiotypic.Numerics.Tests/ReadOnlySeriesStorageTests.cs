// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics;

public sealed class ReadOnlySeriesStorageTests
{
    private static void TestCreate<T>(T[] elements)
        where T : notnull, IEquatable<T>
    {
        var series = Series.Create(elements).AsReadOnly();

        Assert.NotNull(series);
        Assert.Equal(elements.Length, series.Length);
        Assert.Equivalent(elements, series.ToArray());
    }

    private static void TestSerializeDeserializeNumeric<T>(T[] elements, JsonSerializerOptions serializerOptions)
        where T : struct, INumber<T>
    {
        var series = Series.Create(elements).AsReadOnly();

        var json = JsonSerializer.Serialize(series, serializerOptions);

        Assert.NotNull(json);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        var deserialized = JsonSerializer.Deserialize<Series<T>>(json, serializerOptions);

        Assert.NotNull(deserialized);
        Assert.Equivalent(series, deserialized);
    }

    private static void TestSerializeDeserializeReadOnlyNumeric<T>(T[] elements, JsonSerializerOptions serializerOptions)
        where T : struct, INumber<T>
    {
        var series = Series.Create(elements).AsReadOnly();

        var json = JsonSerializer.Serialize(series, serializerOptions);

        Assert.NotNull(json);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlySeries<T>>(json, serializerOptions);

        Assert.NotNull(deserialized);
        Assert.Equivalent(series, deserialized);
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

    [Fact]
    public void SerializeDeserializeReflectedFloat()
    {
        TestSerializeDeserializeNumeric(
            [0.496f, 1.235f, 200.8469874f, -4682.169845f, 981635.123548715f],
            NumericsJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserializeReflectedFloatReadOnly()
    {
        TestSerializeDeserializeReadOnlyNumeric(
            [0.496f, 1.235f, 200.8469874f, -4682.169845f, 981635.123548715f],
            NumericsJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedFloat()
    {
        TestSerializeDeserializeNumeric(
            [0.496f, 1.235f, 200.8469874f, -4682.169845f, 981635.123548715f],
            NumericsJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedFloatReadOnly()
    {
        TestSerializeDeserializeReadOnlyNumeric(
            [0.496f, 1.235f, 200.8469874f, -4682.169845f, 981635.123548715f],
            NumericsJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserializeReflectedDate64()
    {
        var elements = Enumerable.Range(1, 20).Select(i => new DateTime64(i * 1000L * 60 * 60 * 24 * 365)).ToArray();
        TestSerializeDeserializeNumeric(elements, NumericsJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedDate64()
    {
        var elements = Enumerable.Range(1, 20).Select(i => new DateTime64(i * 1000L * 60 * 60 * 24 * 365)).ToArray();
        TestSerializeDeserializeNumeric(elements, NumericsJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void CreateWithKnownNumericTypeReturnsSeriesInt32()
    {
        var series = Series.Create([1, 2, 3, 4, 5]);
        var numSeries = Assert.IsType<Series<int>>(series);
        Assert.NotNull(numSeries);
    }

    [Fact]
    public void CreateWithKnownNumericTypeReturnsSeriesDouble()
    {
        var series = Series.Create([1.0, 2.84685, -0.000083, 4, 5]);
        var numSeries = Assert.IsType<Series<double>>(series);
        Assert.NotNull(numSeries);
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
    public void EqualityOperator_HandlesNullOperands()
    {
        var nullPair = new ReadOnlySeries<int>?[2];
        var nullSeries = nullPair[0];
        ReadOnlySeries<int>? series = [1, 2, 3];
        ReadOnlySeries<int>? same = [1, 2, 3];
        ReadOnlySeries<int>? different = [1, 2, 4];

        Assert.True(nullPair[0] == nullPair[1]);
        Assert.False(nullPair[0] != nullPair[1]);
        Assert.False(series == nullSeries);
        Assert.True(series != nullSeries);
        Assert.False(nullSeries == series);
        Assert.True(nullSeries != series);
        Assert.True(series == same);
        Assert.False(series == different);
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
        // Arrange
        var series = ReadOnlySeries.Create([1, 2, 3, 4, 5, 6]);

        // Act
        var json = JsonSerializer.Serialize(series);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        var deserializedSeries = JsonSerializer.Deserialize<ReadOnlySeries<int>>(json);

        // Assert
        Assert.NotNull(deserializedSeries);
        Assert.True(series.SequenceEqual(deserializedSeries));
    }
}
