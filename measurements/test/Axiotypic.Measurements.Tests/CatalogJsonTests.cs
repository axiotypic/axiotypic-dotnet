// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Axiotypic.Values.Units;

namespace Axiotypic.Measurements.Tests;

public class CatalogJsonTests
{
    private static readonly CatalogJsonLimits Limits = new(16384, 12, 20, 20);
    private static readonly DefinitionId Id = new("x", 1);
    private const string Numeric = """{"key":"x","revision":1,"scale":"ratio","valueType":"decimal","domain":{"kind":"numeric","minimum":0,"maximum":1}}""";

    [Fact]
    public void DefinitionsCanBeEmbeddedAndResolvedWithoutKnowingTheStoredType()
    {
        using var source = JsonDocument.Parse("[" + Numeric + "]");
        var catalog = CatalogJson.ReadDefinitions(source.RootElement, 1, 0);
        Assert.True(catalog.TryGetDefinition(Id, out var definition));
        Assert.Same(catalog.Resolve<decimal>(Id), definition);
        Assert.False(catalog.TryGetDefinition(new DefinitionId("x", 2), out _));
        CatalogJson.CheckPortable(definition);
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output))
        {
            CatalogJson.WriteDefinitions(writer, catalog);
        }

        using var array = JsonDocument.Parse(output.ToArray());
        var restored = CatalogJson.ReadDefinitions(array.RootElement, 1, 0);
        Assert.Equal(1m, restored.Resolve<decimal>(Id).DescribeDomain().Maximum);
        Assert.Equal("$.definitions", Assert.Throws<JsonException>(() =>
            CatalogJson.ReadDefinitions(array.RootElement, 0, 0)).Path);
        Assert.Throws<ArgumentOutOfRangeException>(() => CatalogJson.ReadDefinitions(array.RootElement, 1, -1));
    }

    [Fact]
    public void SharedFixturePreservesOrderMetadataAndUnits()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "catalogue-v1.json"));
        var definitions = CatalogJson.Read(source, Limits);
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
        var catalog = VariableCatalog.Create(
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
        CheckRoundTrip(catalog);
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
    [InlineData("""{"format":1,"definitions":[],"\u0066ormat":1}""", "$.format")]
    [InlineData("""{"format":2,"definitions":[]}""", "$.format")]
    [InlineData("""{"format":1}""", "$.definitions")]
    [InlineData("""{"format":1,"definitions":[null]}""", "$.definitions[0]")]
    [InlineData("""{"format":1,"definitions":[{"key":"x","key":"x"}]}""", "$.definitions[0].key")]
    public void OnlyCatalogFilesWithUniqueKnownFieldsAreAccepted(string json, string path)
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
    [InlineData("\"minimum\":0", "\"minimum\":2", "domain.maximum")]
    [InlineData("\"key\":", "\"unit\":\"Cel\",\"quantityKind\":\"temperature\",\"key\":", "scale")]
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
    public void DuplicateCodesPointToTheOffendingCodebook()
    {
        const string duplicate = """
            {"key":"y","revision":1,"scale":"ordinal","valueType":"decimal",
            "domain":{"kind":"categorical","categories":[
            {"key":"a","code":1,"label":"A"},{"key":"b","code":1.0,"label":"B"}]}}
            """;
        var error = Assert.Throws<JsonException>(() => Read(Envelope(Numeric + "," + duplicate)));
        Assert.Equal("$.definitions[1].domain.categories", error.Path);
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

    [Theory]
    [InlineData("nominal", "b3,a1", "categories[0].code")]
    [InlineData("nominal", "c2,a1", "categories[0].key")]
    [InlineData("nominal", "a1", "categories")]
    [InlineData("ordinal", "b2,a1", "categories[0].key")]
    [InlineData("ordinal", "a1,b3", "categories[1].code")]
    public void AConflictPointsAtTheCategoryInTheLaterDefinition(string scale, string changed, string path)
    {
        var error = Assert.Throws<JsonException>(() => Read(Envelope(Codebook("a1,b2") + "," + Codebook(changed))));
        Assert.Equal("$.definitions[1].domain." + path, error.Path);

        string Codebook(string categories)
        {
            var entries = categories.Split(',').Select(c => $$"""{"key":"{{c[0]}}","code":{{c[1..]}},"label":"L"}""");
            return $$$"""
                {"key":"x","revision":1,"scale":"{{{scale}}}","valueType":"int32",
                "domain":{"kind":"categorical","categories":[{{{string.Join(',', entries)}}}]}}
                """;
        }
    }

    [Fact]
    public void AllInputLimitsAreEnforcedIncludingAcrossCodebooks()
    {
        var json = Envelope(Numeric);
        Assert.Single(Read(json, new CatalogJsonLimits(json.Length, 4, 1, 0)).Definitions);
        Assert.Throws<JsonException>(() => Read(json, new CatalogJsonLimits(json.Length - 1, 4, 1, 0)));
        Assert.ThrowsAny<JsonException>(() => Read(json, new CatalogJsonLimits(2048, 3, 1, 0)));
        Assert.Throws<JsonException>(() => Read(json, new CatalogJsonLimits(2048, 4, 0, 0)));
        var choices = """{"key":"x","revision":1,"scale":"nominal","valueType":"byte","domain":{"kind":"categorical","categories":[{"key":"zero","code":0,"label":"Zero"}]}}""";
        var pair = Envelope(choices + "," + choices);
        var error = Assert.Throws<JsonException>(() => Read(pair, new CatalogJsonLimits(2048, 8, 2, 1)));
        Assert.Equal("$.definitions[1].domain.categories", error.Path);
        Assert.Throws<ArgumentOutOfRangeException>(() => new CatalogJsonLimits(0, 4, 1, 1));
    }

    [Fact]
    public void UnsupportedTypesFailBeforeAnyOutput()
    {
        var catalog = VariableCatalog.Create(Variable.Numeric(Id, MeasurementScale.Ratio, new NumericDomain<double>(0, 1)));
        using var buffer = new MemoryStream();
        Assert.Throws<NotSupportedException>(() => CatalogJson.Write(buffer, catalog));
        Assert.Equal(0, buffer.Length);
    }

    [Fact]
    public void ADefinitionThatACatalogRefusesIsNotPortable()
    {
        var other = new OtherDefinition(Variable.Numeric(Id, MeasurementScale.Ratio, new NumericDomain<int>(0, 1)));
        CatalogJson.CheckPortable(other.Source);
        Assert.Throws<ArgumentException>(() => VariableCatalog.Create(other));
        Assert.Throws<NotSupportedException>(() => CatalogJson.CheckPortable(other));
    }

    private sealed class OtherDefinition(IVariableDefinition source) : IVariableDefinition
    {
        public IVariableDefinition Source => source;

        public DefinitionId Id => source.Id;

        public MeasurementScale Scale => source.Scale;

        public Type ValueType => source.ValueType;

        public UnitDefinition? StorageUnit => source.StorageUnit;

        public VariableMetadata Metadata => source.Metadata;

        public DomainKind DomainKind => throw new InvalidOperationException("Unexpected inspection of a foreign definition.");

        public DomainDescription DescribeDomain() => source.DescribeDomain();
    }

    private static string Envelope(string definitions) => $$"""{"format":1,"definitions":[{{definitions}}]}""";

    private static string Bounds(string token) =>
        Numeric.Replace("\"minimum\":0,\"maximum\":1", $"\"minimum\":{token},\"maximum\":{token}", StringComparison.Ordinal);

    private static VariableCatalog Read(string json, CatalogJsonLimits? limits = null)
    {
        using var buffer = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return CatalogJson.Read(buffer, limits ?? Limits);
    }

    private static void CheckRoundTrip(VariableCatalog original)
    {
        using var stream = new MemoryStream();
        CatalogJson.Write(stream, original);
        stream.Position = 0;
        var restored = CatalogJson.Read(stream, Limits);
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
        CatalogJson.Write(next, restored);
        Assert.Equal(stream.ToArray(), next.ToArray());
    }
}
