// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Language.Annotations;

public class EditedCollectionTests
{
    [Fact]
    public void JsonRefusesANullCommentAddedAfterConstruction()
    {
        var sentence = Sentence.FromConllu("# note");
        ((ICollection<string>)sentence.Comments).Add(null!);

        Assert.Throws<FormatException>(() => JsonSerializer.Serialize(sentence));
    }

    [Fact]
    public void ConlluRefusesANullCommentAddedAfterConstruction()
    {
        var sentence = Sentence.FromConllu("# note");
        ((ICollection<string>)sentence.Comments).Add(null!);

        Assert.Throws<FormatException>(() => sentence.ToString());
        Assert.Throws<FormatException>(() => sentence.TryFormat(new char[100], out _, default, null));
    }

    [Fact]
    public void JsonRefusesANullSentenceAddedAfterConstruction()
    {
        var document = new Document { Sentences = [Sentence.FromConllu("# note")] };
        ((ICollection<Sentence>)document.Sentences).Add(null!);

        Assert.Throws<FormatException>(() => JsonSerializer.Serialize(document));
    }

    [Fact]
    public void HashingRefusesANullSentenceAddedAfterConstruction()
    {
        var document = new Document { Sentences = [Sentence.FromConllu("# note")] };
        ((ICollection<Sentence>)document.Sentences).Add(null!);

        Assert.Throws<FormatException>(() => document.GetRepeatableHashCode());
    }
}
