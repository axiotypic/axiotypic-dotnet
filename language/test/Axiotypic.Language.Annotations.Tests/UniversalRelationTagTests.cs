// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Language.Annotations;

public sealed class UniversalRelationTagTests
{
    [Theory]
    [MemberData(nameof(Tags))]
    public void Parse_valid_tags(string tagStr)
    {
        var tag = UniversalRelationTag.ParseInvariant(tagStr);
        Assert.NotEqual(default, tag);
        Assert.Equal(tagStr, tag.ToStringInvariant());
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Serialize_deserialize(string tagStr)
    {
        var tag = UniversalRelationTag.ParseInvariant(tagStr);
        var json = JsonSerializer.Serialize(tag);
        var deserialized = JsonSerializer.Deserialize<UniversalRelationTag>(json);
        Assert.Equal(tag, deserialized);
    }

    [Fact]
    public void TryParse_rejects_unknown_value()
    {
        Assert.False(UniversalRelationTag.TryParse("not-a-relation", out _));
    }

    [Theory]
    [InlineData("unknown:gen")]
    [InlineData("dobj:gen")]
    [InlineData(":gen")]
    [InlineData("nmod:")]
    [InlineData("nmod:Gen")]
    [InlineData("nmod:gen:case")]
    [InlineData("nmod:gen2")]
    [InlineData("nmod:gen-case")]
    [InlineData("nmod:abcdefghijklmnopqrstuvwxyzab")]
    public void RejectsInvalidSubtypes(string tag)
    {
        Assert.False(UniversalRelationTag.TryParse(tag, out _));
    }

    [Fact]
    public void SentenceReadsAndWritesLanguageSpecificRelations()
    {
        const string row = "1\tAnnas\tAnna\tPROPN\t_\t_\t2\tnmod:gen\t_\t_";
        var sentence = Sentence.FromConllu(row + "\n2\tBuch\tBuch\tNOUN\t_\t_\t0\troot\t_\t_");

        Assert.Equal("nmod:gen", sentence.Words[0].Relation?.ToString());
        Assert.Equal(row, sentence.Words[0].ToString());
    }

    // The semi-mandatory subtypes at https://universaldependencies.org/u/dep/index.html.
    [Theory]
    [InlineData("acl:relcl")]
    [InlineData("advcl:relcl")]
    [InlineData("aux:pass")]
    [InlineData("csubj:outer")]
    [InlineData("csubj:pass")]
    [InlineData("expl:impers")]
    [InlineData("expl:pass")]
    [InlineData("expl:pv")]
    [InlineData("nsubj:outer")]
    [InlineData("nsubj:pass")]
    [InlineData("obl:agent")]
    public void All_has_the_semi_mandatory_subtypes(string tag)
    {
        Assert.Contains(tag, UniversalRelationTag.All.Select(relation => relation.ToString()));
    }

    [Fact]
    public void Repeatable_hash_is_stable_for_equal_values()
    {
        var a = UniversalRelationTag.NominalSubject;
        var b = UniversalRelationTag.ParseInvariant("nsubj");
        Assert.Equal(a.GetRepeatableHashCode(), b.GetRepeatableHashCode());
    }

    [Fact]
    public void Repeatable_hash_differs_between_distinct_relations()
    {
        Assert.NotEqual(
            UniversalRelationTag.NominalSubject.GetRepeatableHashCode(),
            UniversalRelationTag.Object.GetRepeatableHashCode());
    }

    public static readonly TheoryData<string> Tags =
    [
        "acl",
        "acl:relcl",
        "advcl",
        "advmod",
        "amod",
        "appos",
        "aux",
        "case",
        "cc",
        "ccomp",
        "conj",
        "cop",
        "det",
        "mark",
        "nmod",
        "nmod:gen",
        "nmod:abcdefghijklmnopqrstuvwxyza",
        "nsubj",
        "nsubj:pass",
        "nummod",
        "obj",
        "obl",
        "punct",
        "root",
        "xcomp",
    ];
}
