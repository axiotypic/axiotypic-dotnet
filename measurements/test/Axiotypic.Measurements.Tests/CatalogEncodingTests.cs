// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;

namespace Axiotypic.Measurements.Tests;

public class CatalogEncodingTests
{
    private static readonly CatalogJsonLimits Limits = new(8192, 10, 10, 20);
    private const string Empty = """{"format":1,"definitions":[]}""";

    [Theory]
    [InlineData("""{"format":1,"definitions":[],"\uD800":0}""", "$")]
    [InlineData("""{"format":1,"definitions":[{"\uDC00":1}]}""", "$.definitions[0]")]
    [InlineData("""
        {"format":1,"definitions":[{"key":"a","revision":1,"scale":"ordinal","valueType":"int32",
        "domain":{"kind":"numeric","\uD800":1}}]}
        """, "$.definitions[0].domain")]
    public void InvalidPropertyNamesHaveTheContainingObjectPath(string text, string path)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        var ex = Assert.Throws<JsonException>(() => CatalogJson.Read(stream, Limits));
        Assert.Equal(path, ex.Path);
        Assert.IsType<InvalidOperationException>(ex.InnerException);
    }

    [Theory]
    [InlineData("other name", "other name")]
    [InlineData("\\u001B[31mred", "?")]
    [InlineData("a\\nERROR", "?")]
    [InlineData("\\u202Eright to left", "?")]
    public void AnUnknownNameCannotAddControlCharactersToAPath(string name, string shown)
    {
        AssertPath(name, shown);
    }

    [Theory]
    [InlineData(64, true)]
    [InlineData(65, false)]
    public void ALongUnknownNameIsLeftOutOfAPath(int length, bool isShown)
    {
        var name = new string('a', length);
        AssertPath(name, isShown ? name : "?");
    }

    [Fact]
    public void RawInvalidUtf8InANameIsAJsonError()
    {
        using var stream = new MemoryStream([.. "{\""u8, 0xff, .. "\":0}"u8]);
        var ex = Assert.Throws<JsonException>(() => CatalogJson.Read(stream, Limits));
        Assert.Equal("$", ex.Path);
    }

    [Fact]
    public void ALeadingBomCountsTowardTheLimitAndIsNotWrittenBack()
    {
        byte[] bytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Empty)];
        using var stream = new MemoryStream(bytes);
        var catalog = CatalogJson.Read(stream, new CatalogJsonLimits(bytes.Length, 4, 0, 0));
        Assert.Equal(Empty, Encoding.UTF8.GetString(Write(catalog)));
        stream.Position = 0;
        Assert.Throws<JsonException>(() => CatalogJson.Read(stream, new CatalogJsonLimits(bytes.Length - 1, 4, 0, 0)));
    }

    [Fact]
    public void ASeekableDocumentOverTheByteLimitIsRejectedBeforeReading()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("prefix" + Empty));
        stream.Position = 6;
        var error = Assert.Throws<JsonException>(() =>
            CatalogJson.Read(stream, new CatalogJsonLimits(Empty.Length - 1, 4, 0, 0)));
        Assert.Equal("$", error.Path);
        Assert.Equal(6, stream.Position);
        Assert.Empty(CatalogJson.Read(stream, new CatalogJsonLimits(Empty.Length, 4, 0, 0)).Definitions);
    }

    [Fact]
    public void ShortReadsWithoutALengthStillEnforceTheByteLimit()
    {
        using var exact = new ShortStream();
        Assert.Empty(CatalogJson.Read(exact, new CatalogJsonLimits(Empty.Length, 4, 0, 0)).Definitions);
        using var longer = new ShortStream();
        Assert.Throws<JsonException>(() => CatalogJson.Read(longer, new CatalogJsonLimits(Empty.Length - 1, 4, 0, 0)));
    }

    private sealed class ShortStream() : MemoryStream(Encoding.UTF8.GetBytes(Empty))
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 3)]);
    }

    [Fact]
    public void InvalidUnicodeFailsBeforeOutputEvenInTheLastDefinition()
    {
        var first = Variable.Numeric(new DefinitionId("first", 1), MeasurementScale.Ordinal, new NumericDomain<int>(1, 5));
        const string invalid = "a\uD800";
        Check(key: "k\uDC00");
        Check(categoryKey: invalid);
        Check(label: invalid);
        Check(code: invalid);
        Check(metadata: new VariableMetadata(PropertyKey: invalid));
        Check(metadata: new VariableMetadata(PopulationKey: invalid));
        Check(metadata: new VariableMetadata(Label: invalid));
        Check(metadata: new VariableMetadata(Description: invalid));

        void Check(string key = "second", string categoryKey = "a", string label = "A", string code = "ok",
            VariableMetadata? metadata = null)
        {
            var last = Variable.Categorical(new DefinitionId(key, 1), MeasurementScale.Nominal,
                [new Category<string>(categoryKey, code, label), new Category<string>("b", "a\uFFFD", "B")], metadata);
            using var stream = new MemoryStream();
            Assert.Throws<JsonException>(() => CatalogJson.Write(stream, VariableCatalog.Create(first, last)));
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void SupplementaryCharactersAndScaledDecimalsRoundTrip()
    {
        var id = new DefinitionId("answer\U0001F600", 1);
        var item = Variable.Categorical(id, MeasurementScale.Nominal, new Category<string>("yes", "\U0001F600", "Réponse <b>"));
        var score = Variable.Numeric(new DefinitionId("score", 1), MeasurementScale.Interval, new NumericDomain<decimal>(-1.500m, 1.50m));
        var decimalCodes = Variable.Categorical(new DefinitionId("code", 1), MeasurementScale.Ordinal,
            new Category<decimal>("a", 0.0100m, "A"), new Category<decimal>("b", 1e-28m, "B"));
        var bytes = Write(VariableCatalog.Create(item, score, decimalCodes));
        using var stream = new MemoryStream(bytes);
        var restored = CatalogJson.Read(stream, Limits);
        Assert.True(restored.Resolve<string>(id).Domain.Contains("\U0001F600"));
        Assert.True(DefinitionCompatibility.Compare(decimalCodes, restored.Resolve<decimal>(decimalCodes.Id)).HasSameRepresentation);
        Assert.Equal(bytes, Write(restored));
    }

    private static byte[] Write(VariableCatalog catalog)
    {
        using var stream = new MemoryStream();
        CatalogJson.Write(stream, catalog);
        return stream.ToArray();
    }

    private static void AssertPath(string name, string shown)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($$"""{"format":1,"definitions":[],"{{name}}":0}"""));
        Assert.Equal("$." + shown, Assert.Throws<JsonException>(() => CatalogJson.Read(stream, Limits)).Path);
    }
}
