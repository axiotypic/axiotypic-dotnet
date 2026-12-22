// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using Axiotypic.Measurements;
using Axiotypic.Values.Units;

namespace Axiotypic.Observations.Tests;

public class ObservationDatasetTests
{
    private static readonly ObservationDatasetLimits Limits = new(16384, 12, 10, 20, 10, 20);
    private static readonly string Fixture = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "observations-v1.json"));

    [Fact]
    public void SharedFixtureRetainsTimeAndIndependentTargetAttempts()
    {
        var dataset = Read(Fixture);
        var durations = Assert.IsType<ObservationBatch<decimal>>(dataset.Batches[0]);
        Assert.Same(KnownUnits.Minute, durations.Definition.StorageUnit);
        Assert.Equal(1.5m, durations[0].Value);
        var effective = durations[0].Context.Effective!;
        Assert.Equal(TimeSpan.FromSeconds(90), effective.End - effective.Start);
        Assert.Equal(MissingReason.NotCollected, durations[1].Reason);
        var ratings = Assert.IsType<ObservationBatch<byte>>(dataset.Batches[1]);
        Assert.Same(dataset.Catalogue.Resolve<byte>(new DefinitionId("word.clarity", 2)), ratings.Definition);
        Assert.Equal(3, ratings.Definition.DescribeDomain().Categories.Count);
        var expected = new Attempt("case-7", "word-8", "attempt-1", 50);
        Assert.Equal(expected, ToAttempt(ratings[0]));
        Assert.Equal(expected with { Record = "attempt-2" }, ToAttempt(ratings[1]));
        var restored = RoundTrip(dataset);
        var copy = Assert.IsType<ObservationBatch<byte>>(restored.Batches[1]);
        Assert.Equal(expected, ToAttempt(copy[0]));
        Assert.True(ratings[0].Context.Effective!.Start.EqualsExact(copy[0].Context.Effective!.Start));
        Assert.Throws<InvalidOperationException>(() => ToAttempt(
            Observation.RecordStored(copy.Definition, new ObservationContext("case-7"), (byte)50)));
    }

    [Fact]
    public void LaboratoryMappingPreservesSignedValuesAndAllThreeTimes()
    {
        var start = new DateTimeOffset(1994, 3, 10, 11, 0, 0, TimeSpan.FromHours(-4)).AddTicks(7);
        var source = new Reading("sample-9", -5.2m, start, start.AddMinutes(2), start.AddDays(1));
        var variable = Variable.Quantity(new DefinitionId("lab.temperature", 1), MeasurementScale.Interval,
            KnownUnits.Celsius, new NumericDomain<decimal>(-80, 25));
        var row = Observation.RecordQuantity(variable, new ObservationContext(source.Specimen,
            effective: EffectiveTime.At(source.Collected), sourceKey: "probe-3", procedureKey: "method-2",
            resultAt: source.Result, recordedAt: source.Entered), new DecimalQuantity(source.Celsius, KnownUnits.Celsius));
        var dataset = ObservationDataset.Create(VariableCatalogue.Create(variable), ObservationBatch.Create(variable, row));
        var restored = Assert.Single(Assert.IsType<ObservationBatch<decimal>>(Assert.Single(RoundTrip(dataset).Batches)));
        var context = restored.Context;
        Assert.Equal(source, new Reading(context.CaseKey, restored.Value, context.Effective!.Start,
            context.ResultAt!.Value, context.RecordedAt!.Value));
        Assert.True(source.Collected.EqualsExact(context.Effective.Start));
        Assert.True(source.Result.EqualsExact(context.ResultAt.Value));
        Assert.True(source.Entered.EqualsExact(context.RecordedAt.Value));
        Assert.Equal("probe-3", context.SourceKey);
        Assert.Equal("method-2", context.ProcedureKey);
    }

    [Fact]
    public void ClosedCodecsRetainAllSixTypesEmptyBatchesAndUnusedDefinitions()
    {
        var flag = Single("flag", false);
        var text = Single("text", "日本語");
        var code = Single("byte", byte.MaxValue);
        var score = Single("score", int.MinValue);
        var count = Single("count", ulong.MaxValue);
        var precise = Single("decimal", 1.0000000000000001m);
        var unused = Single("unused", 0).Definition;
        var catalogue = VariableCatalogue.Create(flag.Definition, text.Definition, code.Definition,
            score.Definition, count.Definition, precise.Definition, unused);
        IObservationBatch[] batches = [flag, text, code, score, count, precise, ObservationBatch.Create(score.Definition)];
        var dataset = ObservationDataset.Create(catalogue, batches);
        batches[0] = score;
        var result = RoundTrip(dataset);
        Assert.Equal(7, result.Catalogue.Definitions.Count);
        Assert.Equal(7, result.Batches.Count);
        Assert.False(Assert.IsType<ObservationBatch<bool>>(result.Batches[0])[0].Value);
        Assert.Equal("日本語", Assert.IsType<ObservationBatch<string>>(result.Batches[1])[0].Value);
        Assert.Equal(byte.MaxValue, Assert.IsType<ObservationBatch<byte>>(result.Batches[2])[0].Value);
        Assert.Equal(int.MinValue, Assert.IsType<ObservationBatch<int>>(result.Batches[3])[0].Value);
        Assert.Equal(ulong.MaxValue, Assert.IsType<ObservationBatch<ulong>>(result.Batches[4])[0].Value);
        Assert.Equal(1.0000000000000001m, Assert.IsType<ObservationBatch<decimal>>(result.Batches[5])[0].Value);
        Assert.Empty(Assert.IsType<ObservationBatch<int>>(result.Batches[6]));
        Assert.Equal(unused.Id, result.Catalogue.Resolve<int>(unused.Id).Id);
    }

    [Fact]
    public void DatasetCreationRefusesUnresolvedAndIncompatibleBatches()
    {
        var batch = Single("x", 1);
        Assert.Throws<ArgumentException>(() => ObservationDataset.Create(VariableCatalogue.Create(), batch));
        Assert.Throws<ArgumentException>(() =>
            ObservationDataset.Create(VariableCatalogue.Create(Single("x", 2).Definition), batch));
        var empty = RoundTrip(ObservationDataset.Create(VariableCatalogue.Create()));
        Assert.Empty(empty.Batches);
        Assert.Empty(empty.Catalogue.Definitions);
    }

    [Theory]
    [InlineData("\"format\": 1", "\"format\": 2", "$.format")]
    [InlineData("\"batches\":", "\"other\":", "$.other")]
    [InlineData("\"unit\": \"min\"", "\"unit\": \"kg\"", "$.definitions[0].unit")]
    [InlineData("\"valueType\": \"byte\"", "\"valueType\": \"System.Byte\"", "$.definitions[1].valueType")]
    [InlineData("\"word.clarity\", \"revision\": 2 }", "\"word.clarity\", \"revision\": 3 }", "$.batches[1].definition")]
    [InlineData("\"value\": 50", "\"value\": 51", "$.batches[1].rows[0].value")]
    [InlineData("\"value\": 50", "\"value\": 256", "$.batches[1].rows[0].value")]
    [InlineData("\"value\": 50", "\"value\": 50, \"value\": 50", "$.batches[1].rows[0].value")]
    public void InvalidDatasetsReportTheField(string original, string replacement, string path)
    {
        var invalid = Fixture.Replace(original, replacement, StringComparison.Ordinal);
        Assert.Equal(path, Assert.Throws<JsonException>(() => Read(invalid)).Path);
    }

    [Fact]
    public void DatasetLimitsCoverBytesDepthDefinitionsAndCategories()
    {
        static ObservationDataset Parse(ObservationDatasetLimits limits)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Fixture));
            return ObservationJson.ReadDataset(stream, limits);
        }

        int size = Encoding.UTF8.GetByteCount(Fixture);
        Assert.Equal(2, Parse(new(size, 12, 2, 20, 2, 4)).Batches.Count);
        Assert.Equal("$", Assert.Throws<JsonException>(() => Parse(new(size - 1, 12, 2, 20, 2, 4))).Path);
        Assert.ThrowsAny<JsonException>(() => Parse(new(size, 2, 2, 20, 2, 4)));
        Assert.Equal("$.definitions", Assert.Throws<JsonException>(() => Parse(new(size, 12, 1, 20, 2, 4))).Path);
        Assert.Throws<JsonException>(() => Parse(new(size, 12, 2, 0, 2, 4)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ObservationDatasetLimits(size, 12, 2, 20, -1, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ObservationDatasetLimits(size, 12, 2, 20, 2, -1));
    }

    [Fact]
    public void LimitsAreAppliedAcrossTheEnvelope()
    {
        Assert.Equal("$.batches", Assert.Throws<JsonException>(() => Read(Fixture, maxBatches: 1)).Path);
        Assert.Equal("$.batches[1].rows", Assert.Throws<JsonException>(() => Read(Fixture, maxRows: 3)).Path);
        using var file = new MemoryStream(Encoding.UTF8.GetBytes(Fixture));
        Assert.Equal("$.batches", Assert.Throws<JsonException>(() => CatalogueJson.Read(file, new CatalogueJsonLimits(16384, 12, 10, 20))).Path);
        Assert.Equal("$.batches", Assert.Throws<JsonException>(() => Read("""{"format":1,"definitions":[]}""")).Path);
    }

    private static ObservationBatch<T> Single<T>(string key, T value) where T : notnull
    {
        var definition = Variable.Categorical(new DefinitionId(key, 1), MeasurementScale.Nominal,
            new Category<T>("only", value, "Only"));
        return ObservationBatch.Create(definition, Observation.RecordStored(definition, new ObservationContext("case"), value));
    }

    private static ObservationDataset Read(string json, int maxBatches = 2, int maxRows = 4)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return ObservationJson.ReadDataset(stream, new ObservationDatasetLimits(16384, 12, 10, 20, maxBatches, maxRows));
    }

    private static ObservationDataset RoundTrip(ObservationDataset dataset)
    {
        using var stream = new MemoryStream();
        ObservationJson.WriteDataset(stream, dataset);
        stream.Position = 0;
        var restored = ObservationJson.ReadDataset(stream, Limits);
        using var second = new MemoryStream();
        ObservationJson.WriteDataset(second, restored);
        Assert.Equal(stream.ToArray(), second.ToArray());
        return restored;
    }

    private sealed record Reading(string Specimen, decimal Celsius, DateTimeOffset Collected, DateTimeOffset Result,
        DateTimeOffset Entered);

    private sealed record Attempt(string Subject, string Target, string Record, byte Code);

    private static Attempt ToAttempt(Observation<byte> row)
    {
        var context = row.Context;
        if (context.SourceKey != "session-4" || context.ProcedureKey != "elicitation-2" ||
            context.TargetKey is null || context.RecordKey is null || !row.TryGetValue(out var code))
        {
            throw new InvalidOperationException("The session cannot represent this observation.");
        }

        return new Attempt(context.CaseKey, context.TargetKey, context.RecordKey, code);
    }
}
