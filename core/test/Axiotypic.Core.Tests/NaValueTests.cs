// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

public class NaValueTests
{
    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData(1, 2)]
    [InlineData("a", "b")]
    [InlineData('a', 'b')]
    [InlineData(false, true)]
    [InlineData(1.5, 2.5)]
    public void ValueAndNa_ForEveryUnderlyingType_ExposeTheirState<T>(T small, T large)
        where T : notnull, IEquatable<T>, IComparable<T>, ISpanParsable<T>
    {
        NaValue<T> x = small;
        NaValue<T> y = large;
        var na = NaValue<T>.Na;

        Assert.True(x.HasValue);
        Assert.False(x.IsNa);
        Assert.Equal(small, x.Value);
        Assert.Equal(large, (T)y);
        Assert.Equal(small.ToString(), x.ToString());
        Assert.Equal(small.GetHashCode(), x.GetHashCode());

        Assert.False(na.HasValue);
        Assert.True(na.IsNa);
        Assert.True(default(NaValue<T>).IsNa);
        Assert.Equal("NA", na.ToString());
        Assert.Equal(0, na.GetHashCode());
        _ = Assert.Throws<NaValueException>(() => na.Value);
        _ = Assert.Throws<NaValueException>(() => (T)na);

        var boxed = Assert.IsAssignableFrom<INaValue>(x);
        var boxedNa = Assert.IsAssignableFrom<INaValue>(na);
        Assert.True(boxed.HasValue);
        Assert.Equal(small, Assert.IsType<T>(boxed.Value));
        Assert.False(boxedNa.HasValue);
        _ = Assert.Throws<NaValueException>(() => boxedNa.Value);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData("a", "b")]
    [InlineData('a', 'b')]
    [InlineData(false, true)]
    [InlineData(1.5, 2.5)]
    public void Equality_ForEveryUnderlyingType_TreatsNaAsEqualOnlyInEquals<T>(T small, T large)
        where T : notnull, IEquatable<T>, IComparable<T>, ISpanParsable<T>
    {
        NaValue<T> x = small;
        NaValue<T> sameAsX = small;
        NaValue<T> y = large;
        var na = NaValue<T>.Na;
        var otherNa = default(NaValue<T>);

        Assert.True(x.Equals(sameAsX));
        Assert.False(x.Equals(y));
        Assert.False(x.Equals(na));
        Assert.False(na.Equals(x));
        Assert.True(na.Equals(otherNa));
        Assert.Equal(x.GetHashCode(), sameAsX.GetHashCode());

        Assert.True(x.Equals(small));
        Assert.False(x.Equals(large));
        Assert.False(na.Equals(small));
        Assert.True(NaValue.Equals(x, small));
        Assert.False(NaValue.Equals(x, large));
        Assert.False(NaValue.Equals(na, small));

        Assert.True(x.Equals((object)sameAsX));
        Assert.False(x.Equals((object)y));
        Assert.False(object.Equals(x, small));
        Assert.False(object.Equals(small, x));
        Assert.False(x.Equals((object)large));
        Assert.True(na.Equals((object)otherNa));
        Assert.False(na.Equals((object)small));
        Assert.False(x.Equals((object?)null));
        Assert.False(x.Equals(new object()));

        Assert.True(x == sameAsX);
        Assert.False(x != sameAsX);
        Assert.False(x == y);
        Assert.True(x != y);
        Assert.False(x == na);
        Assert.True(x != na);
        Assert.False(na == otherNa);
        Assert.True(na != otherNa);

        Assert.True(x.EqualAndNotNa(sameAsX));
        Assert.False(x.EqualAndNotNa(y));
        Assert.False(x.EqualAndNotNa(na));
        Assert.False(na.EqualAndNotNa(x));
        Assert.False(na.EqualAndNotNa(otherNa));
        Assert.True(NaValue.EqualAndNotNa(x, sameAsX));
        Assert.False(NaValue.EqualAndNotNa(na, otherNa));

        Assert.True(x.EqualOrBothNa(sameAsX));
        Assert.False(x.EqualOrBothNa(y));
        Assert.False(x.EqualOrBothNa(na));
        Assert.False(na.EqualOrBothNa(x));
        Assert.True(na.EqualOrBothNa(otherNa));

        Assert.True(x.EqualOrEitherNa(sameAsX));
        Assert.False(x.EqualOrEitherNa(y));
        Assert.True(x.EqualOrEitherNa(na));
        Assert.True(na.EqualOrEitherNa(x));
        Assert.True(na.EqualOrEitherNa(otherNa));

        Assert.True(x.TernaryEquals(sameAsX).IsTrue);
        Assert.True(x.TernaryEquals(y).IsFalse);
        Assert.True(x.TernaryEquals(na).IsNa);
        Assert.True(na.TernaryEquals(x).IsNa);
        Assert.True(na.TernaryEquals(otherNa).IsNa);
        Assert.True(Ternary.Equals<NaValue<T>, T>(x, sameAsX).IsTrue);
        Assert.True(Ternary.Equals<NaValue<T>, T>(x, y).IsFalse);
        Assert.True(Ternary.Equals<NaValue<T>, T>(x, na).IsNa);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HashSet_MixedKeysStayDistinctInEitherOrder(bool wrappedFirst)
    {
        var (first, second) = MixedKeys(wrappedFirst);
        HashSet<object> mixed = [first, second];
        Assert.Equal(2, mixed.Count);
        Assert.Contains(1, mixed);
        Assert.Contains((NaValue<int>)1, mixed);

        HashSet<NaValue<int>> normalized = [Normalize(first), Normalize(second)];
        Assert.Equal((NaValue<int>)1, Assert.Single(normalized));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Dictionary_MixedKeysStayDistinctInEitherOrder(bool wrappedFirst)
    {
        var (first, second) = MixedKeys(wrappedFirst);
        var mixed = new Dictionary<object, string> { [first] = "first", [second] = "second" };
        Assert.Equal(2, mixed.Count);
        Assert.Equal("first", mixed[first]);
        Assert.Equal("second", mixed[second]);

        var normalized = new Dictionary<NaValue<int>, string>
        {
            [Normalize(first)] = "first",
            [Normalize(second)] = "second",
        };
        _ = Assert.Single(normalized);
        Assert.Equal("second", normalized[Normalize(first)]);
    }

    private static (object First, object Second) MixedKeys(bool wrappedFirst)
    {
        object raw = 1;
        object wrapped = (NaValue<int>)1;
        return wrappedFirst ? (wrapped, raw) : (raw, wrapped);
    }

    private static NaValue<int> Normalize(object key) => key is int value ? value : (NaValue<int>)key;

    [Theory]
    [InlineData(1, 2)]
    [InlineData("a", "b")]
    [InlineData('a', 'b')]
    [InlineData(false, true)]
    [InlineData(1.5, 2.5)]
    public void Ordering_ForEveryUnderlyingType_SortsNaBeforeEveryValue<T>(T small, T large)
        where T : notnull, IEquatable<T>, IComparable<T>, ISpanParsable<T>
    {
        NaValue<T> x = small;
        NaValue<T> sameAsX = small;
        NaValue<T> y = large;
        var na = NaValue<T>.Na;
        var otherNa = default(NaValue<T>);

        Assert.True(NaValue.Compare(x, y) < 0);
        Assert.True(NaValue.Compare(y, x) > 0);
        Assert.Equal(0, NaValue.Compare(x, sameAsX));
        Assert.Equal(-1, NaValue.Compare(na, x));
        Assert.Equal(1, NaValue.Compare(x, na));
        Assert.Equal(0, NaValue.Compare(na, otherNa));

        Assert.True(x.CompareTo(y) < 0);
        Assert.True(y.CompareTo(x) > 0);
        Assert.Equal(0, x.CompareTo(sameAsX));
        Assert.Equal(-1, na.CompareTo(x));
        Assert.Equal(1, x.CompareTo(na));
        Assert.Equal(0, na.CompareTo(otherNa));

        Assert.True(x < y);
        Assert.True(x <= y);
        Assert.False(x > y);
        Assert.False(x >= y);
        Assert.True(y > x);
        Assert.True(y >= x);
        Assert.False(x < sameAsX);
        Assert.False(x > sameAsX);
        Assert.True(x <= sameAsX);
        Assert.True(x >= sameAsX);

        Assert.True(na < x);
        Assert.True(na <= x);
        Assert.False(na > x);
        Assert.False(na >= x);
        Assert.True(x > na);
        Assert.True(x >= na);
        Assert.False(na < otherNa);
        Assert.False(na > otherNa);
        Assert.True(na <= otherNa);
        Assert.True(na >= otherNa);

        NaValue<T>[] values = [y, na, x];
        Array.Sort(values);
        Assert.True(values[0].IsNa);
        Assert.Equal(small, values[1].Value);
        Assert.Equal(large, values[2].Value);
    }

    [Fact]
    public void Equals_WithANullString_ReturnsFalse()
    {
        NaValue<string> text = "hello";

        Assert.False(text.Equals((string?)null));
        Assert.False(NaValue.Equals(text, null));
        Assert.False(NaValue.Equals(NaValue<string>.Na, null));
    }

    [Fact]
    public void CompareTo_Object_ComparesNaValuesAndRejectsOtherTypes()
    {
        var one = Assert.IsAssignableFrom<IComparable>((NaValue<int>)1);
        IComparable na = NaValue<int>.Na;

        Assert.True(one.CompareTo((NaValue<int>)2) < 0);
        Assert.Equal(0, one.CompareTo((NaValue<int>)1));
        Assert.Equal(1, one.CompareTo(NaValue<int>.Na));
        Assert.Equal(-1, na.CompareTo((NaValue<int>)1));
        Assert.Equal(0, na.CompareTo(NaValue<int>.Na));

        var exception = Assert.Throws<ArgumentException>(() => one.CompareTo(1));
        Assert.Equal("obj", exception.ParamName);
        _ = Assert.Throws<ArgumentException>(() => one.CompareTo((NaValue<long>)1L));
    }

    [Theory]
    [InlineData("42", 42)]
    [InlineData("-17", -17)]
    [InlineData(" 8 ", 8)]
    public void ParseAndTryParse_Value_ReturnTheParsedValueFromEveryOverload(string text, int expected)
    {
        Assert.Equal(expected, NaValue<int>.Parse(text, s_invariant).Value);
        Assert.Equal(expected, NaValue<int>.Parse(text.AsSpan(), s_invariant).Value);

        Assert.True(NaValue<int>.TryParse(text, s_invariant, out var fromString));
        Assert.Equal(expected, fromString.Value);
        Assert.True(NaValue<int>.TryParse(text.AsSpan(), s_invariant, out var fromSpan));
        Assert.Equal(expected, fromSpan.Value);
    }

    [Fact]
    public void TryParsePresent_PreservesLiteralTextUnlessTheColumnMarksItMissing()
    {
        Assert.Equal("NA", ReadField("NA", []).Value);
        Assert.Equal("", ReadField("", []).Value);
        Assert.True(ReadField("NA", ["NA", ""]).IsNa);
        Assert.True(ReadField(null, []).IsNa);
        Assert.True(NaValue<string>.Parse("NA", s_invariant).IsNa);

        static NaValue<string> ReadField(string? text, string[] missingTokens)
        {
            if (text is null || missingTokens.Contains(text, StringComparer.Ordinal))
            {
                return NaValue<string>.Na;
            }

            Assert.True(NaValue<string>.TryParsePresent(s: text, provider: s_invariant, result: out var result));
            return result;
        }
    }

    [Fact]
    public void TryParsePresent_UsesTheDomainParserAndRejectsInvalidInput()
    {
        Assert.True(NaValue<string>.TryParsePresent("NA".AsSpan(), s_invariant, out var literal));
        Assert.Equal("NA", literal.Value);
        Assert.False(NaValue<string>.TryParsePresent(null, s_invariant, out var absent));
        Assert.True(absent.IsNa);

        var german = CultureInfo.GetCultureInfo("de-DE");
        Assert.True(NaValue<double>.TryParsePresent("1,5", german, out var number));
        Assert.Equal(1.5, number.Value);
        Assert.False(NaValue<int>.TryParsePresent("NA", s_invariant, out _));
        Assert.False(NaValue<int>.TryParsePresent("abc".AsSpan(), s_invariant, out var malformed));
        Assert.True(malformed.IsNa);
    }

    [Fact]
    public void ParseAndTryParse_NaLabel_ReturnNa()
    {
        Assert.True(NaValue<int>.Parse(NaValue.NaValueLabel, s_invariant).IsNa);
        Assert.True(NaValue<int>.Parse(NaValue.NaValueLabel.AsSpan(), s_invariant).IsNa);
        Assert.True(NaValue<int>.TryParse(NaValue.NaValueLabel, s_invariant, out var fromString));
        Assert.True(fromString.IsNa);
        Assert.True(NaValue<string>.TryParse(NaValue.NaValueLabel.AsSpan(), s_invariant, out var fromSpan));
        Assert.True(fromSpan.IsNa);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1.5")]
    public void ParseAndTryParse_InvalidText_ThrowFormatExceptionOrReturnFalse(string text)
    {
        var exception = Assert.Throws<FormatException>(() => NaValue<int>.Parse(text, s_invariant));
        Assert.Equal("Invalid NaValue value.", exception.Message);
        _ = Assert.Throws<FormatException>(() => NaValue<int>.Parse(text.AsSpan(), s_invariant));

        Assert.False(NaValue<int>.TryParse(text, s_invariant, out var fromString));
        Assert.True(fromString.IsNa);
        Assert.False(NaValue<int>.TryParse(text.AsSpan(), s_invariant, out var fromSpan));
        Assert.True(fromSpan.IsNa);
    }

    [Fact]
    public void ParseAndTryParse_NullString_ThrowOrReturnFalse()
    {
        _ = Assert.Throws<ArgumentNullException>(() => NaValue<int>.Parse((string)null!, s_invariant));
        Assert.False(NaValue<int>.TryParse((string?)null, s_invariant, out var result));
        Assert.True(result.IsNa);
    }

    [Fact]
    public void Parse_UsesTheUnderlyingTypeAndCulture()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");

        Assert.Equal(1.5, NaValue<double>.Parse("1,5", german).Value);
        Assert.Equal(1.5, NaValue<double>.Parse("1.5", s_invariant).Value);
        Assert.True(NaValue<bool>.Parse("True", s_invariant).Value);
        Assert.Equal('x', NaValue<char>.Parse("x", s_invariant).Value);
        Assert.Equal("hello", NaValue<string>.Parse("hello", s_invariant).Value);
        Assert.Equal(
            new DateTime(2021, 5, 1, 0, 0, 0, DateTimeKind.Unspecified),
            NaValue<DateTime>.Parse("2021-05-01", s_invariant).Value);
    }
}
