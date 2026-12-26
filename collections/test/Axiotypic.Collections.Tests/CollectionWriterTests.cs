// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Collections.Generic;

public sealed class CollectionWriterTests
{
    [Fact]
    public void WriteToString_QuotesItemsAccordingToTheirDeclaredType()
    {
        Assert.Equal("[1,2]", CollectionWriter.WriteToString([1, 2]));
        Assert.Equal("""["a","b"]""", CollectionWriter.WriteToString(["a", "b"]));
        Assert.Equal("""["1","a"]""", CollectionWriter.WriteToString(new object[] { 1, "a" }));
        Assert.Equal("""["Monday"]""", CollectionWriter.WriteToString([DayOfWeek.Monday]));
        Assert.Equal("[]", CollectionWriter.WriteToString(Array.Empty<string>()));
    }

    [Fact]
    public void WriteToString_LeavesNumericPrimitivesAndDecimalUnquoted()
    {
        CheckUnquoted<byte>(1);
        CheckUnquoted<sbyte>(1);
        CheckUnquoted<short>(1);
        CheckUnquoted<ushort>(1);
        CheckUnquoted(1);
        CheckUnquoted(1u);
        CheckUnquoted(1L);
        CheckUnquoted(1ul);
        CheckUnquoted(1f);
        CheckUnquoted(1d);
        CheckUnquoted(1m);

        static void CheckUnquoted<T>(T value)
        {
            Assert.Equal("[1]", CollectionWriter.WriteToString([value]));
        }
    }

    [Fact]
    public void WriteToString_ThrowsWhenACollectionContainsItself()
    {
        var list = new ListCollection<object>();
        list.Add(list);
        var dictionary = new ValueDictionary<string, object>();
        dictionary.Add("self", dictionary);

        _ = Assert.Throws<InsufficientExecutionStackException>(list.ToString);
        _ = Assert.Throws<InsufficientExecutionStackException>(dictionary.ToString);
    }

    [Fact]
    public void WriteToString_WritesNestedCollections()
    {
        var list = new ListCollection<object>();
        for (var depth = 0; depth < 64; depth++)
        {
            list = new ListCollection<object> { list };
        }

        Assert.Equal(new string('[', 65) + new string(']', 65), list.ToString().Replace("\"", "", StringComparison.Ordinal));
    }

    [Fact]
    public void WriteToString_QuotesOtherNumericTypes()
    {
        CheckQuoted<nint>(1);
        CheckQuoted<nuint>(1);
        CheckQuoted(Half.One);
        CheckQuoted(Int128.One);
        CheckQuoted<int?>(1);

        static void CheckQuoted<T>(T value)
        {
            Assert.Equal("""["1"]""", CollectionWriter.WriteToString([value]));
        }
    }

    [Fact]
    public void WriteToString_WritesNullItemsAsEmpty()
    {
        Assert.Equal("""["","a"]""", CollectionWriter.WriteToString(new string?[] { null, "a" }));
        Assert.Equal("""["a":"","b":"c"]""", CollectionWriter.WriteToString(
            new KeyValuePair<string, string?>[] { new("a", null), new("b", "c") }));
    }

    [Fact]
    public void WriteToString_QuotesKeysAndValuesSeparately()
    {
        Assert.Equal("""["a":1,"b":2]""", CollectionWriter.WriteToString(
            new KeyValuePair<string, int>[] { new("a", 1), new("b", 2) }));
        Assert.Equal("""[1:"a"]""", CollectionWriter.WriteToString(new KeyValuePair<int, string>[] { new(1, "a") }));
    }

    [Fact]
    public void WriteToString_WithoutQuotes()
    {
        var options = new CollectionOutputOptions { QuoteNonNumericValues = false };

        Assert.Equal("[a,b]", CollectionWriter.WriteToString(["a", "b"], options));
        Assert.Equal("[a:b]", CollectionWriter.WriteToString(new KeyValuePair<string, string>[] { new("a", "b") }, options));
    }

    [Theory]
    [InlineData(0, "[]", "[]")]
    [InlineData(2, "[1,2]", "[1:1,2:2]")]
    [InlineData(4, "[1,2,3]", "[1:1,2:2,3:3]")]
    public void WriteToString_StopsAtMaximumCount(int maximumCount, string expectedItems, string expectedEntries)
    {
        var options = new CollectionOutputOptions { MaximumCount = maximumCount };
        var read = 0;

        Assert.Equal(expectedItems, CollectionWriter.WriteToString(Items(), options));
        Assert.Equal(Math.Min(maximumCount, 3), read);
        read = 0;
        Assert.Equal(expectedEntries, CollectionWriter.WriteToString(Items().Select(i => KeyValuePair.Create(i, i)), options));
        Assert.Equal(Math.Min(maximumCount, 3), read);

        IEnumerable<int> Items()
        {
            for (var i = 1; i <= 3; i++)
            {
                read++;
                yield return i;
            }
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1024)]
    [InlineData(4096)]
    public void WriteToString_InitialCapacityDoesNotChangeTheOutput(int capacity)
    {
        var options = new CollectionOutputOptions { InitialOutputCapacity = capacity };
        var items = Enumerable.Range(0, 2000).ToArray();

        Assert.Equal($"[{string.Join(',', items)}]", CollectionWriter.WriteToString(items, options));
        Assert.Equal($"[{string.Join(',', items.Select(i => $"{i}:{i}"))}]",
            CollectionWriter.WriteToString(items.Select(i => KeyValuePair.Create(i, i)), options));
    }

    [Fact]
    public void WriteToString_PassesOnEnumerationErrors()
    {
        _ = Assert.Throws<FormatException>(() => CollectionWriter.WriteToString(Items()));
        _ = Assert.Throws<FormatException>(() => CollectionWriter.WriteToString(Items().Select(i => KeyValuePair.Create(i, i))));

        static IEnumerable<string> Items()
        {
            yield return new string('a', 5000);
            throw new FormatException();
        }
    }

    [Fact]
    public void WriteToString_RejectsNull()
    {
        _ = Assert.Throws<ArgumentNullException>("collection", () => CollectionWriter.WriteToString((IEnumerable<int>)null!));
        _ = Assert.Throws<ArgumentNullException>("options", () => CollectionWriter.WriteToString([1], null!));
        _ = Assert.Throws<ArgumentNullException>("collection", () => CollectionWriter.WriteToString((IEnumerable<KeyValuePair<int, int>>)null!));
        _ = Assert.Throws<ArgumentNullException>("options",
            () => CollectionWriter.WriteToString(new Dictionary<int, int>(), null!));
    }
}
