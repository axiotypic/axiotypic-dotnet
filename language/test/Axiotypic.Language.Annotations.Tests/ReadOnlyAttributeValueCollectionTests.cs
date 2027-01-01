// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Language.Annotations.Serialization;

namespace Axiotypic.Language.Annotations;

public class ReadOnlyAttributeValueCollectionTests
{
    // Every caller shares this instance, so a change through ICollection<T> would reach all of them.
    [Fact]
    public void Empty_RejectsChanges()
    {
        ICollection<AttributeValue> empty = ReadOnlyAttributeValueCollection.Empty;

        Assert.True(empty.IsReadOnly);
        _ = Assert.Throws<NotSupportedException>(() => empty.Add(AttributeValue.ParseInvariant("SpaceAfter=No")));
        _ = Assert.Throws<NotSupportedException>(empty.Clear);
        Assert.Empty(ReadOnlyAttributeValueCollection.Empty);
    }

    [Fact]
    public void NewCollections_RejectWrites()
    {
        Check([]);
        Check(new());
        Check(new(ReadOnlyAttributeValueCollection.Empty));
        Check(JsonSerializer.Deserialize<ReadOnlyAttributeValueCollection>("[]")!);
        Check(JsonSerializer.Deserialize<ReadOnlyAttributeValueCollection>("""["SpaceAfter=No"]""")!);
        Check(ReadOnlyAttributeValueCollection.ParseInvariant("SpaceAfter=No"));

        static void Check(ReadOnlyAttributeValueCollection collection)
        {
            ICollection<AttributeValue> items = collection;
            var before = collection.ToString();

            Assert.True(items.IsReadOnly);
            _ = Assert.Throws<NotSupportedException>(() => items.Add(AttributeValue.ParseInvariant("SpaceAfter=No")));
            _ = Assert.Throws<NotSupportedException>(items.Clear);
            Assert.Equal(before, collection.ToString());
        }
    }

    [Fact]
    public void Parse_KeepsTheOrderOfTheText()
    {
        const string text = "SpaceAfter=No|Gloss=house|Translit=dom|Lang=en";
        var col = ReadOnlyAttributeValueCollection.ParseInvariant(text);

        Assert.Equal(text.Split('|'), col.Select(attribute => attribute.ToString()));
        Assert.Equal(text, col.ToString());
        Assert.NotEqual(col, ReadOnlyAttributeValueCollection.ParseInvariant("Gloss=house|SpaceAfter=No|Translit=dom|Lang=en"));
    }

    [Fact]
    public void Deserialize_ReadsTheAttributes()
    {
        var col = JsonSerializer.Deserialize<ReadOnlyAttributeValueCollection>("[\"Lang=en\",\"SpaceAfter=No\"]");

        Assert.Equal(ReadOnlyAttributeValueCollection.ParseInvariant("Lang=en|SpaceAfter=No"), col);
    }

    [Fact]
    public void DuplicateNameIsAbsentFromTheJsonError()
    {
        const string json = """["PrivateName=a","PrivateName=b"]""";

        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyAttributeValueCollection>(json));

        Assert.DoesNotContain("PrivateName", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Read_RefusesAnArrayWithoutAClosingBracket()
    {
        var converter = new JsonKeyedCollectionConverter<ReadOnlyAttributeValueCollection, AttributeValue, JsonStringAttributeValueConverter>();

        Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader("[\"Lang=en\""u8, isFinalBlock: false, state: default);
            Assert.True(reader.Read());
            _ = converter.Read(ref reader, typeof(ReadOnlyAttributeValueCollection), JsonSerializerOptions.Default);
        });
    }
}
