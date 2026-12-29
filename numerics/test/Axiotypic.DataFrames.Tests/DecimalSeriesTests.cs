// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Statistics;

namespace Axiotypic.DataFrames;

public sealed class DecimalSeriesTests
{
    private const decimal Next = 1.0000000000000001m;
    private const decimal Sum = 2.0000000000000001m;
    private const decimal Mean = 1.00000000000000005m;

    [Fact]
    public void DecimalAppendsANumericTagAndHasNoMissingSentinel()
    {
        Assert.Equal(37, (byte)SeriesDataType.NaUInt128);
        Assert.Equal(38, (byte)SeriesDataType.Decimal);
        Assert.Equal("\"decimal\"", JsonSerializer.Serialize(SeriesDataType.Decimal));
        Assert.Equal(39, (byte)SeriesDataType.NaDecimal);
        Assert.Equal("\"na_decimal\"", JsonSerializer.Serialize(SeriesDataType.NaDecimal));
        Assert.True(Series<NaValue<decimal>>.IsSupported);
        Assert.True(ReadOnlySeries<NaValue<decimal>>.IsSupported);
        Assert.Empty(ReadOnlySeries<decimal>.Empty);
        Assert.Equal(0m, Series.CreateZeroes<decimal>(1)[0]);
        Assert.Equal(1m, ReadOnlySeries.CreateOnes<decimal>(1)[0]);
    }

    [Theory]
    [InlineData("\"cat\":{\"d\":\"decimal\",\"l\":1,\"v\":[1.00000000000000000000000000001]}")]
    [InlineData("\"lbl\":{\"d\":\"decimal\",\"l\":1,\"v\":{\"one\":1.00000000000000000000000000001}}")]
    [InlineData("\"cat\":{\"d\":\"decimal\",\"l\":2,\"v\":[1,1.00]}")]
    [InlineData("\"lbl\":{\"d\":\"decimal\",\"l\":2,\"v\":{\"one\":1,\"same\":1.00}}")]
    public void MetadataRejectsInexactAndDuplicateValues(string metadata)
    {
        var json = Vector("1")[..^1] + "," + metadata + "}";
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, DataFrameJsonSharedOptions.SourceGenerated));
    }

    [Fact]
    public void ArraysAndViewsShareStorageAndSpansCopy()
    {
        decimal[] values = [1m, Next];
        var wrapped = Series.Create(values);
        var readOnly = ReadOnlySeries.Create(values);
        var slice = wrapped.AsReadOnly().Slice(1, 1);
        var copy = Series.Create((ReadOnlySpan<decimal>)values);
        var snapshot = ReadOnlySeries.Create((ReadOnlySpan<decimal>)values);
        Assert.Equal(wrapped, copy);
        Assert.Equal(readOnly, snapshot);

        wrapped.Slice(1, 1)[0] = decimal.MinValue;
        Assert.Equal(decimal.MinValue, values[1]);
        Assert.Equal(decimal.MinValue, readOnly[1]);
        Assert.Equal(decimal.MinValue, slice[0]);
        Assert.Equal(Next, copy[1]);
        Assert.Equal(Next, snapshot[1]);
    }

    [Fact]
    public void CellsCategoriesAndLabelsCompareByValueAcrossScales()
    {
        SeriesValue one = 1m;
        var scaled = SeriesValue.FromValue(1.00m);
        Assert.Equal(one, scaled);
        Assert.Equal(one.GetHashCode(), scaled.GetHashCode());
        Assert.Equal(1m, (decimal)scaled);
        Assert.NotEqual(one, SeriesValue.FromDecimal(Next));
        _ = Assert.Throws<InvalidOperationException>(() => (decimal)SeriesValue.FromValue(1d));

        var values = Series.Create(new[] { 1m, Next }, categories: new CategorySet<decimal>(new[] { 1.00m, Next }));
        values.ValueLabels.Add(1.0m, "one");
        Assert.Contains(1m, (ISet<decimal>)values.Categories);
        Assert.Equal("one", values.ValueLabels[1.00m]);
    }

    [Fact]
    public void ReductionsPreserveDecimalPrecisionAndOverflow()
    {
        var values = Series.Create(new[] { 1m, Next });
        Assert.Equal(Sum, values.SumChecked());
        Assert.Equal(Mean, values.Mean());
        Assert.Equal(Mean, values.AsReadOnly().Median());
        Assert.Equal(1m, values.Min());
        Assert.Equal(Next, values.Max());
        Assert.Equal(1.5, Series.Create([1m, 3m]).Quantile<decimal, double>(0.25));

        var strided = new ReadOnlyTensorSpan<decimal>(new[] { 1m, 0m, Next }, 0, [2], [2]);
        Assert.Equal(Mean, Stats.Mean(strided));
        Assert.Equal(Mean, Stats.Median(strided));

        var overflow = Series.Create(new[] { decimal.MaxValue, 1m });
        _ = Assert.Throws<OverflowException>(() => overflow.SumChecked());
        _ = Assert.Throws<OverflowException>(() => overflow.Mean());
        _ = Assert.Throws<OverflowException>(() => overflow.SumChecked<decimal, int>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FrameRoundTripsTypedAndErasedCellsWithMetadata(bool generated)
    {
        var options = generated ? DataFrameJsonSharedOptions.SourceGenerated : DataFrameJsonSharedOptions.Reflected;
        decimal[] data = [1m, Next, decimal.MinValue, decimal.MaxValue];
        var column = Series.Create(data, "amount", new CategorySet<decimal>(data));
        column.ValueLabels.Add(Next, "next");
        DataFrame frame = [column];
        var json = JsonSerializer.Serialize(frame, options);
        Assert.Contains("1.0000000000000001", json, StringComparison.Ordinal);
        var mutable = JsonSerializer.Deserialize<DataFrame>(json, options)!;
        var readOnly = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options)!;
        var restored = Assert.IsType<Series<decimal>>(mutable[0]);
        Assert.Equal(column, restored);
        Assert.Equal("next", restored.ValueLabels[Next]);
        Assert.Contains(Next, (ISet<decimal>)restored.Categories);
        Assert.Equal(Next, mutable.Rows[1][0].ToDecimal());
        Assert.Equal(Next, readOnly.Rows[1][0].ToDecimal());
        Assert.Equal(decimal.MinValue, (decimal)readOnly.Rows[2][0]);
        Assert.Equal(decimal.MaxValue, (decimal)mutable.Rows[3][0]);
        Assert.Equal(Mean, restored.Slice(0, 2).Mean());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SeriesJsonPreservesDecimalScale(bool generated)
    {
        var options = generated ? DataFrameJsonSharedOptions.SourceGenerated : DataFrameJsonSharedOptions.Reflected;
        decimal[] values = [12.50m, 0.10m, 0.000m, -123.4000m];
        var json = JsonSerializer.Serialize(Series.Create(values), options);
        var restored = JsonSerializer.Deserialize<Series<decimal>>(json, options)!;

        for (int i = 0; i < values.Length; i++)
        {
            Assert.Equal(values[i], restored[i]);
            Assert.Equal(values[i].Scale, restored[i].Scale);
        }

        Assert.Equal(json, JsonSerializer.Serialize(restored, options));
    }

    private static string Vector(string number) =>
        "{\"vec\":{\"d\":\"decimal\",\"l\":1,\"v\":[" + number + "]}}";

    [Theory]
    [InlineData("1e-29")]
    [InlineData("1e9999999999999")]
    [InlineData("-1e-9999999999999")]
    [InlineData("1.00000000000000000000000000001")]
    [InlineData("79228162514264337593543950335.1")]
    [InlineData("-79228162514264337593543950336")]
    [InlineData("7.9228162514264337593543950336")]
    [InlineData("\"1\"")]
    [InlineData("\"NaN\"")]
    [InlineData("null")]
    public void InvalidOrInexactNumbersAreRejected(string number)
    {
        var json = Vector(number);
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series<decimal>>(json, DataFrameJsonSharedOptions.SourceGenerated));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, DataFrameJsonSharedOptions.Reflected));
    }

    [Fact]
    public void ExactExponentsAndRedundantZeroesAreAccepted()
    {
        static decimal Parse(string token) =>
            JsonSerializer.Deserialize<ReadOnlySeries<decimal>>(Vector(token), DataFrameJsonSharedOptions.SourceGenerated)![0];

        Assert.Equal(decimal.MaxValue, Parse("7922816251426433759354395033500e-2"));
        Assert.Equal(decimal.MinValue, Parse("-7.9228162514264337593543950335E+28"));
        Assert.Equal(1e-28m, Parse("10e-29"));
        var padded = Parse("1.0000000000000001" + new string('0', 100));
        Assert.Equal(Next, padded);
        Assert.Equal(28, padded.Scale);
        Assert.Equal(decimal.MaxValue, Parse("79228162514264337593543950335.0"));

        // One of the three written places fits before the coefficient exceeds 96 bits.
        var large = Parse("7922816251426433759354395033.000");
        Assert.Equal(7922816251426433759354395033m, large);
        Assert.Equal(1, large.Scale);
        Assert.Equal(2, Parse("1200e-2").Scale);
        Assert.Equal(2, Parse("12.3400e+2").Scale);
        var zero = Parse("-0.00e99999999999999999");
        Assert.Equal(0m, zero);
        Assert.Equal(0, zero.Scale);
        Assert.Equal(28, Parse("0e-99999999999999999").Scale);
    }

    [Fact]
    public void SegmentedNumberTokensDoNotPassThroughDouble()
    {
        var first = new Segment("100000000"u8.ToArray());
        var last = first.Append("00000001e-16"u8.ToArray());
        var reader = new Utf8JsonReader(new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));
        Assert.True(reader.Read());
        Assert.True(reader.HasValueSequence);
        Assert.Equal(Next, SeriesJsonScalar.ReadNumber<decimal>(ref reader));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADecimalSplitAcrossBuffersMustStillBeExact(bool generated)
    {
        var options = generated ? DataFrameJsonSharedOptions.SourceGenerated : DataFrameJsonSharedOptions.Reflected;
        Assert.Equal(Next, Read("000000000000001"));
        _ = Assert.Throws<JsonException>(() => Read("0000000000000000000000000001"));

        decimal Read(string tail)
        {
            var first = new Segment("""{"vec":{"d":"na_decimal","l":1,"v":[1.0"""u8.ToArray());
            var last = first.Append(System.Text.Encoding.UTF8.GetBytes(tail + "]}}"));
            var reader = new Utf8JsonReader(new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));
            return JsonSerializer.Deserialize<Series<NaValue<decimal>>>(ref reader, options)![0].Value;
        }
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(byte[] bytes) => Memory = bytes;

        public Segment Append(byte[] bytes)
        {
            var next = new Segment(bytes) { RunningIndex = RunningIndex + Memory.Length };
            Next = next;
            return next;
        }
    }
}
