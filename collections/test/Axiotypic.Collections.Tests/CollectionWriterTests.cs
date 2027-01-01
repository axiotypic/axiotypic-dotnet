// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Numerics;
using System.Runtime.InteropServices;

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

    [Fact]
    public void WriteToString_WritesNullTextWithoutQuotes()
    {
        var options = new CollectionOutputOptions { NullText = "null" };

        Assert.Equal("""[null,"","null"]""", CollectionWriter.WriteToString(new string?[] { null, "", "null" }, options));
        Assert.Equal("""["1",null]""", CollectionWriter.WriteToString(new int?[] { 1, null }, options));
        Assert.Equal("""["a":null,"b":"",null:"c"]""", CollectionWriter.WriteToString(
            new KeyValuePair<string?, string?>[] { new("a", null), new("b", ""), new(null, "c") }, options));
        Assert.Equal("[,\"\"]", CollectionWriter.WriteToString(
            new string?[] { null, "" }, new CollectionOutputOptions { NullText = "" }));
    }

    [Fact]
    public void WriteToString_DoesNotEscapeNullText()
    {
        var options = new CollectionOutputOptions { NullText = "\"?\"", EscapeText = true };

        Assert.Equal("[\"?\"]", CollectionWriter.WriteToString(new string?[] { null }, options));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("plain, text: é 東", "plain, text: é 東")]
    [InlineData("say \"hi\"", "say \\\"hi\\\"")]
    [InlineData("C:\\new", "C:\\\\new")]
    [InlineData("\r\n\t", "\\r\\n\\t")]
    [InlineData("a\0b\u001B[31m\u007F\u009B", "a\\u0000b\\u001B[31m\\u007F\\u009B")]
    [InlineData("\u2028\u2029", "\\u2028\\u2029")]
    [InlineData("\u061C\u200E\u200F\u202A\u202E\u2066\u2069", "\\u061C\\u200E\\u200F\\u202A\\u202E\\u2066\\u2069")]
    [InlineData("👨\u200D👩", "👨\u200D👩")]
    public void WriteToString_EscapesText(string text, string expected)
    {
        var options = new CollectionOutputOptions { EscapeText = true };

        Assert.Equal($"[\"{expected}\"]", CollectionWriter.WriteToString([text], options));
        Assert.Equal($"[\"{expected}\":\"{expected}\"]", CollectionWriter.WriteToString(
            new KeyValuePair<string, object>[] { new(text, text) }, options));
        Assert.Equal($"[\"{text}\"]", CollectionWriter.WriteToString([text]));

        options.QuoteNonNumericValues = false;
        Assert.Equal($"[{expected}]", CollectionWriter.WriteToString([text], options));
    }

    // Not theory data, because a test report cannot hold an unpaired surrogate.
    [Fact]
    public void WriteToString_EscapesUnpairedSurrogates()
    {
        var options = new CollectionOutputOptions { EscapeText = true };

        Assert.Equal(@"[""\uDE00\uD83D""]", CollectionWriter.WriteToString(["\uDE00\uD83D"], options));
        Assert.Equal(@"[""\uD83D😀\uDE00""]", CollectionWriter.WriteToString(["\uD83D😀\uDE00"], options));
        Assert.Equal(@"[""\uD83D""]", CollectionWriter.WriteToString(['\uD83D'], options));
    }

    [Fact]
    public void WriteToString_FormatsANestedCollectionWithItsOwnToString()
    {
        var options = new CollectionOutputOptions { EscapeText = true, NullText = "null", MaximumCount = 1, ShowTruncation = true };
        ListCollection<ListCollection<string?>?> rows = [new() { "a", null }, null];

        Assert.Equal(@"[""[\""a\"",\""\""]"",... (1 more)]", CollectionWriter.WriteToString(rows, options));
    }

    [Fact]
    public void WriteToString_CanWriteEachRowOfANestedCollection()
    {
        var row = new CollectionOutputOptions { NullText = "null" };
        var outer = new CollectionOutputOptions { QuoteNonNumericValues = false };
        string?[][] rows = [["a", null], ["", "b"]];

        Assert.Equal("""[["a",null],["","b"]]""",
            CollectionWriter.WriteToString(rows.Select(items => CollectionWriter.WriteToString(items, row)), outer));
    }

    // .NET supplies the types, so the test fails if a later version adds a number type that the writer does not know.
    [Fact]
    public void WriteToString_RecognizesEveryNumberTypeInDotNet()
    {
        var types = new[] { typeof(int).Assembly, typeof(BigInteger).Assembly }.Distinct()
            .SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => type.IsValueType && type != typeof(char) && type.GetInterfaces().Any(
                item => item.IsGenericType && item.GetGenericTypeDefinition() == typeof(INumberBase<>)))
            .Select(type => type.IsGenericTypeDefinition ? type.MakeGenericType(typeof(double)) : type)
            .ToArray();
        var check = ((Action)CheckUnquoted<int>).Method.GetGenericMethodDefinition();

        Assert.Contains(typeof(Int128), types);
        Assert.Contains(typeof(Decimal64), types);
        Assert.Contains(typeof(BigInteger), types);
        Assert.Contains(typeof(Complex<double>), types);
        Assert.All(types, type => check.MakeGenericMethod(type).Invoke(null, null));

        static void CheckUnquoted<T>() where T : struct
        {
            var options = new CollectionOutputOptions { RecognizeAllNumericTypes = true, NullText = "null" };
            Assert.DoesNotContain("\"", CollectionWriter.WriteToString(new T[1], options), StringComparison.Ordinal);
            Assert.DoesNotContain("\"", CollectionWriter.WriteToString(new T?[] { default(T), null }, options), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WriteToString_WritesAllNumericTypesWithoutQuotes()
    {
        Check<int>();
        Check<nint>();
        Check<nuint>();
        Check<Int128>();
        Check<UInt128>();
        Check<BigInteger>();
        Check<Half>();
        Check<BFloat16>();
        Check<NFloat>();
        Check<Decimal32>();
        Check<Decimal64>();
        Check<Decimal128>();

        static void Check<T>() where T : struct, INumberBase<T>
        {
            var (one, two) = (T.One, T.CreateChecked(2));
            var options = new CollectionOutputOptions { RecognizeAllNumericTypes = true, FormatProvider = CultureInfo.InvariantCulture };
            Assert.Equal("[1,2]", CollectionWriter.WriteToString([one, two], options));
            Assert.Equal("[1:2]", CollectionWriter.WriteToString(new KeyValuePair<T, T?>[] { new(one, two) }, options));
            options.NullText = "null";
            Assert.Equal("[1,null]", CollectionWriter.WriteToString(new T?[] { one, null }, options));
        }
    }

    [Fact]
    public void WriteToString_KeepsQuotesOnTypesThatAreNotNumeric()
    {
        var options = new CollectionOutputOptions { RecognizeAllNumericTypes = true, NullText = "null" };

        Assert.Equal("""["Monday",null]""", CollectionWriter.WriteToString(new DayOfWeek?[] { DayOfWeek.Monday, null }, options));
        Assert.Equal("""["1"]""", CollectionWriter.WriteToString(['1'], options));
        Assert.Equal("""["True"]""", CollectionWriter.WriteToString([true], options));
        Assert.Equal("""["1",null]""", CollectionWriter.WriteToString(new object?[] { 1, null }, options));
    }

    [Fact]
    public void WriteToString_UsesTheFormatProvider()
    {
        var invariant = new CollectionOutputOptions { FormatProvider = CultureInfo.InvariantCulture, RecognizeAllNumericTypes = true };
        var comma = new CollectionOutputOptions { FormatProvider = DecimalComma(), RecognizeAllNumericTypes = true };

        Assert.Equal("[1.5,2.5]", CollectionWriter.WriteToString([1.5, 2.5], invariant));
        Assert.Equal("[1,5,2,5]", CollectionWriter.WriteToString([1.5, 2.5], comma));
        Assert.Equal("[1,5]", CollectionWriter.WriteToString(new double?[] { 1.5 }, comma));
        Assert.Equal("[1,5]", CollectionWriter.WriteToString([(Half)1.5], comma));
        Assert.Equal("[1,5]", CollectionWriter.WriteToString([(Decimal64)1.5m], comma));
        Assert.Equal("""["a":1,5]""", CollectionWriter.WriteToString(new KeyValuePair<string, decimal>[] { new("a", 1.5m) }, comma));

        comma.EscapeText = true;
        comma.InitialOutputCapacity = 4096;
        Assert.Equal("""["1,5"]""", CollectionWriter.WriteToString(new object[] { 1.5 }, comma));
        Assert.Equal("[1,5]", CollectionWriter.WriteToString([1.5], comma));
    }

    [Fact]
    public void WriteToString_UsesTheCurrentCultureWithoutAFormatProvider()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = DecimalComma();

            Assert.Equal("[1,5]", CollectionWriter.WriteToString([1.5]));
            Assert.Equal("""["1,5"]""", CollectionWriter.WriteToString(new object[] { 1.5 }, new CollectionOutputOptions { EscapeText = true }));
            Assert.Equal("[1.5]", CollectionWriter.WriteToString(
                [1.5], new CollectionOutputOptions { FormatProvider = CultureInfo.InvariantCulture }));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void WriteToString_WritesNonfiniteNumbers()
    {
        var options = new CollectionOutputOptions
        {
            FormatProvider = CultureInfo.InvariantCulture,
            RecognizeAllNumericTypes = true,
            NullText = "null",
            EscapeText = true,
        };

        Assert.Equal("[NaN,Infinity,-Infinity]", CollectionWriter.WriteToString(
            [double.NaN, double.PositiveInfinity, double.NegativeInfinity], options));
        Assert.Equal("[NaN,Infinity,-Infinity,null]", CollectionWriter.WriteToString(
            new Half?[] { Half.NaN, Half.PositiveInfinity, Half.NegativeInfinity, null }, options));
        Assert.Equal("[NaN,Infinity,-Infinity]", CollectionWriter.WriteToString(
            [Decimal64.NaN, Decimal64.PositiveInfinity, Decimal64.NegativeInfinity], options));
    }

    [Theory]
    [InlineData(0, "[... (3 more)]", "[... (3 more)]")]
    [InlineData(2, "[1,2,... (1 more)]", "[1:1,2:2,... (1 more)]")]
    [InlineData(3, "[1,2,3]", "[1:1,2:2,3:3]")]
    [InlineData(4, "[1,2,3]", "[1:1,2:2,3:3]")]
    public void WriteToString_CountsTheItemsThatItLeavesOut(int maximumCount, string expectedItems, string expectedEntries)
    {
        var options = new CollectionOutputOptions { MaximumCount = maximumCount, ShowTruncation = true };
        int[] items = [1, 2, 3];

        Assert.Equal(expectedItems, CollectionWriter.WriteToString(items, options));
        Assert.Equal(expectedEntries, CollectionWriter.WriteToString(items.ToDictionary(i => i), options));
    }

    [Theory]
    [InlineData(0, "[... (limit reached)]", "[... (limit reached)]")]
    [InlineData(2, "[1,2,... (limit reached)]", "[1:1,2:2,... (limit reached)]")]
    [InlineData(3, "[1,2,3,... (limit reached)]", "[1:1,2:2,3:3,... (limit reached)]")]
    public void WriteToString_SaysThatItReachedTheLimitOfALazySequence(int maximumCount, string expectedItems, string expectedEntries)
    {
        var options = new CollectionOutputOptions { MaximumCount = maximumCount, ShowTruncation = true };
        var read = 0;

        Assert.Equal(expectedItems, CollectionWriter.WriteToString(Items(), options));
        Assert.Equal(maximumCount, read);
        read = 0;
        Assert.Equal(expectedEntries, CollectionWriter.WriteToString(Entries(), options));
        Assert.Equal(maximumCount, read);

        // Both throw if the writer asks for an item past the limit.
        IEnumerable<int> Items()
        {
            while (read < maximumCount)
            {
                yield return ++read;
            }

            throw new InvalidOperationException("The writer read past the limit.");
        }

        IEnumerable<KeyValuePair<int, int>> Entries()
        {
            foreach (var item in Items())
            {
                yield return new(item, item);
            }
        }
    }

    [Fact]
    public void WriteToString_CountsCollectionsThatHoldTheirItems()
    {
        var options = new CollectionOutputOptions { MaximumCount = 1, ShowTruncation = true };
        int[] items = [1, 2, 3];
        var pairs = items.ToDictionary(i => i);

        IEnumerable<int>[] lists =
        [
            items, new List<int>(items), new LinkedList<int>(items), new Queue<int>(items), new Stack<int>([3, 2, 1]), new HashSet<int>(items),
            new SortedSet<int>(items), new ListCollection<int>(items), new ReadOnlyListCollection<int>(items), new ValueCollection<int>(items),
            new ReadOnlyValueCollection<int>(items), new ValueSet<int>(items), new ReadOnlyValueSet<int>(items),
        ];
        IEnumerable<KeyValuePair<int, int>>[] dictionaries =
        [
            pairs, new OrderedDictionary<int, int>(pairs), new SortedDictionary<int, int>(pairs), new SortedList<int, int>(pairs),
            new ValueDictionary<int, int>(pairs), new ReadOnlyValueDictionary<int, int>(pairs), new ReadOnlySortedValueDictionary<int, int>(pairs),
        ];

        Assert.All(lists, list => Assert.Equal("[1,... (2 more)]", CollectionWriter.WriteToString(list, options)));
        Assert.All(dictionaries, entries => Assert.Equal("[1:1,... (2 more)]", CollectionWriter.WriteToString(entries, options)));
        Assert.Equal("""["a",... (1 more)]""", CollectionWriter.WriteToString<object>(new List<string> { "a", "b" }, options));
    }

    [Theory]
    [InlineData(0, "[... (limit reached)]")]
    [InlineData(1, "[1,... (limit reached)]")]
    public void WriteToString_DoesNotAskOtherCollectionsForTheirCount(int maximumCount, string expected)
    {
        var options = new CollectionOutputOptions { MaximumCount = maximumCount, ShowTruncation = true };
        var lazy = new LazyCount(Items());

        Assert.Equal(expected, CollectionWriter.WriteToString(lazy, options));
        Assert.Equal(expected, CollectionWriter.WriteToString(lazy.Select(i => i), options));
        Assert.Equal(expected, CollectionWriter.WriteToString(new DerivedList { 1, 2 }, options));
        // LINQ throws an OverflowException when asked for the count of this one.
        Assert.Equal(expected, CollectionWriter.WriteToString(Enumerable.Range(1, int.MaxValue).Append(0), options));

        IEnumerable<int> Items()
        {
            for (var i = 1; i <= maximumCount; i++)
            {
                yield return i;
            }

            throw new InvalidOperationException("The writer read past the limit.");
        }
    }

    [Fact]
    public void WriteToString_LeavesACompleteSequenceUnmarked()
    {
        var options = new CollectionOutputOptions { MaximumCount = 3, ShowTruncation = true };

        Assert.Equal("[1,2]", CollectionWriter.WriteToString(Items(), options));
        Assert.Equal("[]", CollectionWriter.WriteToString(Array.Empty<int>(), options));
        options.MaximumCount = 0;
        Assert.Equal("[]", CollectionWriter.WriteToString(Array.Empty<int>(), options));

        static IEnumerable<int> Items()
        {
            yield return 1;
            yield return 2;
        }
    }

    [Fact]
    public void WriteToString_CombinesTheOptions()
    {
        var options = new CollectionOutputOptions
        {
            FormatProvider = CultureInfo.InvariantCulture,
            NullText = "null",
            EscapeText = true,
            RecognizeAllNumericTypes = true,
            MaximumCount = 3,
            ShowTruncation = true,
        };

        Assert.Equal("""[1.5,null,-2,... (2 more)]""", CollectionWriter.WriteToString(new double?[] { 1.5, null, -2, 4, 5 }, options));
        Assert.Equal("""[null,"","say \"hi\""]""", CollectionWriter.WriteToString(new string?[] { null, "", "say \"hi\"" }, options));
    }

    // A culture made here does not depend on the culture data of the machine.
    private static CultureInfo DecimalComma()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        return culture;
    }

    // Its count walks the source, as the count of a MatchCollection does.
    private sealed class LazyCount(IEnumerable<int> source) : IReadOnlyCollection<int>, ICollection<int>
    {
        public int Count => source.Count();

        public bool IsReadOnly => true;

        public IEnumerator<int> GetEnumerator() => source.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public bool Contains(int item) => throw new NotSupportedException();

        public void CopyTo(int[] array, int arrayIndex) => throw new NotSupportedException();

        public void Add(int item) => throw new NotSupportedException();

        public bool Remove(int item) => throw new NotSupportedException();

        public void Clear() => throw new NotSupportedException();
    }

    private sealed class DerivedList : List<int>;
}
