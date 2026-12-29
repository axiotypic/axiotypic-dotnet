// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames;

public sealed class NaDecimalSeriesTests
{
    [Fact]
    public void AViewSharesThePresenceFlagAndACopyKeepsItsOwnValues()
    {
        NaValue<decimal>[] data = [0m, default, 12.50m];
        var column = Series.Wrap(data);
        var view = ReadOnlySeries.Create(data).Slice(1, 2);
        var copy = column.CopySlice(1, 2);
        var snapshot = view.CopySlice(0, 2);

        column[1] = 0m;
        data[2] = NaValue<decimal>.Na;

        Assert.Equal(0m, view[0].Value);
        Assert.True(view[1].IsNa);
        Assert.True(copy[0].IsNa);
        Assert.True(snapshot[0].IsNa);
        Assert.Equal(12.50m, copy[1].Value);
        Assert.Equal(2, snapshot[1].Value.Scale);
    }

    [Fact]
    public void CellsDistinguishTheTagAndPresenceButCompareEqualDecimalsAcrossScales()
    {
        SeriesValue missing = NaValue<decimal>.Na;
        SeriesValue zero = SeriesValue.FromNaDecimal(0m);
        var negativeZero = SeriesValue.FromNaDecimal(decimal.Negate(0.00m));
        SeriesValue one = SeriesValue.FromNaDecimal(1m);
        var scaled = SeriesValue.FromValue<NaValue<decimal>>(1.00m);

        Assert.NotEqual(missing, zero);
        Assert.Equal(zero, negativeZero);
        Assert.True(decimal.IsNegative(negativeZero.ToNaDecimal().Value));
        Assert.Equal(2, negativeZero.ToNaDecimal().Value.Scale);
        Assert.NotEqual(one, SeriesValue.FromDecimal(1m));
        Assert.Equal(one, scaled);
        Assert.Equal(one.GetHashCode(), scaled.GetHashCode());
        Assert.Equal(2, scaled.ToNaDecimal().Value.Scale);
        _ = Assert.Throws<InvalidOperationException>(() => one.ToDecimal());
        _ = Assert.Throws<InvalidOperationException>(() => missing.ToDecimal());
        _ = Assert.Throws<InvalidOperationException>(() => SeriesValue.FromDecimal(1m).ToNaDecimal());
        _ = Assert.Throws<ArgumentException>(() => CategorySet.CreateOrdered<NaValue<decimal>>(0m, NaValue<decimal>.Na));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TypedAndUntypedSeriesPreserveTheSharedFixture(bool generated)
    {
        var options = generated ? DataFrameJsonSharedOptions.SourceGenerated : DataFrameJsonSharedOptions.Reflected;
        var path = Path.Combine(AppContext.BaseDirectory, "Serialization", "Fixtures", "na-decimal.json");
        var json = File.ReadAllText(path).TrimEnd('\r', '\n');
        NaValue<decimal>[] data = [0m, default, 12.50m, 1.0000000000000001m];
        var column = Series.Create(data);
        Assert.Equal(json, JsonSerializer.Serialize(column, options));
        Assert.Equal(json, JsonSerializer.Serialize<ReadOnlySeries>(column.AsReadOnly(), options));

        Check(JsonSerializer.Deserialize<Series<NaValue<decimal>>>(json, options)!);
        Check(JsonSerializer.Deserialize<ReadOnlySeries<NaValue<decimal>>>(json, options)!);
        Check(Assert.IsType<Series<NaValue<decimal>>>(JsonSerializer.Deserialize<Series>(json, options)));
        Check(Assert.IsType<ReadOnlySeries<NaValue<decimal>>>(JsonSerializer.Deserialize<ReadOnlySeries>(json, options)));

        void Check(IReadOnlySeries<NaValue<decimal>> restored)
        {
            Assert.Equal(data, restored);
            Assert.True(restored[0].HasValue);
            Assert.True(restored[1].IsNa);
            Assert.Equal(2, restored[2].Value.Scale);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FramesKeepTheLimitsOrderedCategoriesAndLabels(bool generated)
    {
        var options = generated ? DataFrameJsonSharedOptions.SourceGenerated : DataFrameJsonSharedOptions.Reflected;
        NaValue<decimal>[] data = [decimal.MinValue, default, 0m, 1.00m, decimal.MaxValue];
        // The category, label and observation compare equal but have different scales.
        var levels = CategorySet.CreateOrdered<NaValue<decimal>>(decimal.MinValue, 0m, 1.000m, decimal.MaxValue);
        var column = Series.Create(data, "amount", levels);
        column.ValueLabels.Add(1.0m, "one");
        DataFrame frame = [column];
        var json = JsonSerializer.Serialize(frame, options);
        var mutable = JsonSerializer.Deserialize<DataFrame>(json, options)!;
        var readOnly = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options)!;

        var restored = Assert.IsType<Series<NaValue<decimal>>>(mutable[0]);
        Assert.True(restored.Categories.IsOrdered);
        Assert.Equal<NaValue<decimal>>(levels, restored.Categories);
        Assert.Equal(3, restored.Categories[2].Value.Scale);
        Assert.Contains((NaValue<decimal>)1.00m, (ISet<NaValue<decimal>>)restored.Categories);
        Assert.Equal("one", restored.ValueLabels[1.00m]);
        Assert.True(restored.ValueLabels.TryGetValue("one", out var labeled));
        Assert.Equal(1, labeled.Value.Scale);
        Assert.Equal(2, readOnly.Rows[3][0].ToNaDecimal().Value.Scale);
        for (int i = 0; i < data.Length; i++)
        {
            Assert.Equal(data[i], mutable.Rows[i][0].ToNaDecimal());
            Assert.Equal(data[i], readOnly.Rows[i][0].ToNaDecimal());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AllTaggedPositionsRequireExactDecimals(bool generated)
    {
        var options = generated ? DataFrameJsonSharedOptions.SourceGenerated : DataFrameJsonSharedOptions.Reflected;
        const string Cell = """{"d":"na_decimal","v":TOKEN}""";
        const string Vector = """{"vec":{"d":"na_decimal","l":1,"v":[TOKEN]}}""";
        const string Category = """{"cat":{"d":"na_decimal","l":1,"v":[TOKEN]},"vec":{"d":"na_decimal","l":1,"v":[null]}}""";
        const string Label = """{"lbl":{"d":"na_decimal","l":1,"v":{"one":TOKEN}},"vec":{"d":"na_decimal","l":1,"v":[null]}}""";
        string[] invalid = ["\"1\"", "\"NA\"", "1e-29", "79228162514264337593543950336", "1.00000000000000000000000000001"];
        foreach (string token in invalid)
        {
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SeriesValue>(WithToken(Cell, token), options));
            foreach (string template in new[] { Vector, Category, Label })
            {
                _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(WithToken(template, token), options));
            }
        }

        var exact = JsonSerializer.Deserialize<SeriesValue>(WithToken(Cell, "10e-29"), options);
        Assert.Equal(1e-28m, exact.ToNaDecimal().Value);
        Assert.Equal(1e-28m, Read(Vector)[0].Value);
        Assert.Equal(1e-28m, Assert.Single(Read(Category).Categories).Value);
        Assert.Equal("one", Read(Label).ValueLabels[1e-28m]);

        Series<NaValue<decimal>> Read(string template) =>
            JsonSerializer.Deserialize<Series<NaValue<decimal>>>(WithToken(template, "10e-29"), options)!;

        static string WithToken(string template, string token) => template.Replace("TOKEN", token, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"cat":{"d":"na_decimal","l":2,"v":[1,1.00]},"vec":{"d":"na_decimal","l":1,"v":[1]}}""")]
    [InlineData("""{"cat":{"d":"na_decimal","l":1,"ord":true,"v":[null]},"vec":{"d":"na_decimal","l":1,"v":[null]}}""")]
    [InlineData("""{"lbl":{"d":"na_decimal","l":2,"v":{"one":1,"same":1.00}},"vec":{"d":"na_decimal","l":1,"v":[1]}}""")]
    public void MetadataRejectsDuplicateKeysAndMissingOrderedKeys(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, DataFrameJsonSharedOptions.Reflected));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, DataFrameJsonSharedOptions.SourceGenerated));
    }
}
