// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Language.Annotations;

public class LongTextTests
{
    private static readonly string s_long = new('a', 1000);
    private static readonly string s_attributes = string.Join('|', Enumerable.Range(1, 100).Select(i => $"Name{i}={s_long}"));
    private static readonly string s_row = $"1\t{s_long}\t{s_long}\tNOUN\t_\t_\t0\troot\t_\t{s_attributes}";

    [Fact]
    public void AFeatureIsWrittenInFull()
    {
        var text = "Name=" + string.Join(',', Enumerable.Range(100, 200).Select(i => $"Value{i}"));
        Assert.Equal(text, WordFeature.ParseInvariant(text).ToString());
    }

    [Fact]
    public void AnAttributeIsWrittenInFull()
    {
        var text = $"Name={s_long},{s_long}";
        Assert.Equal(text, AttributeValue.ParseInvariant(text).ToString());
    }

    [Fact]
    public void AnAttributeTooLongToCountDoesNotBecomeAnEmptyJsonString()
    {
        // The name, separators and repeated value occupy exactly 2^31 characters when written.
        CharSequence value = new string('a', 65_535);
        var attribute = new AttributeValue(new string('b', 65_536), Enumerable.Repeat(value, 32_767));

        Assert.Throws<OverflowException>(() => JsonSerializer.Serialize(attribute));
    }

    [Fact]
    public void AWordAndATokenAreWrittenInFull()
    {
        Assert.Equal(s_row, Word.Parse(s_row, CultureInfo.InvariantCulture).ToString());
        Assert.Equal(s_row, Token.ParseInvariant(s_row).ToString());

        var multiword = $"1-2\t{s_long}\t_\t_\t_\t_\t_\t_\t_\t{s_attributes}\n{s_row}\n2{s_row[1..]}";
        Assert.Equal(multiword, Token.ParseInvariant(multiword).ToString());
    }

    [Fact]
    public void ASentenceIsWrittenInFull()
    {
        var text = $"# sent_id = 1\n# text = a\n# {s_long}\n{s_row}\n\n";
        Assert.Equal(text, Sentence.FromConllu(text).ToString());
    }
}
