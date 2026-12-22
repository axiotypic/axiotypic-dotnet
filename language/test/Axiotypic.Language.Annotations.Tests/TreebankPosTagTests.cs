// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Language.Annotations;

public class TreebankPosTagTests
{
    [Theory]
    [MemberData(nameof(Tags))]
    public void Parse_valid_tags(string tagStr)
    {
        var tag = TreebankPosTag.ParseInvariant(tagStr);
        Assert.NotEqual(default, tag);
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Serialize_deserialize(string tagStr)
    {
        var tag = TreebankPosTag.ParseInvariant(tagStr);
        AssertJson.Roundtrip(tag);
    }

    /// <summary>
    /// Checks tag round trips with encoders that differ in how they escape quotation marks.
    /// </summary>
    [Theory]
    [MemberData(nameof(TagsAndEncoders))]
    public void Serialize_deserialize_with_encoder(string tagStr, JsonSerializerOptions options)
    {
        var tag = TreebankPosTag.ParseInvariant(tagStr);
        AssertJson.Roundtrip(tag, options);
    }

    /// <summary>
    /// Checks that the longest known tag fits <see cref="TreebankPosTag.MaxSerializedCharLength"/>
    /// and round-trips with each supported encoder.
    /// </summary>
    [Fact]
    public void Longest_tag_fits_the_declared_limit()
    {
        var longest = TreebankPosTag.All.MaxBy(tag => tag.ToString().Length);

        Assert.Equal(TreebankPosTag.MaxSerializedCharLength, longest.ToString().Length);

        AssertJson.Roundtrip(longest);
        AssertJson.Roundtrip(longest, AssertJson.UnicodeRangesAll);
        AssertJson.Roundtrip(longest, AssertJson.RelaxedJsonEscaping);
    }

    public static TheoryData<string> Tags =>
        new(TreebankPosTag.All.Select(tag => tag.ToString()).Order(StringComparer.Ordinal));

    public static TheoryData<string, JsonSerializerOptions> TagsAndEncoders()
    {
        var data = new TheoryData<string, JsonSerializerOptions>();

        foreach (var tag in TreebankPosTag.All.Select(tag => tag.ToString()).Order(StringComparer.Ordinal))
        {
            data.Add(tag, AssertJson.UnicodeRangesAll);
            data.Add(tag, AssertJson.RelaxedJsonEscaping);
        }

        return data;
    }
}
