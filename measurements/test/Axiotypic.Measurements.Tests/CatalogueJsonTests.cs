// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.Values.Units;

namespace Axiotypic.Measurements.Tests;

public class CatalogueJsonTests
{
    private static readonly CatalogueJsonLimits Limits = new(16384, 12, 20, 20);
    private static readonly DefinitionId Id = new("x", 1);
    private const string Numeric = """{"key":"x","revision":1,"scale":"ratio","valueType":"decimal","domain":{"kind":"numeric","minimum":0,"maximum":1}}""";

    [Fact]
    public void DefinitionsCanBeEmbeddedAndResolvedWithoutKnowingTheStoredType()
    {
        using var source = JsonDocument.Parse("[" + Numeric + "]");
        var catalogue = CatalogueJson.ReadDefinitions(source.RootElement, 1, 0);
        Assert.True(catalogue.TryGetDefinition(Id, out var definition));
        Assert.Same(catalogue.Resolve<decimal>(Id), definition);
        Assert.False(catalogue.TryGetDefinition(new DefinitionId("x", 2), out _));
        CatalogueJson.CheckPortable(definition);
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output))
        {
            CatalogueJson.WriteDefinitions(writer, catalogue);
        }

        using var array = JsonDocument.Parse(output.ToArray());
        var restored = CatalogueJson.ReadDefinitions(array.RootElement, 1, 0);
        Assert.Equal(1m, restored.Resolve<decimal>(Id).DescribeDomain().Maximum);
        Assert.Equal("$.definitions", Assert.Throws<JsonException>(() =>
            CatalogueJson.ReadDefinitions(array.RootElement, 0, 0)).Path);
        Assert.Throws<ArgumentOutOfRangeException>(() => CatalogueJson.ReadDefinitions(array.RootElement, 1, -1));
    }

    [Fact]
    public void SharedFixturePreservesOrderMetadataAndUnits()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "catalogue-v1.json"));
        var definitions = CatalogueJson.Read(source, Limits);
        Assert.True(source.CanRead);
        var practice = definitions.Resolve<decimal>(new DefinitionId("training.practice", 1));
        Assert.Same(KnownUnits.Minute, practice.StorageUnit);
        Assert.Equal(240m, practice.DescribeDomain().Maximum);
        var frequency = definitions.Resolve<byte>(new DefinitionId("survey.frequency", 1));
        Assert.Equal("How often?", frequency.Metadata.Label);
        var domain = Assert.IsType<CategoryDomain<byte>>(frequency.Domain);
        Assert.True(domain.TryGetRank(10, out int rank));
        Assert.Equal(1, rank);
        CheckRoundTrip(definitions);
    }

    [Fact]
    public void PortableTypesAndUnitOneRoundTripWithoutLosingPrecision()
    {
        var catalogue = VariableCatalogue.Create(
            Variable.Numeric(Id, MeasurementScale.Ordinal, new NumericDomain<byte>(0, byte.MaxValue)),
            Variable.Numeric(new DefinitionId("x", 2), MeasurementScale.Interval, new NumericDomain<int>(int.MinValue, int.MaxValue)),
            Variable.Numeric(new DefinitionId("count", 1), MeasurementScale.Absolute, new NumericDomain<ulong>(0, ulong.MaxValue)),
            Variable.Numeric(new DefinitionId("limits", 1), MeasurementScale.Ratio, new NumericDomain<decimal>(decimal.MinValue, decimal.MaxValue)),
            Variable.Categorical(new DefinitionId("answer", 1), MeasurementScale.Nominal, new Category<bool>("no", false, "No")),
            Variable.Categorical(new DefinitionId("language", 1), MeasurementScale.Nominal,
                [new Category<string>("italian", "it", "Italiano")], new VariableMetadata("lang", "group", "Lingua", "Lingua parlata")),
            Variable.Categorical(new DefinitionId("rating", 1), MeasurementScale.Ordinal, new Category<int>("low", -5, "Low")),
            Variable.Categorical(new DefinitionId("large", 1), MeasurementScale.Nominal, new Category<ulong>("large", ulong.MaxValue, "Large")),
            Variable.Categorical(new DefinitionId("precise", 1), MeasurementScale.Ordinal,
                new Category<decimal>("a", 1m, "A"), new Category<decimal>("b", 1.0000000000000001m, "B")),
            Variable.Quantity(new DefinitionId("one", 1), MeasurementScale.Absolute, KnownUnits.One, new NumericDomain<decimal>(0, 1)),
            Variable.Quantity(new DefinitionId("share", 1), MeasurementScale.Absolute, KnownUnits.Fraction, new NumericDomain<decimal>(0, 1)),
            Variable.Quantity(new DefinitionId("cold", 1), MeasurementScale.Interval, KnownUnits.Celsius, new NumericDomain<decimal>(-25, 0)));
        CheckRoundTrip(catalogue);
    }

    [Theory]
    [InlineData("0.000", "0")]
    [InlineData("-0e900", "0")]
    [InlineData("-12.34000e-2", "-0.1234")]
    [InlineData("100.00000e-2", "1")]
    [InlineData("1000e-31", "0.0000000000000000000000000001")]
    [InlineData("1.0000000000000000000000000001e+1", "10.000000000000000000000000001")]
    [InlineData("792281625142643375935439503350.000e-1", "79228162514264337593543950335")]
    [InlineData("-7.9228162514264337593543950335E+28", "-79228162514264337593543950335")]
    public void DecimalTokensUseTheirExactValue(string token, string expected)
    {
        var definition = Read(Envelope(Bounds(token))).Resolve<decimal>(Id);
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), definition.DescribeDomain().Minimum);
    }

    [Theory]
    [InlineData("1e-29")]
    [InlineData("-79228162514264337593543950336")]
    [InlineData("7922816251426433759354395033.6")]
    [InlineData("1.00000000000000000000000000001")]
    [InlineData("1.00000000000000000000000000001e+1")]
    [InlineData("1e100000000000000000000")]
    [InlineData("1e-2147483648")]
    [InlineData("null")]
    [InlineData("\"1\"")]
    public void InvalidNumbersCannotRoundIntoRange(string token)
    {
        var failure = Assert.Throws<JsonException>(() => Read(Envelope(Bounds(token))));
        Assert.Equal("$.definitions[0].domain.minimum", failure.Path);
    }

    [Theory]
    [InlineData("""{"format":1,"definitions":[],"batches":[]}""", "$.batches")]
    [InlineData("""{"format":1,"definitions":[],"format":1}""", "$.format")]
    [InlineData("""{"format":2,"definitions":[]}""", "$.format")]
    [InlineData("""{"format":1}""", "$.definitions")]
    [InlineData("""{"format":1,"definitions":[null]}""", "$.definitions[0]")]
    [InlineData("""{"format":1,"definitions":[{"key":"x","key":"x"}]}""", "$.definitions[0].key")]
    public void OnlyCatalogueFilesWithUniqueKnownFieldsAreAccepted(string json, string path)
    {
        Assert.Equal(path, Assert.Throws<JsonException>(() => Read(json)).Path);
    }

    [Theory]
    [InlineData("decimal", "System.Decimal", "valueType")]
    [InlineData("numeric", "custom", "domain.kind")]
    [InlineData("\"x\"", "\"  \"", "key")]
    [InlineData("\"x\"", "\"\\uD800\"", "key")]
    [InlineData("\"revision\":1", "\"revision\":0", "revision")]
    [InlineData("ratio", "other", "scale")]
    [InlineData("\"minimum\":0", "\"minimum\":0,\"minimum\":0", "domain.minimum")]
    [InlineData("\"key\":", "\"unit\":\"min\",\"key\":", "quantityKind")]
    [InlineData("\"key\":", "\"quantityKind\":\"duration\",\"key\":", "unit")]
    [InlineData("\"key\":", "\"quantityKind\":\"duration\",\"unit\":\"kg\",\"key\":", "unit")]
    [InlineData("\"key\":", "\"quantityKind\":\"duration\",\"unit\":\"MIN\",\"key\":", "unit")]
    public void InvalidDefinitionsReportTheField(string original, string replacement, string field)
    {
        var json = Envelope(Numeric.Replace(original, replacement, StringComparison.Ordinal));
        Assert.Equal("$.definitions[0]." + field, Assert.Throws<JsonException>(() => Read(json)).Path);
    }

    [Fact]
    public void ConflictsAndTrailingDocumentsFail()
    {
        var conflict = Envelope(Numeric + "," + Numeric + "," + Numeric.Replace("maximum\":1", "maximum\":2", StringComparison.Ordinal));
        var error = Assert.Throws<JsonException>(() => Read(conflict));
        Assert.Equal("$.definitions[2].domain.maximum", error.Path);
        Assert.IsType<DefinitionConflictException>(error.InnerException);
        Assert.ThrowsAny<JsonException>(() => Read(Envelope(Numeric) + "{}"));
    }

    [Fact]
    public void AllInputLimitsAreEnforcedIncludingAcrossCodebooks()
    {
        var json = Envelope(Numeric);
        Assert.Single(Read(json, new CatalogueJsonLimits(json.Length, 4, 1, 0)).Definitions);
        Assert.Throws<JsonException>(() => Read(json, new CatalogueJsonLimits(json.Length - 1, 4, 1, 0)));
        Assert.ThrowsAny<JsonException>(() => Read(json, new CatalogueJsonLimits(2048, 3, 1, 0)));
        Assert.Throws<JsonException>(() => Read(json, new CatalogueJsonLimits(2048, 4, 0, 0)));
        var choices = """{"key":"x","revision":1,"scale":"nominal","valueType":"byte","domain":{"kind":"categorical","categories":[{"key":"zero","code":0,"label":"Zero"}]}}""";
        var pair = Envelope(choices + "," + choices);
        var error = Assert.Throws<JsonException>(() => Read(pair, new CatalogueJsonLimits(2048, 8, 2, 1)));
        Assert.Equal("$.definitions[1].domain.categories", error.Path);
        Assert.Throws<ArgumentOutOfRangeException>(() => new CatalogueJsonLimits(0, 4, 1, 1));
    }

    [Fact]
    public void UnsupportedTypesFailBeforeAnyOutput()
    {
        var catalogue = VariableCatalogue.Create(Variable.Numeric(Id, MeasurementScale.Ratio, new NumericDomain<double>(0, 1)));
        using var buffer = new MemoryStream();
        Assert.Throws<NotSupportedException>(() => CatalogueJson.Write(buffer, catalogue));
        Assert.Equal(0, buffer.Length);
    }

    private static string Envelope(string definitions) => $$"""{"format":1,"definitions":[{{definitions}}]}""";

    private static string Bounds(string token) =>
        Numeric.Replace("\"minimum\":0,\"maximum\":1", $"\"minimum\":{token},\"maximum\":{token}", StringComparison.Ordinal);

    private static VariableCatalogue Read(string json, CatalogueJsonLimits? limits = null)
    {
        using var buffer = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return CatalogueJson.Read(buffer, limits ?? Limits);
    }

    private static void CheckRoundTrip(VariableCatalogue original)
    {
        using var stream = new MemoryStream();
        CatalogueJson.Write(stream, original);
        stream.Position = 0;
        var restored = CatalogueJson.Read(stream, Limits);
        Assert.Equal(original.Definitions.Count, restored.Definitions.Count);
        foreach (var (a, b) in original.Definitions.Zip(restored.Definitions))
        {
            var comparison = DefinitionCompatibility.Compare(a, b);
            Assert.True(comparison.HasSameId);
            Assert.True(comparison.HasSameRepresentation);
            Assert.Equal(a.Metadata, b.Metadata);
            Assert.Equal(a.DescribeDomain().Categories, b.DescribeDomain().Categories);
        }

        using var next = new MemoryStream();
        CatalogueJson.Write(next, restored);
        Assert.Equal(stream.ToArray(), next.ToArray());
    }
}
