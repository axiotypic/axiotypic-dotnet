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
    public void NewCollections_CanBeFilled()
    {
        CheckCanBeFilled([]);
        CheckCanBeFilled(new());
        CheckCanBeFilled(new(ReadOnlyAttributeValueCollection.Empty));
        CheckCanBeFilled(JsonSerializer.Deserialize<ReadOnlyAttributeValueCollection>("[]")!);

        static void CheckCanBeFilled(ReadOnlyAttributeValueCollection collection)
        {
            ICollection<AttributeValue> items = collection;

            Assert.False(items.IsReadOnly);
            items.Add(AttributeValue.ParseInvariant("SpaceAfter=No"));
            Assert.Equal("SpaceAfter=No", collection.ToString());

            // Check before Clear, which would hide storage that a copy shares with Empty.
            Assert.Empty(ReadOnlyAttributeValueCollection.Empty);

            items.Clear();
            Assert.Empty(collection);
        }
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
