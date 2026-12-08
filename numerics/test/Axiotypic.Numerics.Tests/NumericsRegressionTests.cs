// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics;

public sealed class NumericsRegressionTests
{
    [Fact]
    public void Median_PropagatesNaNAndNa_AvoidsOverflow_AndValidatesArguments()
    {
        Assert.True(double.IsNaN(SpanPrimitives.Median<double>([double.NaN, 1.0, 2.0])));
        Assert.True(SpanPrimitives.Median<NaInt<int>>([NaInt<int>.Na, 1, 2]).IsNa);
        Assert.True(SpanPrimitives.Median<NaFloat<double>>([1.0, NaFloat<double>.Na, 2.0]).IsNa);

        Assert.Equal((byte)200, SpanPrimitives.Median<byte>([200, 200]));
        Assert.Equal(2_000_000_000, SpanPrimitives.Median<int>([2_000_000_000, 2_000_000_000]));
        Assert.Equal(double.MaxValue, SpanPrimitives.Median<double>([double.MaxValue, double.MaxValue]));
        Assert.Equal(decimal.MaxValue - 1, SpanPrimitives.Median<decimal>([decimal.MaxValue - 2, decimal.MaxValue]));
        Assert.Equal(decimal.MinValue + 1, SpanPrimitives.Median<decimal>([decimal.MinValue, decimal.MinValue + 2]));
        Assert.Equal(decimal.MaxValue, SpanPrimitives.Median<decimal>([decimal.MaxValue, decimal.MaxValue]));
        Assert.Equal(decimal.MinValue, SpanPrimitives.Median<decimal>([decimal.MinValue, decimal.MinValue]));
        const decimal SmallestPositiveDecimal = 0.0000000000000000000000000001m;
        Assert.Equal(SmallestPositiveDecimal, SpanPrimitives.Median<decimal>([SmallestPositiveDecimal, SmallestPositiveDecimal]));
        Assert.Equal(0, SpanPrimitives.Median<int>([-1, 2]));
        Assert.Equal(-2, SpanPrimitives.Median<int>([-3, -1]));

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => SpanPrimitives.Median<int>([1, 2], (MedianMethod)99));
        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            int[] arr = [1, 2];
            _ = SpanPrimitives.Median<int, int, IComparer<int>>(arr, null!);
        });
    }

    [Fact]
    public void SeriesCreate_WrapsArrayByReference_AndCachesReadOnlySeries()
    {
        int[] backing = [10, 20, 30];
        var series = Series.Create(backing, "shared");
        backing[1] = 99;
        Assert.Equal(99, series[1]);
    }

    [Fact]
    public void ValueLabelCollection_RejectsDuplicatesAndDefaultLabelEagerly()
    {
        _ = Assert.Throws<ArgumentException>(() => new ValueLabelCollection<int>([new(1, "One"), new(1, "Uno")]));
        _ = Assert.Throws<ArgumentException>(() => new ValueLabelCollection<int>([new(1, "Same"), new(2, "Same")]));
        _ = Assert.Throws<ArgumentNullException>(() => new ValueLabelCollection<int>([default]));
    }

    [Fact]
    public void ConcreteValueLabelCollections_WriteThePublishedArrayShape()
    {
        const string PublishedJson = """[{"value":1,"label":"One"},{"value":2,"label":"Two"}]""";
        var options = NumericsJsonSharedOptions.Reflected;

        var labels = JsonSerializer.Deserialize<ValueLabelCollection<int>>(PublishedJson, options);
        Assert.NotNull(labels);
        Assert.Equal("One", labels[1]);
        Assert.Equal("Two", labels[2]);
        Assert.Equal(PublishedJson, JsonSerializer.Serialize(labels, options));
        Assert.Equal(PublishedJson, JsonSerializer.Serialize(labels.AsReadOnly(), options));
    }

    [Fact]
    public void TypeErasedValueLabelCollections_RoundTripTheirTaggedShape()
    {
        const string PublishedJson = """{"d":"int32","l":1,"v":{"One":1}}""";

        foreach (var options in new[] { NumericsJsonSharedOptions.Reflected, NumericsJsonSharedOptions.SourceGenerated })
        {
            var mutable = Assert.IsType<ValueLabelCollection<int>>(
                JsonSerializer.Deserialize<ValueLabelCollection>(PublishedJson, options));
            var readOnly = Assert.IsType<ReadOnlyValueLabelCollection<int>>(
                JsonSerializer.Deserialize<ReadOnlyValueLabelCollection>(PublishedJson, options));

            Assert.Equal("One", mutable[1]);
            Assert.Equal("One", readOnly[1]);
            Assert.Equal(PublishedJson, JsonSerializer.Serialize<ValueLabelCollection>(mutable, options));
            Assert.Equal(PublishedJson, JsonSerializer.Serialize<ReadOnlyValueLabelCollection>(readOnly, options));
        }
    }

    [Fact]
    public void ReadOnlyDataFrameJsonConverter_PreservesNullColumnNames()
    {
        var col0 = ReadOnlySeries.Create([1, 2], name: null);
        var col1 = ReadOnlySeries.Create(["a", "b"], name: "named");
        var frame = new ReadOnlyDataFrame([col0, col1], "test");

        foreach (var options in new[] { NumericsJsonSharedOptions.Reflected, NumericsJsonSharedOptions.SourceGenerated })
        {
            var json = JsonSerializer.Serialize(frame, options);
            var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options);
            Assert.NotNull(deserialized);
            Assert.Null(deserialized[0].Name);
            Assert.Equal("named", deserialized[1].Name);
        }
    }

    [Fact]
    public void CategorySetJsonReader_RejectsDuplicateValues()
    {
        const string jsonWithoutLength = "{\"d\":\"int32\",\"v\":[1,1]}";
        const string jsonPostLength = "{\"d\":\"int32\",\"v\":[1,1],\"l\":1}";

        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(jsonWithoutLength));
            _ = reader.Read();
            _ = CategorySetJsonReader.Read(ref reader);
        });

        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(jsonPostLength));
            _ = reader.Read();
            _ = CategorySetJsonReader.Read(ref reader);
        });
    }

    [Fact]
    public void NumericsJsonSharedOptions_SourceGeneratedHasContextFirst_EvenAfterReflectedUse()
    {
        _ = JsonSerializer.Serialize(Series.Create([1, 2]), NumericsJsonSharedOptions.Reflected);
        Assert.True(NumericsJsonSharedOptions.SourceGenerated.IsReadOnly);
        Assert.Same(NumericsJsonSerializationContext.Default, NumericsJsonSharedOptions.SourceGenerated.TypeInfoResolverChain[0]);
    }

    [Fact]
    public void DefaultRowCollections_AndNegativeMatrixDimensions_BehaveSafely()
    {
        Assert.Empty(default(DataFrameRowCollection));
        Assert.Empty(default(ReadOnlyDataFrameRowCollection));

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new ReadOnlyNumericMatrix<int>(-2, -3));

        var zeroes = ReadOnlySeries.CreateZeroes<int>(3);
        var ones = ReadOnlySeries.CreateOnes<int>(3);
        Assert.Equal([0, 0, 0], zeroes.AsReadOnlySpan().ToArray());
        Assert.Equal([1, 1, 1], ones.AsReadOnlySpan().ToArray());
        Assert.Equal(zeroes, ReadOnlySeries.CreateZeroes<int>(3, default));
        Assert.Equal(ones, ReadOnlySeries.CreateOnes<int>(3, default));
        Assert.Equal("named", ReadOnlySeries.CreateZeroes<int>(3, name: "named").Name);
    }
}
