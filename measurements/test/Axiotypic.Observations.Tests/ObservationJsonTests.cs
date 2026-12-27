// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using Axiotypic.Measurements;
using Axiotypic.Values.Units;

namespace Axiotypic.Observations.Tests;

public class ObservationJsonTests
{
    private static readonly ObservationJsonLimits Limits = new(16384, 12, 100);
    private static readonly DefinitionId Id = new("practice", 1);
    private static readonly VariableDefinition<decimal> Practice =
        Variable.Quantity(Id, MeasurementScale.Ratio, KnownUnits.Minute, new NumericDomain<decimal>(0m, 240m));
    private static readonly VariableCatalog Catalog = VariableCatalog.Create(Practice);

    [Fact]
    public void RoundTripRetainsTicksOffsetsSourceAndMissingReasons()
    {
        var start = new DateTimeOffset(1994, 3, 10, 9, 5, 0, TimeSpan.FromMinutes(330)).AddTicks(1234567);
        var end = start.AddSeconds(90).ToOffset(TimeSpan.FromHours(-4));
        var context = new ObservationContext("case-7", "entry-1", EffectiveTime.During(start, end),
            "device", "question", "protocol", start.AddMinutes(2), end.AddDays(1));
        var present = Observation.RecordQuantity(Practice, context, new DecimalQuantity(90m, KnownUnits.Second));
        var batch = ObservationBatch.Create(Practice, present, present,
            Observation.Missing(Practice, new ObservationContext("case-8"), MissingReason.Declined),
            Observation.Missing(Practice, context, MissingReason.NotApplicable),
            Observation.Missing(Practice, context, MissingReason.NotCollected),
            Observation.Missing(Practice, context, MissingReason.Unknown));
        using var stream = new MemoryStream();
        ObservationJson.WriteBatch(stream, batch);
        stream.Position = 0;
        var restored = ObservationJson.ReadBatch<decimal>(stream, Catalog, Limits);
        Assert.True(stream.CanRead);
        Assert.Same(Practice, restored.Definition);
        Assert.Equal(6, restored.Count);
        Assert.Equal(1.5m, restored[0].Value);
        Assert.NotSame(restored[0], restored[1]);
        Assert.Null(restored[2].Context.Effective);
        Assert.Null(restored[2].Context.RecordedAt);
        var actual = restored[0].Context;
        Assert.Equal(context, actual);
        Assert.True(start.EqualsExact(actual.Effective!.Start));
        Assert.True(end.EqualsExact(actual.Effective.End!.Value));
        Assert.True(context.ResultAt!.Value.EqualsExact(actual.ResultAt!.Value));
        Assert.True(context.RecordedAt!.Value.EqualsExact(actual.RecordedAt!.Value));
        Assert.Equal(batch.Select(x => x.Reason), restored.Select(x => x.Reason));
    }

    [Fact]
    public void StandaloneBatchDeclaresItsFormatAndPreservesUnicode()
    {
        var definition = Variable.Categorical(Id, MeasurementScale.Nominal, new Category<string>("hello", "你好", "Hello"));
        var catalog = VariableCatalog.Create(definition);
        var row = Observation.RecordStored(definition, new ObservationContext("case"), "你好");
        var batch = ObservationBatch.Create(definition, row);
        using var stream = new MemoryStream();
        ObservationJson.WriteBatch(stream, batch);
        using var document = JsonDocument.Parse(stream.ToArray());
        Assert.Equal(1, document.RootElement.GetProperty("format").GetInt32());
        stream.Position = 0;
        var read = ObservationJson.ReadBatch<string>(stream, catalog, Limits);
        Assert.Equal(row.Value, Assert.Single(read).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"format\":0,")]
    [InlineData("\"format\":2,")]
    [InlineData("\"format\":1,\"format\":1,")]
    public void StandaloneBatchRequiresOneSupportedFormat(string format)
    {
        var json = "{" + format + "\"definition\":{\"key\":\"practice\",\"revision\":1},\"rows\":[]}";
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
        Assert.Equal("$.format", Assert.Throws<JsonException>(() =>
            ObservationJson.ReadBatch<decimal>(input, Catalog, Limits)).Path);
    }

    [Fact]
    public void ExactDecimalTokensPreserveDistinctAnswersAndAllowExponentNotation()
    {
        var batch = Read("""{"case":"a","value":1},{"case":"b","value":1.0000000000000001},{"case":"c","value":10e-29}""");
        Assert.Equal(1m, batch[0].Value);
        Assert.Equal(1.0000000000000001m, batch[1].Value);
        Assert.Equal(1e-28m, batch[2].Value);
    }

    [Theory]
    [InlineData("""{"case":"x"}""", "")]
    [InlineData("""{"case":"x","value":1,"missing":"declined"}""", "")]
    [InlineData("""{"case":"x","value":null}""", ".value")]
    [InlineData("""{"case":"x","value":1,"value":1}""", ".value")]
    [InlineData("""{"case":"x","value":1,"v\u0061lue":2}""", ".value")]
    [InlineData("""{"case":"x","value":1e-29}""", ".value")]
    [InlineData("""{"case":"x","value":240.0000000000000000000000000001}""", ".value")]
    [InlineData("""{"case":"x","value":241}""", ".value")]
    [InlineData("""{"case":"x","value":"1"}""", ".value")]
    [InlineData("""{"case":"x","missing":"other"}""", ".missing")]
    [InlineData("""{"case":" ","value":1}""", ".case")]
    [InlineData("""{"case":"x","target":" ","value":0}""", ".target")]
    [InlineData("""{"case":"x","unit":"s","value":1}""", ".unit")]
    [InlineData("""{"case":"x","resultAt":"2026-01-01T00:00:00","value":1}""", ".resultAt")]
    [InlineData("""{"case":"x","recordedAt":"2026-01-01T00:00:00.12345678Z","value":1}""", ".recordedAt")]
    [InlineData("""{"case":"x","effective":{"start":"2026-01-01T00:00:00Z"},"value":1}""", ".effective.end")]
    [InlineData("""{"case":"x","effective":{"instant":"2026-01-01T00:00:00Z","end":"2026-01-02T00:00:00Z"},"value":1}""", ".effective.end")]
    [InlineData("""{"case":"x","effective":{"start":"2026-01-01T00:00:00Z","end":"2026-01-01T01:00:00+01:00"},"value":1}""", ".effective.end")]
    public void RejectsTheFirstMalformedRowAtItsPath(string invalid, string path)
    {
        var ex = Assert.Throws<JsonException>(() => Read("{\"case\":\"first\",\"value\":1}," + invalid));
        Assert.Equal("$.rows[1]" + path, ex.Path);
    }

    [Theory]
    [InlineData("""{"instant":"2026-01-01T00:00:00Z","\uD800aaaaaaaaaaaaa":1}""")]
    [InlineData("""{"\uD800aaaaaaaaaaaaa":1,"start":"2026-01-01T00:00:00Z","end":"2026-01-02T00:00:00Z"}""")]
    public void InvalidPropertyNamesInATimeHaveItsPath(string effective)
    {
        var row = $$"""{"case":"a","effective":{{effective}},"value":1}""";
        Check("$.rows[0].effective", () => Read(row));
        var dataset = $$$"""
            {"format":1,"definitions":[{"key":"score","revision":1,"scale":"ordinal","valueType":"int32",
            "domain":{"kind":"numeric","minimum":0,"maximum":5}}],
            "batches":[{"definition":{"key":"score","revision":1},"rows":[{{{row}}}]}]}
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(dataset));
        Check("$.batches[0].rows[0].effective", () =>
            ObservationJson.ReadDataset(stream, new ObservationDatasetLimits(4096, 12, 1, 0, 1, 1)));

        static void Check(string path, Func<object> read)
        {
            var ex = Assert.Throws<JsonException>(read);
            Assert.Equal(path, ex.Path);
            Assert.IsType<InvalidOperationException>(ex.InnerException);
        }
    }

    [Theory]
    [InlineData("2026-01-01T00:00:00+01:00")]
    [InlineData("2026-01-01T00:00:00\\u002B01:00")]
    [InlineData("\\u0032026-01-01T00:00:00.0000000+01:00")]
    public void ATimestampMayEscapeItsCharacters(string text)
    {
        var row = Assert.Single(Read($$"""{"case":"x","resultAt":"{{text}}","value":1}"""));
        var expected = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(1));
        Assert.True(expected.EqualsExact(row.Context.ResultAt!.Value));
    }

    [Theory]
    [InlineData("\"2026-01-01T00:00:00\\u002B0100\"")]
    [InlineData("\"2026-01-01T00:00:00.12345678\\u005A\"")]
    [InlineData("\"\\uD800\"")]
    [InlineData("\"\"")]
    [InlineData("\"é\"")]
    [InlineData("20260101")]
    public void AnInvalidTimestampReportsItsField(string token)
    {
        Assert.Equal("$.rows[0].resultAt", Assert.Throws<JsonException>(() =>
            Read($$"""{"case":"x","resultAt":{{token}},"value":1}""")).Path);
    }

    [Fact]
    public void RowsDoNotKeepTheFieldsOfTheRowBefore()
    {
        var batch = Read("""{"case":"a","record":"r","target":"t","value":1},{"missing":"declined","case":"b"},{"case":"c","value":2}""");
        Assert.Equal(new ObservationContext("a", "r", targetKey: "t"), batch[0].Context);
        Assert.Equal(new ObservationContext("b"), batch[1].Context);
        Assert.Equal(MissingReason.Declined, batch[1].Reason);
        Assert.Equal(new ObservationContext("c"), batch[2].Context);
        Assert.Equal(2m, batch[2].Value);
        Assert.Equal("$.rows[1].case", Assert.Throws<JsonException>(() => Read("""{"case":"a","value":1},{"value":2}""")).Path);
    }

    [Fact]
    public void AFailedWriteIsNotRetriedWhenTheWriterIsDisposed()
    {
        var row = Observation.RecordStored(Practice, new ObservationContext("case"), 1m);
        var batch = ObservationBatch.Create(Practice, Enumerable.Repeat(row, 4_000));
        using var stream = new FailingStream();
        var error = Assert.Throws<IOException>(() => ObservationJson.WriteBatch(stream, batch));
        Assert.Same(stream.FirstFailure, error);
        Assert.Equal(1, stream.Attempts);
    }

    private sealed class FailingStream : MemoryStream
    {
        public int Attempts { get; private set; }
        public IOException FirstFailure { get; } = new("First failure.");

        public override void Flush() => throw (++Attempts == 1 ? FirstFailure : new IOException("Retried."));
    }

    [Fact]
    public void EmptyBatchesReachTheStreamInPartsAndRoundTrip()
    {
        const int Count = 4_000;
        var empty = ObservationBatch.Create(Practice);
        var dataset = ObservationDataset.Create(Catalog, [.. Enumerable.Repeat(empty, Count)]);
        using var stream = new PartStream();
        ObservationJson.WriteDataset(stream, dataset);
        Assert.True(stream.Length > 200_000);
        Assert.InRange(stream.LongestPart, 1, 100_000);

        stream.Position = 0;
        var restored = ObservationJson.ReadDataset(stream, new ObservationDatasetLimits(1_000_000, 12, 1, 0, Count, 0));
        Assert.Equal(Count, restored.Batches.Count);
        Assert.All(restored.Batches, batch => Assert.Equal(0, batch.Count));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LargeCodebooksAndDefinitionListsReachTheStreamInParts(bool codebook)
    {
        const int Count = 4_000;
        var range = Enumerable.Range(1, Count);
        var catalog = codebook
            ? VariableCatalog.Create(Variable.Categorical(Id, MeasurementScale.Ordinal,
                range.Select(i => new Category<int>($"key-{i}", i, "Label")).ToArray()))
            : VariableCatalog.Create([.. range.Select(i => Variable.Numeric(new DefinitionId("rating", i),
                MeasurementScale.Ordinal, new NumericDomain<int>(0, 5)))]);

        using var stream = new PartStream();
        CatalogJson.Write(stream, catalog);
        Assert.True(stream.Length > 150_000);
        Assert.InRange(stream.LongestPart, 1, 100_000);
        stream.Position = 0;
        var copy = CatalogJson.Read(stream, new CatalogJsonLimits(1_000_000, 12, Count, Count));
        Assert.Equal(catalog.Definitions.Count, copy.Definitions.Count);
        Assert.True(DefinitionCompatibility.Compare(catalog.Definitions[0], copy.Definitions[0]).HasSameRepresentation);

        using var external = new MemoryStream();
        using (var writer = new Utf8JsonWriter(external))
        {
            CatalogJson.WriteDefinitions(writer, catalog);
            Assert.Equal(0, external.Length);
        }

        using var embedded = new PartStream();
        ObservationJson.WriteDataset(embedded, ObservationDataset.Create(catalog));
        Assert.InRange(embedded.LongestPart, 1, 100_000);
        embedded.Position = 0;
        var restored = ObservationJson.ReadDataset(embedded, new ObservationDatasetLimits(1_000_000, 12, Count, Count, 0, 0));
        Assert.Equal(catalog.Definitions.Count, restored.Catalog.Definitions.Count);
    }

    [Fact]
    public void ALongBatchReachesTheStreamInPartsAndRoundTrips()
    {
        var rows = Enumerable.Range(0, 10_000).Select(i =>
            Observation.RecordStored(Practice, new ObservationContext($"case-{i}"), i / 100m));
        var batch = ObservationBatch.Create(Practice, rows);
        using var stream = new PartStream();
        ObservationJson.WriteBatch(stream, batch);
        Assert.True(stream.Length > 200_000);
        Assert.InRange(stream.LongestPart, 1, 100_000);

        stream.Position = 0;
        var restored = ObservationJson.ReadBatch<decimal>(stream, Catalog, new ObservationJsonLimits(1_000_000, 12, 10_000));
        Assert.Equal(batch.Select(row => (row.Context, row.Value)), restored.Select(row => (row.Context, row.Value)));
    }

    [Fact]
    public void ExactRevisionTypeAndLimitsAreRequiredEvenForEmptyBatches()
    {
        Assert.Empty(Read(""));
        using var input = Input("");
        Assert.Equal("$.definition", Assert.Throws<JsonException>(() =>
            ObservationJson.ReadBatch<int>(input, Catalog, Limits)).Path);
        input.Position = 0;
        Assert.Equal("$.definition", Assert.Throws<JsonException>(() =>
            ObservationJson.ReadBatch<decimal>(input, VariableCatalog.Create(), Limits)).Path);
        input.Position = 0;
        Assert.Throws<JsonException>(() =>
            ObservationJson.ReadBatch<decimal>(input, Catalog, new ObservationJsonLimits(1, 10, 10)));
        input.Position = 0;
        Assert.ThrowsAny<JsonException>(() =>
            ObservationJson.ReadBatch<decimal>(input, Catalog, new ObservationJsonLimits(4096, 1, 10)));
        using var one = Input("""{"case":"x","value":0}""");
        Assert.Equal("$.rows", Assert.Throws<JsonException>(() =>
            ObservationJson.ReadBatch<decimal>(one, Catalog, new ObservationJsonLimits(4096, 10, 0))).Path);
    }

    [Fact]
    public void InvalidContextFailsBeforeBatchOrDatasetOutput()
    {
        var row = Observation.RecordStored(Practice, new ObservationContext("case", targetKey: "k\uD800"), 1m);
        var bad = ObservationBatch.Create(Practice, row);
        using var stream = new MemoryStream();
        Assert.Throws<JsonException>(() => ObservationJson.WriteBatch(stream, bad));
        Assert.Equal(0, stream.Length);
        var dataset = ObservationDataset.Create(Catalog, ObservationBatch.Create(Practice), bad);
        Assert.Throws<JsonException>(() => ObservationJson.WriteDataset(stream, dataset));
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void RejectsTrailingDocumentsAndUnsupportedDomains()
    {
        using var trailing = Input("", "{}");
        Assert.ThrowsAny<JsonException>(() => ObservationJson.ReadBatch<decimal>(trailing, Catalog, Limits));
        var unsupported = Variable.Numeric(Id, MeasurementScale.Ratio, new NumericDomain<double>(0, 240));
        using var stream = new MemoryStream();
        Assert.Throws<NotSupportedException>(() => ObservationJson.WriteBatch(stream, ObservationBatch.Create(unsupported)));
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void ReadingABatchDoesNotDependOnTheTextOfItsDefinition()
    {
        var definition = Variable.Numeric(Id, MeasurementScale.Ratio, new NumericDomain<decimal>(0, 240),
            new VariableMetadata(Label: "\uD800"));
        using var input = Input("""{"case":"a","value":1}""");
        var batch = ObservationJson.ReadBatch<decimal>(input, VariableCatalog.Create(definition), Limits);
        Assert.Equal(1m, Assert.Single(batch).Value);
    }

    [Fact]
    public void ABatchOfACustomDomainCannotBeRead()
    {
        var custom = Variable.Custom(Id, MeasurementScale.Ratio, new AnyDecimal());
        using var input = Input("""{"case":"a","value":1}""");
        Assert.Throws<NotSupportedException>(() =>
            ObservationJson.ReadBatch<decimal>(input, VariableCatalog.Create(custom), Limits));
    }

    private sealed class AnyDecimal : IValueDomain<decimal>
    {
        public DomainKind Kind => DomainKind.Custom;

        public bool Contains(decimal value) => true;
    }

    private static MemoryStream Input(string rows, string suffix = "") =>
        new(Encoding.UTF8.GetBytes($$"""{"format":1,"definition":{"key":"practice","revision":1},"rows":[{{rows}}]}""" + suffix));

    private static ObservationBatch<decimal> Read(string rows)
    {
        using var stream = Input(rows);
        return ObservationJson.ReadBatch<decimal>(stream, Catalog, Limits);
    }

    private sealed class PartStream : MemoryStream
    {
        public int LongestPart { get; private set; }

        // The base class sends a span to this overload when a class derives from it.
        public override void Write(byte[] buffer, int offset, int count)
        {
            LongestPart = Math.Max(LongestPart, count);
            base.Write(buffer, offset, count);
        }
    }
}
