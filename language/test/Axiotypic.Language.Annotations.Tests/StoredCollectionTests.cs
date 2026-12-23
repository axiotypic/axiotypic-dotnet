// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Collections.Generic;
using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

// ReadOnlyValueCollection accepts edits through ICollection, which skip the checks of the type that stores it.
public class StoredCollectionTests
{
    private const string Row = "1\ta\ta\tNOUN\t_\tCase=Acc\t_\t_\t_\tGloss=a";

    [Fact]
    public void AnEmptySentenceRefusesEdits()
    {
        var sentence = Sentence.FromConllu("");
        var token = Token.ParseInvariant(Row);
        Assert.Empty(sentence.Words);

        AssertRefusesEdits(sentence.Tokens, token);
        AssertRefusesEdits(sentence.Comments, "# a");

        Assert.Empty(sentence.Words);
        Assert.Single((sentence with { Tokens = [token] }).Words);
    }

    [Fact]
    public void ACommentAddedInPlaceIsCheckedWhenItIsWritten()
    {
        var sentence = Sentence.FromConllu("# a\n" + Row);
        var comments = (ICollection<string>)sentence.Comments;

        comments.Add("# b");
        Assert.Equal(["# a", "# b"], Sentence.FromConllu(sentence.ToString()).Comments);
        Assert.Equal(sentence, JsonSerializer.Deserialize<Sentence>(JsonSerializer.Serialize(sentence)));

        comments.Add("# \uD800");
        Assert.Throws<FormatException>(() => sentence.ToString());
        Assert.Throws<FormatException>(() => JsonSerializer.Serialize(sentence));
        Assert.Throws<FormatException>(() => JsonSerializer.Serialize(new Document { Sentences = [sentence] }));
    }

    [Fact]
    public void AFeatureAndAnAttributeRefuseEdits()
    {
        var name = new AlphaNumericCode("Case");
        var acc = new AlphaNumericCode("Acc");
        IEnumerable<AlphaNumericCode> codes = new List<AlphaNumericCode> { acc };
        IEnumerable<CharSequence> texts = new List<CharSequence> { "a" };

        foreach (var feature in new[] { WordFeature.ParseInvariant("Case=Acc"), new(name, [acc]), new(name, null, codes) })
        {
            AssertRefusesEdits(feature.Values, default);
            Assert.Equal("Case=Acc", feature.ToString());
        }

        foreach (var attribute in new[] { AttributeValue.ParseInvariant("Gloss=a"), new("Gloss", ["a"]), new("Gloss", texts) })
        {
            AssertRefusesEdits(attribute.Values, "\uD800");
            Assert.Equal("Gloss=a", attribute.ToString());
        }

        AssertRefusesEdits(AttributeValue.ParseInvariant("Flag").Values, "a");
    }

    [Fact]
    public void AnEditToTheSourceDoesNotChangeAFeatureOrAnAttribute()
    {
        var codes = new ReadOnlyValueCollection<AlphaNumericCode>([new("Acc")]);
        var texts = new ReadOnlyValueCollection<CharSequence>(["a"]);
        var feature = new WordFeature(new("Case"), codes);
        var attribute = new AttributeValue("Gloss", texts);

        ((ICollection<AlphaNumericCode>)codes).Clear();
        ((ICollection<CharSequence>)texts).Add("b|c");

        Assert.Equal("Case=Acc", feature.ToString());
        Assert.Equal("Gloss=a", attribute.ToString());
    }

    private static void AssertRefusesEdits<T>(ReadOnlyValueCollection<T> collection, T item)
    {
        ICollection<T> editable = collection;

        Assert.True(editable.IsReadOnly);
        Assert.Throws<NotSupportedException>(() => editable.Add(item));
        Assert.Throws<NotSupportedException>(editable.Clear);
        Assert.Throws<NotSupportedException>(() => editable.Remove(item));
    }
}
