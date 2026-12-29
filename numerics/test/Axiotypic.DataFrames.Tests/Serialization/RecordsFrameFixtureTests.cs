// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// Pins the wire format for two synthetic analysis frames shared with consumers.
/// </summary>
public sealed class RecordsFrameFixtureTests
{
    private const string NumericEdgeCasesFixture = "records-analysis-numeric-edge-cases.json";
    private const ulong FirstInexactDoubleInteger = 9_007_199_254_740_993UL;

    private static string Fixture(string fileName = "records-analysis-frame.json")
    {
        // The file ends with a newline, which the writer does not emit.
        var path = Path.Combine(AppContext.BaseDirectory, "Serialization", "Fixtures", fileName);
        return File.ReadAllText(path).TrimEnd('\r', '\n');
    }

    private static DataFrame CreateNumericEdgeCasesFrame()
    {
        NaFloat<double>[] nullableScores = [1.5, NaFloat<double>.Na, 3.25];
        NaInt<ulong>[] nullableIds = [FirstInexactDoubleInteger, NaInt<ulong>.Na, NaInt<ulong>.MaxValue];

        return new DataFrame("records_analysis_numeric_edge_cases")
        {
            Series.Create([1.25f, float.NaN, -2.5f], "plain_float32"),
            Series.Create([1.5, double.NaN, 3.25], "plain_float64"),
            Series.Create(nullableScores, "nullable_float64"),
            Series.Create([0UL, FirstInexactDoubleInteger, ulong.MaxValue], "measure_id"),
            Series.Create(nullableIds, "nullable_measure_id"),
        };
    }

    private static DataFrame CreateFrame()
    {
        CategorySet<int> subjects = [0, 1];
        var subjectLabels = new ValueLabelCollection<int> { { 0, "Subject A" }, { 1, "Subject B" } };
        NaFloat<double>[] scores = [1.5, NaFloat<double>.Na, 3.25];
        NaValue<string>[] notes = ["first", NaValue<string>.Na, "third"];

        return new DataFrame("records_analysis")
        {
            Series.Create([0, 1, 1], "subject_index", subjects, subjectLabels),
            Series.Create([7UL, 7UL, 9UL], "measure_id"),
            Series.Create(
                [new DateTime64(1735689600000), new DateTime64(1738368000000), new DateTime64(1740787200000)],
                "time"),
            Series.Create([0, 2, 5], "achieved_count"),
            Series.Create(scores, "mean_score"),
            Series.Create(notes, "note"),
            Series.Create(["not_yet", "emerging", "achieved"], "stage"),
        };
    }

    public static TheoryData<string> WriterOptions()
    {
        return ["default", "records", "numerics"];
    }

    private static JsonSerializerOptions Options(string name)
    {
        return name switch
        {
            "default" => JsonSerializerOptions.Default,

            // Records serializes the frame inside a ValueResult with these naming policies. The
            // frame converter writes fixed keys, and label text is data, so neither changes it.
            "records" => new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
                DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
            },
            "numerics" => DataFrameJsonSharedOptions.Default,
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    [Theory]
    [MemberData(nameof(WriterOptions))]
    public void TheWriter_WritesTheFixture(string options)
    {
        Assert.Equal(Fixture(), JsonSerializer.Serialize(CreateFrame(), Options(options)));
        Assert.Equal(Fixture(), JsonSerializer.Serialize(CreateFrame().AsReadOnly(), Options(options)));
    }

    [Theory]
    [MemberData(nameof(WriterOptions))]
    public void TheWriter_WritesTheNumericEdgeCasesFixture(string options)
    {
        var expected = Fixture(NumericEdgeCasesFixture);
        var frame = CreateNumericEdgeCasesFrame();

        Assert.Equal(expected, JsonSerializer.Serialize(frame, Options(options)));
        Assert.Equal(expected, JsonSerializer.Serialize(frame.AsReadOnly(), Options(options)));
    }

    [Fact]
    public void TheReader_KeepsNaNSeparateFromMissingAndPreservesUInt64Precision()
    {
        var json = Fixture(NumericEdgeCasesFixture);
        var frame = JsonSerializer.Deserialize<DataFrame>(json);
        var readOnly = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json);
        Assert.NotNull(frame);
        Assert.NotNull(readOnly);
        Assert.Equal(json, JsonSerializer.Serialize(frame));
        Assert.Equal(json, JsonSerializer.Serialize(readOnly));

        var singleScores = Assert.IsType<ReadOnlySeries<float>>(readOnly[0]);
        Assert.Equal([1.25f, float.NaN, -2.5f], singleScores.AsReadOnlySpan().ToArray());

        var doubleScores = Assert.IsType<ReadOnlySeries<double>>(readOnly[1]);
        Assert.Equal([1.5, double.NaN, 3.25], doubleScores.AsReadOnlySpan().ToArray());

        var nullableScores = Assert.IsType<ReadOnlySeries<NaFloat<double>>>(readOnly[2]);
        Assert.Equal([false, true, false], nullableScores.Select(score => score.IsNa));
        Assert.Equal(1.5, (double)nullableScores[0]);
        Assert.Equal(3.25, (double)nullableScores[2]);

        var ids = Assert.IsType<ReadOnlySeries<ulong>>(readOnly[3]);
        Assert.Equal([0UL, FirstInexactDoubleInteger, ulong.MaxValue], ids.AsReadOnlySpan().ToArray());

        var nullableIds = Assert.IsType<ReadOnlySeries<NaInt<ulong>>>(readOnly[4]);
        Assert.Equal([false, true, false], nullableIds.Select(id => id.IsNa));
        Assert.Equal(FirstInexactDoubleInteger, (ulong)nullableIds[0]);
        Assert.Equal(ulong.MaxValue - 1, (ulong)nullableIds[2]);
    }

    [Fact]
    public void TheReader_ReadsTheFixture_AndWritesItBackUnchanged()
    {
        var frame = JsonSerializer.Deserialize<DataFrame>(Fixture());
        var readOnly = JsonSerializer.Deserialize<ReadOnlyDataFrame>(Fixture());

        Assert.NotNull(frame);
        Assert.NotNull(readOnly);
        Assert.Equal(Fixture(), JsonSerializer.Serialize(frame));
        Assert.Equal(Fixture(), JsonSerializer.Serialize(readOnly));
    }

    [Fact]
    public void TheReader_KeepsNamesTypesValuesAndMissingPositions()
    {
        var frame = JsonSerializer.Deserialize<ReadOnlyDataFrame>(Fixture());
        Assert.NotNull(frame);

        Assert.Equal("records_analysis", frame.Name);
        Assert.Equal(
            ["subject_index", "measure_id", "time", "achieved_count", "mean_score", "note", "stage"],
            frame.Select(c => c.Name));

        var subjects = Assert.IsType<ReadOnlySeries<int>>(frame[0]);
        Assert.Equal([0, 1, 1], subjects.AsReadOnlySpan().ToArray());
        Assert.True(subjects.IsCategorical);
        Assert.Equal([0, 1], subjects.Categories.Order());
        Assert.True(subjects.ValueLabels.TryGetLabel(0, out var first));
        Assert.True(subjects.ValueLabels.TryGetLabel(1, out var second));
        Assert.Equal("Subject A", first);
        Assert.Equal("Subject B", second);

        Assert.Equal([7UL, 7UL, 9UL], Assert.IsType<ReadOnlySeries<ulong>>(frame[1]).AsReadOnlySpan().ToArray());
        Assert.Equal(
            [1735689600000L, 1738368000000L, 1740787200000L],
            Assert.IsType<ReadOnlySeries<DateTime64>>(frame[2]).Select(t => t.TotalMilliseconds));
        Assert.Equal([0, 2, 5], Assert.IsType<ReadOnlySeries<int>>(frame[3]).AsReadOnlySpan().ToArray());

        var scores = Assert.IsType<ReadOnlySeries<NaFloat<double>>>(frame[4]);
        Assert.Equal([false, true, false], scores.Select(s => s.IsNa));
        Assert.Equal(1.5, (double)scores[0]);
        Assert.Equal(3.25, (double)scores[2]);

        var notes = Assert.IsType<ReadOnlySeries<NaValue<string>>>(frame[5]);
        Assert.Equal([false, true, false], notes.Select(n => n.IsNa));
        Assert.Equal("first", notes[0].Value);
        Assert.Equal("third", notes[2].Value);

        Assert.Equal(
            ["not_yet", "emerging", "achieved"],
            Assert.IsType<ReadOnlySeries<string>>(frame[6]).AsReadOnlySpan().ToArray());
    }
}
