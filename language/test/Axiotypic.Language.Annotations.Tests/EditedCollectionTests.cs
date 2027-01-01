// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Collections.Generic;

namespace Axiotypic.Language.Annotations;

public class EditedCollectionTests
{
    [Fact]
    public void JsonRefusesANullCommentAddedAfterConstruction()
    {
        var comments = new List<string> { "# note" };
        var sentence = Sentence.FromConllu("") with { Comments = new ReadOnlyView<string>(comments) };
        comments.Add(null!);

        Assert.Throws<FormatException>(() => JsonSerializer.Serialize(sentence));
    }

    [Fact]
    public void ConlluRefusesANullCommentAddedAfterConstruction()
    {
        var comments = new List<string> { "# note" };
        var sentence = Sentence.FromConllu("") with { Comments = new ReadOnlyView<string>(comments) };
        comments.Add(null!);

        Assert.Throws<FormatException>(() => sentence.ToString());
        Assert.Throws<FormatException>(() => sentence.TryFormat(new char[100], out _, default, null));
    }

    [Fact]
    public void JsonRefusesANullSentenceAddedAfterConstruction()
    {
        var sentences = new List<Sentence> { Sentence.FromConllu("# note") };
        var document = new Document { Sentences = new ReadOnlyView<Sentence>(sentences) };
        sentences.Add(null!);

        Assert.Throws<FormatException>(() => JsonSerializer.Serialize(document));
    }

    [Fact]
    public void HashingRefusesANullSentenceAddedAfterConstruction()
    {
        var sentences = new List<Sentence> { Sentence.FromConllu("# note") };
        var document = new Document { Sentences = new ReadOnlyView<Sentence>(sentences) };
        sentences.Add(null!);

        Assert.Throws<FormatException>(() => document.GetRepeatableHashCode());
    }
}

// A derived collection can still reflect edits to its backing list.
internal sealed class ReadOnlyView<T>(List<T> items) : ReadOnlyValueCollection<T>(items, CollectionOwnership.Transfer);
