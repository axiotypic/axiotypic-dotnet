// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Collections.Generic;
using Axiotypic.Globalization;

namespace Axiotypic.Language.Annotations;

public sealed class DocumentTests
{
    [Fact]
    public void Default_sentences_is_empty()
    {
        var doc = new Document { Sentences = [] };
        Assert.Empty(doc.Sentences);
        Assert.Null(doc.Id);
        Assert.Null(doc.Language);
    }

    [Fact]
    public void Serialize_roundtrip_with_no_sentences()
    {
        var doc = new Document
        {
            Id = "doc-1",
            Language = LanguageTag.EnglishUk,
            Sentences = [],
        };

        var json = JsonSerializer.Serialize(doc);
        var back = JsonSerializer.Deserialize<Document>(json);

        Assert.NotNull(back);
        Assert.Equal(doc.Id, back.Id);
        Assert.Equal(doc.Language, back.Language);
        Assert.Empty(back.Sentences);
    }

    [Fact]
    public void AnnotatedSentenceSurvivesJsonWithItsLanguageAndDependencies()
    {
        var sentence = Sentence.FromConllu(
            "# text = Birds fly.\n" +
            "1\tBirds\tbird\tNOUN\tNNS\tNumber=Plur\t2\tnsubj\t_\t_\n" +
            "2\tfly\tfly\tVERB\tVBP\tTense=Pres\t0\troot\t_\tSpaceAfter=No\n" +
            "3\t.\t.\tPUNCT\t.\t_\t2\tpunct\t_\t_");
        var document = new Document { Language = LanguageTag.EnglishUk, Sentences = [sentence] };

        var json = JsonSerializer.Serialize(document);
        var copy = JsonSerializer.Deserialize<Document>(json);

        Assert.NotNull(copy);
        Assert.Equal(document, copy);
        Assert.Equal(document.GetRepeatableHashCode(), copy.GetRepeatableHashCode());
        var words = Assert.Single(copy.Sentences).Words;
        Assert.Equal("bird", words[0].Lemma?.ToString());
        Assert.Equal(2, words[0].HeadIndex);
        Assert.Equal(0, words[1].HeadIndex);
        Assert.Equal("Number=Plur", words[0].Features[UniversalFeatureName.Number].ToString());
    }

    [Fact]
    public void Repeatable_hash_is_stable_for_equal_documents()
    {
        var a = new Document
        {
            Id = "doc-1",
            Language = LanguageTag.EnglishUk,
            Sentences = new ReadOnlyValueCollection<Sentence>([]),
        };

        var b = new Document
        {
            Id = "doc-1",
            Language = LanguageTag.EnglishUk,
            Sentences = new ReadOnlyValueCollection<Sentence>([]),
        };

        Assert.Equal(a.GetRepeatableHashCode(), b.GetRepeatableHashCode());
    }

    [Fact]
    public void Repeatable_hash_depends_on_the_order_and_number_of_sentences()
    {
        var first = Sentence.FromConllu("1\tYes\tyes\tINTJ\t_\t_\t0\troot\t_\t_");
        var second = Sentence.FromConllu("1\tNo\tno\tINTJ\t_\t_\t0\troot\t_\t_");
        ulong[] hashes =
        [
            new Document { Sentences = [] }.GetRepeatableHashCode(),
            new Document { Sentences = [first, second] }.GetRepeatableHashCode(),
            new Document { Sentences = [second, first] }.GetRepeatableHashCode(),
            new Document { Sentences = [first, first] }.GetRepeatableHashCode(),
            new Document { Sentences = [second, second] }.GetRepeatableHashCode(),
        ];
        Assert.Equal(hashes.Length, hashes.Distinct().Count());
    }

    [Fact]
    public void Repeatable_hash_differs_when_id_changes()
    {
        var a = new Document { Id = "doc-1", Sentences = [] };
        var b = new Document { Id = "doc-2", Sentences = [] };
        Assert.NotEqual(a.GetRepeatableHashCode(), b.GetRepeatableHashCode());
    }

    [Fact]
    public void Repeatable_hash_differs_when_language_changes()
    {
        var a = new Document { Language = LanguageTag.EnglishUk, Sentences = [] };
        var b = new Document { Language = LanguageTag.EnglishUs, Sentences = [] };
        Assert.NotEqual(a.GetRepeatableHashCode(), b.GetRepeatableHashCode());
    }
}
