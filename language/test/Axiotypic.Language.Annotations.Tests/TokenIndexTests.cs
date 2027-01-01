// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Language.Annotations.Serialization;

namespace Axiotypic.Language.Annotations;

public class TokenIndexTests
{
    [Theory]
    [InlineData("1", 1, 1, null)]
    [InlineData("2", 2, 2, null)]
    [InlineData("20", 20, 20, null)]
    [InlineData("2-3", 2, 3, null)]
    [InlineData("1.2", 1, 1, 2)]
    [InlineData("0.1", 0, 0, 1)]
    public void CanParseIds(string value, int start, int rangeEnd, int? subId)
    {
        var tokenId = TokenIndex.ParseInvariant(value);
        Assert.Equal(start, tokenId.Start);
        Assert.Equal(subId, tokenId.EmptyId);
        Assert.Equal(rangeEnd, tokenId.End);
    }

    [Theory]
    [InlineData("1", 1, null, null)]
    [InlineData("2", 2, 2, null)]
    [InlineData("20", 20, null, null)]
    [InlineData("2-3", 2, 3, null)]
    [InlineData("1.2", 1, null, 2)]
    [InlineData("0.1", 0, null, 1)]
    public void IdsToString(string value, int start, int? rangeEnd, int? subId)
    {
        var tokenId = new TokenIndex(start, rangeEnd, subId);

        var str = tokenId.ToString();

        Assert.Equal(value, str);
    }

    [Fact]
    public void FormattingUsesTheShortestSpellingOfAnIndex()
    {
        Assert.Equal("1", TokenIndex.ParseInvariant("01").ToString());
        Assert.Equal("3", TokenIndex.ParseInvariant("3-3").ToString());
        Assert.Equal("0.1", TokenIndex.ParseInvariant("0.01").ToString());
    }

    [Fact]
    public void TryParse_WithString()
    {
        var expected = new TokenIndex(1, 2);
        var result = TokenIndex.TryParse("1-2", null, out var actual);

        Assert.True(result);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("3-2")]
    [InlineData("0-2")]
    [InlineData("1.0")]
    [InlineData("1.-1")]
    [InlineData("0.0")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("1 - 2")]
    [InlineData("1-+2")]
    [InlineData("1. 2")]
    [InlineData("1-2-3")]
    [InlineData("1.2.3")]
    [InlineData("1.2-3")]
    [InlineData("1-2.3")]
    [InlineData("1\0")]
    [InlineData("1-2\0")]
    [InlineData("1.2\0")]
    [InlineData("\u0661")]
    public void TryParse_WithOutOfRangeOrMalformedInput_ReturnsFalseWithoutThrowing(string input)
    {
        var result = TokenIndex.TryParse(input, CultureInfo.InvariantCulture, out var actual);

        Assert.False(result);
        Assert.Equal(default, actual);
    }

    [Fact]
    public void ToString_WithLargeRange_DoesNotAssumeEightCharacterLimit()
    {
        var tokenId = new TokenIndex(int.MaxValue - 1, int.MaxValue);

        var str = tokenId.ToString();

        Assert.Equal("2147483646-2147483647", str);
    }

    [Fact]
    public void New_WithEndBeforeStart_ShouldThrowArgumentOutOfRangeException()
    {
        static void Act() => _ = new TokenIndex(2, 1);

        _ = Assert.Throws<ArgumentOutOfRangeException>(Act);
    }

    [Fact]
    public void New_WithNegativeEmptyId_ShouldThrowArgumentOutOfRangeException()
    {
        static void Act() => _ = new TokenIndex(1, emptyId: -1);

        _ = Assert.Throws<ArgumentOutOfRangeException>(Act);
    }

    [Theory]
    [MemberData(nameof(EqualsData))]
    public void Equals_ShouldReturnTrue(TokenIndex original, TokenIndex next)
    {
        Assert.Equal(original, next);
    }

    [Theory]
    [MemberData(nameof(NotEqualData))]
    public void NotEqual_ShouldReturnFalse(TokenIndex original, TokenIndex next)
    {
        Assert.NotEqual(original, next);
    }

    [Theory]
    [MemberData(nameof(GreaterThanData))]
    public void GreaterThan_ShouldReturnTrue(TokenIndex left, TokenIndex right)
    {
        Assert.True(left > right);
    }

    [Theory]
    [MemberData(nameof(LessThanData))]
    public void LessThan_ShouldReturnTrue(TokenIndex left, TokenIndex right)
    {
        Assert.True(left < right);
    }

    public static IEnumerable<TheoryDataRow<TokenIndex, TokenIndex>> EqualsData()
    {
        yield return (new TokenIndex(1), new TokenIndex(1));
        yield return (new TokenIndex(1, 4), new TokenIndex(1, 4));
        yield return (new TokenIndex(1, emptyId: 4), new TokenIndex(1, emptyId: 4));
    }

    public static IEnumerable<TheoryDataRow<TokenIndex, TokenIndex>> NotEqualData()
    {
        yield return (new TokenIndex(1), new TokenIndex(2));
        yield return (new TokenIndex(1), new TokenIndex(1, 4));
        yield return (new TokenIndex(1, 4), new TokenIndex(1, 5));
        yield return (new TokenIndex(1, 4), new TokenIndex(2, 4));
        yield return (new TokenIndex(1, emptyId: 1), new TokenIndex(1, emptyId: 2));
    }

    public static IEnumerable<TheoryDataRow<TokenIndex, TokenIndex>> LessThanData()
    {
        yield return (new TokenIndex(1), new TokenIndex(2));
        yield return (new TokenIndex(1, 2), new TokenIndex(1, 3));
        yield return (new TokenIndex(1, emptyId: 1), new TokenIndex(1, emptyId: 2));
    }

    public static IEnumerable<TheoryDataRow<TokenIndex, TokenIndex>> GreaterThanData()
    {
        yield return (new TokenIndex(2), new TokenIndex(1));
        yield return (new TokenIndex(1, 3), new TokenIndex(1, 2));
        yield return (new TokenIndex(1, emptyId: 2), new TokenIndex(1, emptyId: 1));
    }

    [Theory]
    [InlineData(0, null, null, "start")]
    [InlineData(-1, null, null, "start")]
    [InlineData(-1, null, 1, "start")]
    [InlineData(2, 0, null, "end")]
    [InlineData(2, -1, null, "end")]
    [InlineData(2, null, 0, "emptyId")]
    [InlineData(2, null, -1, "emptyId")]
    public void ConstructorNamesTheInvalidPart(int start, int? end, int? emptyId, string parameter)
    {
        Assert.Throws<ArgumentOutOfRangeException>(parameter, () => new TokenIndex(start, end, emptyId));
    }

    [Fact]
    public void ConversionsNameTheInvalidIndex()
    {
        Assert.Throws<ArgumentOutOfRangeException>("index", () => TokenIndex.FromInt32(0));
        Assert.Throws<ArgumentOutOfRangeException>("index", () => (TokenIndex)(-1));
    }

    [Fact]
    public void CannotCombineARangeWithAnEmptyNode()
    {
        var exception = Assert.Throws<ArgumentException>("end", () => new TokenIndex(1, 2, emptyId: 1));
        Assert.StartsWith("An index cannot have both a range and an empty-node number.", exception.Message, StringComparison.Ordinal);

        var node = new TokenIndex(2, 2, emptyId: 1);
        Assert.Equal(node, TokenIndex.ParseInvariant(node.ToString()));
    }

    [Fact]
    public void IndexPartsCanOnlyBeSetTogetherByTheConstructor()
    {
        Assert.False(typeof(TokenIndex).GetProperty(nameof(TokenIndex.Start))!.CanWrite);
        Assert.False(typeof(TokenIndex).GetProperty(nameof(TokenIndex.End))!.CanWrite);
        Assert.False(typeof(TokenIndex).GetProperty(nameof(TokenIndex.EmptyId))!.CanWrite);
    }

    [Fact]
    public void Json_RefusesADefaultThatCouldNotBeRead()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<TokenIndex>("\"0\""));
        Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(default(TokenIndex)));
        Assert.Throws<InvalidOperationException>(
            () => JsonSerializer.Serialize(new Dictionary<TokenIndex, int> { [default] = 1 }));
        Assert.Equal("null", JsonSerializer.Serialize<TokenIndex?>(null));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("3-5")]
    [InlineData("0.1")]
    public void Json_ReadsBackAValueAndAKey(string text)
    {
        var index = TokenIndex.ParseInvariant(text);

        var json = JsonSerializer.Serialize(index);
        Assert.Equal($"\"{text}\"", json);
        Assert.Equal(index, JsonSerializer.Deserialize<TokenIndex>(json));

        json = JsonSerializer.Serialize(new Dictionary<TokenIndex, int> { [index] = 1 });
        Assert.Equal(index, Assert.Single(JsonSerializer.Deserialize<Dictionary<TokenIndex, int>>(json)!).Key);
    }

    [Fact]
    public void Json_ADerivedConverterCanReadAndWriteTheDefault()
    {
        var options = new JsonSerializerOptions { Converters = { new ZeroIndexConverter() } };

        Assert.Equal("\"0\"", JsonSerializer.Serialize(default(TokenIndex), options));
        Assert.Equal(default, JsonSerializer.Deserialize<TokenIndex>("\"0\"", options));
    }

    private sealed class ZeroIndexConverter : JsonStringTokenIdentifierConverter
    {
        protected override bool TryParse(ReadOnlySpan<char> data, out TokenIndex value)
        {
            value = default;
            return data is "0" || base.TryParse(data, out value);
        }
    }
}
