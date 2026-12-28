// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics;

namespace Axiotypic.DataFrames;

public sealed class NumericsRegressionTests
{
    [Fact]
    public void Median_PropagatesNaNAndNa_AvoidsOverflow_AndValidatesArguments()
    {
        Assert.True(double.IsNaN(Stats.Median<double>([double.NaN, 1.0, 2.0])));
        Assert.True(Stats.Median<NaInt<int>>([NaInt<int>.Na, 1, 2]).IsNa);
        Assert.True(Stats.Median<NaFloat<double>>([1.0, NaFloat<double>.Na, 2.0]).IsNa);

        Assert.Equal((byte)200, Stats.Median<byte>([200, 200]));
        Assert.Equal(2_000_000_000, Stats.Median<int>([2_000_000_000, 2_000_000_000]));
        Assert.Equal(double.MaxValue, Stats.Median<double>([double.MaxValue, double.MaxValue]));
        Assert.Equal(decimal.MaxValue - 1, Stats.Median<decimal>([decimal.MaxValue - 2, decimal.MaxValue]));
        Assert.Equal(decimal.MinValue + 1, Stats.Median<decimal>([decimal.MinValue, decimal.MinValue + 2]));
        Assert.Equal(decimal.MaxValue, Stats.Median<decimal>([decimal.MaxValue, decimal.MaxValue]));
        Assert.Equal(decimal.MinValue, Stats.Median<decimal>([decimal.MinValue, decimal.MinValue]));
        const decimal SmallestPositiveDecimal = 0.0000000000000000000000000001m;
        Assert.Equal(SmallestPositiveDecimal, Stats.Median<decimal>([SmallestPositiveDecimal, SmallestPositiveDecimal]));
        Assert.Equal(0, Stats.Median<int>([-1, 2]));
        Assert.Equal(-2, Stats.Median<int>([-3, -1]));

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Stats.Median<int>([1, 2], (MedianMethod)99));
        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            int[] arr = [1, 2];
            _ = Stats.Median<int, int, IComparer<int>>(arr, null!);
        });
    }

    [Fact]
    public void SeriesCreate_WrapsArrayByReference()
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
        var options = DataFrameJsonSharedOptions.Reflected;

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

        foreach (var options in new[] { DataFrameJsonSharedOptions.Reflected, DataFrameJsonSharedOptions.SourceGenerated })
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

        foreach (var options in new[] { DataFrameJsonSharedOptions.Reflected, DataFrameJsonSharedOptions.SourceGenerated })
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
        _ = JsonSerializer.Serialize(Series.Create([1, 2]), DataFrameJsonSharedOptions.Reflected);
        Assert.True(DataFrameJsonSharedOptions.SourceGenerated.IsReadOnly);
        Assert.Same(DataFrameJsonSerializationContext.Default, DataFrameJsonSharedOptions.SourceGenerated.TypeInfoResolverChain[0]);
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
