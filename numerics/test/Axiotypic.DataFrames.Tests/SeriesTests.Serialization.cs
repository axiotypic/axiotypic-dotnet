// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public partial class SeriesTests
{
    private static void TestSerializeDeserialize<T>(T[] elements, JsonSerializerOptions serializerOptions)
        where T : IEquatable<T>
    {
        var series = Series.Create([.. elements], "test");
        AssertRoundTrip(series, serializerOptions);
    }

    private static void TestSerializeDeserialize<T>(T[] elements, T[] categories, JsonSerializerOptions serializerOptions)
        where T : IEquatable<T>
    {
        var series = Series.Create([.. elements], "test", [.. categories]);
        AssertRoundTrip(series, serializerOptions);
    }

    private static void TestSerializeDeserialize<T>(
        T[] elements, T[] categories, ValueLabel<T>[] valueLabels, JsonSerializerOptions serializerOptions)
        where T : IEquatable<T>
    {
        var series = Series.Create([.. elements], "test", [.. categories], [.. valueLabels]);
        AssertRoundTrip(series, serializerOptions);
    }

    private static void AssertRoundTrip<T>(Series<T> series, JsonSerializerOptions serializerOptions)
        where T : IEquatable<T>
    {
        var json = JsonSerializer.Serialize(series, serializerOptions);
        Assert.NotNull(json);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        var deserialized = JsonSerializer.Deserialize<Series<T>>(json, serializerOptions);
        RoundTrip.AssertSeries(series, deserialized);
    }

    [Fact]
    public void SerializeDeserialize_Int16_Reflected()
    {
        TestSerializeDeserialize<short>([-1, -2, 3, 4, 5, 6, 7, 8, 9], DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_Int16_SourceGenerated()
    {
        TestSerializeDeserialize<short>([-1, -2, 3, 4, 5, 6, 7, 8, 9], DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_Int32_Reflected()
    {
        TestSerializeDeserialize([1, 2, 3, 4, 5, 6, 7, -8, -9], DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_Int32_SourceGenerated()
    {
        TestSerializeDeserialize([1, 2, 3, 4, 5, 6, 7, -8, -9], DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_Int64_Reflected()
    {
        TestSerializeDeserialize<long>([-1, -2, 3, 4, 5, 6, 7, 8, 9], DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_Int64_SourceGenerated()
    {
        TestSerializeDeserialize<long>([-1, -2, 3, 4, 5, 6, 7, 8, 9], DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_Float64_Reflected()
    {
        TestSerializeDeserialize([-685142.2547851, -2, 3, 4, 5, 6, 7, 8, double.NaN], DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_Float64_SourceGenerated()
    {
        TestSerializeDeserialize([-685142.2547851, -2, 3, 4, 5, 6, 7, 8, double.NaN], DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_String_Reflected()
    {
        TestSerializeDeserialize(
            [.. Enumerable.Range(1, 100).Select(i => $"item {i}")],
            DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_String_SourceGenerated()
    {
        TestSerializeDeserialize(
            [.. Enumerable.Range(1, 100).Select(i => $"item {i}")],
            DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_Char_Reflected()
    {
        TestSerializeDeserialize(
            [.. Enumerable.Range(48, 591).Select(i => (char)i)],
            DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_Char_SourceGenerated()
    {
        TestSerializeDeserialize(
            [.. Enumerable.Range(48, 591).Select(i => (char)i)],
            DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_Boolean_Reflected()
    {
        TestSerializeDeserialize(
            [.. Enumerable.Range(1, 100).Select(i => i % 2 == 0)],
            DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_Boolean_SourceGenerated()
    {
        TestSerializeDeserialize(
            [.. Enumerable.Range(1, 100).Select(i => i % 2 == 0)],
            DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_NaInt16_Reflected()
    {
        TestSerializeDeserialize<NaInt<short>>([null, -1, -2, 3, 4, 5, 6, 7, 8, null], DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_NaInt16_SourceGenerated()
    {
        TestSerializeDeserialize<NaInt<short>>([null, -1, -2, 3, 4, 5, 6, 7, 8, null], DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_NaInt32_Reflected()
    {
        TestSerializeDeserialize<NaInt<int>>([null, -1, -2, 3, 4, 5, 6, 7, 8, null], DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_NaInt32_SourceGenerated()
    {
        TestSerializeDeserialize<NaInt<int>>([null, -1, -2, 3, 4, 5, 6, 7, 8, null], DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_NaUInt32_Reflected()
    {
        TestSerializeDeserialize<NaInt<uint>>([null, 1u, 2u, 3u, null], DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_NaUInt32_SourceGenerated()
    {
        TestSerializeDeserialize<NaInt<uint>>([null, 1u, 2u, 3u, null], DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_Int16_Categorical_Reflected()
    {
        TestSerializeDeserialize<short>([-1, -2, 3, 4], [-1, -2, 3, 4], DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_Int16_Categorical_SourceGenerated()
    {
        TestSerializeDeserialize<short>([-1, -2, 3, 4], [-1, -2, 3, 4], DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_Int32_Categorical_Reflected()
    {
        TestSerializeDeserialize([-1, -2, 3, 4], [-1, -2, 3, 4], DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_Int32_Categorical_SourceGenerated()
    {
        TestSerializeDeserialize([-1, -2, 3, 4], [-1, -2, 3, 4], DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_Int64_Categorical_Reflected()
    {
        TestSerializeDeserialize<long>([-1, -2, 3, 4], [-1, -2, 3, 4], DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_Int64_Categorical_SourceGenerated()
    {
        TestSerializeDeserialize<long>([-1, -2, 3, 4], [-1, -2, 3, 4], DataFrameJsonSharedOptions.SourceGenerated);
    }

    [Fact]
    public void SerializeDeserialize_Int64_Categorical_Labeled_Reflected()
    {
        TestSerializeDeserialize(
            [-1, -2, 3, 4],
            [-1, -2, 3, 4],
            [ValueLabel.Create(-1L, "Minus 1"), ValueLabel.Create(-2L, "Minus 2")],
            DataFrameJsonSharedOptions.Reflected);
    }

    [Fact]
    public void SerializeDeserialize_Int64_Categorical_Labeled_SourceGenerated()
    {
        TestSerializeDeserialize(
            [-1, -2, 3, 4],
            [-1, -2, 3, 4],
            [ValueLabel.Create(-1L, "Minus 1"), ValueLabel.Create(-2L, "Minus 2")],
            DataFrameJsonSharedOptions.SourceGenerated);
    }
}
