// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class CoverageDataNumericsArgumentExceptionTests
{
    private const string DefaultMessage = "Numerics argument error.";
    private const string CollectionsMessage = "Collections must be the same length.";
    private const string SpansMessage = "Spans must be the same length.";
    private const string EachCollectionMessage = "Each collection must have the same length.";

    [Fact]
    public void IsAnArgumentException()
    {
        _ = Assert.IsAssignableFrom<ArgumentException>(new NumericsArgumentException());
    }

    [Fact]
    public void Constructors_UseTheDefaultMessageForANullMessage()
    {
        var inner = new InvalidOperationException("inner");

        Assert.Equal(DefaultMessage, new NumericsArgumentException().Message);
        Assert.Equal(DefaultMessage, new NumericsArgumentException(null).Message);
        Assert.Equal(DefaultMessage, new NumericsArgumentException(null, inner).Message);
        Assert.Equal(DefaultMessage, new NumericsArgumentException(null, null, inner).Message);
        Assert.StartsWith(DefaultMessage, new NumericsArgumentException(null, "values").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Constructors_KeepTheMessageParameterNameAndInnerException()
    {
        var inner = new InvalidOperationException("inner");

        var ex = new NumericsArgumentException("bad values", "values", inner);

        Assert.StartsWith("bad values", ex.Message, StringComparison.Ordinal);
        Assert.Contains("values", ex.Message, StringComparison.Ordinal);
        Assert.Equal("values", ex.ParamName);
        Assert.Same(inner, ex.InnerException);

        Assert.Null(new NumericsArgumentException("bad values").ParamName);
        Assert.Null(new NumericsArgumentException("bad values").InnerException);
        Assert.Null(new NumericsArgumentException("bad values", "values").InnerException);
        Assert.Null(new NumericsArgumentException("bad values", inner).ParamName);
    }

    [Fact]
    public void Throw_UsesTheDefaultMessage()
    {
        var ex = Assert.Throws<NumericsArgumentException>(NumericsArgumentException.Throw);

        Assert.Equal(DefaultMessage, ex.Message);
    }

    [Fact]
    public void ThrowIfNot_UsesTheConditionExpressionAsTheMessage()
    {
        var count = 3;

        var ex = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNot(count > 5));

        Assert.Equal("count > 5", ex.Message);
    }

    [Fact]
    public void ThrowIfNot_UsesAGivenMessage_AndTheDefaultMessageForNull()
    {
        var given = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNot(false, "given"));
        var defaulted = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNot(false, null));

        Assert.Equal("given", given.Message);
        Assert.Equal(DefaultMessage, defaulted.Message);
    }

    [Fact]
    public void ThrowIfNot_WithATrueCondition_DoesNotThrowWhateverTheMessage()
    {
        var ex = Record.Exception(static () =>
        {
            NumericsArgumentException.ThrowIfNot(true, null);
            NumericsArgumentException.ThrowIfNot(true, "unused");
        });

        Assert.Null(ex);
    }

    [Fact]
    public void ThrowIfNotEqualLength_Series_AcceptsNoSeriesOneSeriesAndSeriesOfEqualLength()
    {
        IReadOnlySeries[] none = [];
        IReadOnlySeries[] one = [Series.Create([1, 2, 3])];
        IReadOnlySeries[] equal = [Series.Create([1, 2]), ReadOnlySeries.Create(["a", "b"]), Series.Create([1.5, 2.5])];

        var ex = Record.Exception(() =>
        {
            NumericsArgumentException.ThrowIfNotEqualLength(none);
            NumericsArgumentException.ThrowIfNotEqualLength(one);
            NumericsArgumentException.ThrowIfNotEqualLength(equal);
        });

        Assert.Null(ex);
    }

    [Theory]
    [InlineData(2, 3, 2)]
    [InlineData(2, 2, 3)]
    [InlineData(0, 1, 0)]
    public void ThrowIfNotEqualLength_Series_RejectsSeriesOfDifferentLengths(int first, int second, int third)
    {
        IReadOnlySeries[] series = [Series.Create(new int[first]), Series.Create(new int[second]), Series.Create(new int[third])];

        var ex = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNotEqualLength(series));

        Assert.Equal(EachCollectionMessage, ex.Message);
    }

    [Fact]
    public void ThrowIfNotEqualLength_Series_RejectsNull()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => NumericsArgumentException.ThrowIfNotEqualLength((IReadOnlyCollection<IReadOnlySeries>)null!));
    }

    [Fact]
    public void ThrowIfNotEqualLength_NestedCollections_AcceptsNoneOneAndEqualCounts()
    {
        IReadOnlyCollection<int>[] none = [];
        IReadOnlyCollection<int>[] one = [new[] { 1, 2, 3 }];
        IReadOnlyCollection<int>[] equal = [new[] { 1, 2 }, new List<int> { 3, 4 }, new HashSet<int> { 5, 6 }];

        var ex = Record.Exception(() =>
        {
            NumericsArgumentException.ThrowIfNotEqualLength(none);
            NumericsArgumentException.ThrowIfNotEqualLength(one);
            NumericsArgumentException.ThrowIfNotEqualLength(equal);
        });

        Assert.Null(ex);
    }

    [Theory]
    [InlineData(2, 3, 2)]
    [InlineData(2, 2, 3)]
    [InlineData(0, 1, 0)]
    public void ThrowIfNotEqualLength_NestedCollections_RejectsDifferentCounts(int first, int second, int third)
    {
        IReadOnlyCollection<int>[] collections = [new int[first], new int[second], new int[third]];

        var ex = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNotEqualLength(collections));

        Assert.Equal(EachCollectionMessage, ex.Message);
    }

    [Fact]
    public void ThrowIfNotEqualLength_NestedCollections_RejectsNull()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => NumericsArgumentException.ThrowIfNotEqualLength((IReadOnlyCollection<IReadOnlyCollection<int>>)null!));
    }

    [Fact]
    public void ThrowIfNotInSet_Value_NamesTheValue()
    {
        var set = new HashSet<string> { "a", "b" };

        var ex = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNotInSet("z", set));

        Assert.Equal("Value z is not in the set.", ex.Message);
    }

    [Fact]
    public void ThrowIfNotInSet_Values_NamesTheFirstValueThatIsMissing()
    {
        var set = new HashSet<int> { 1, 2, 3 };
        IReadOnlyCollection<int> values = [1, 7, 9];

        var ex = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNotInSet(values, set));

        Assert.Equal("Value 7 is not in the set.", ex.Message);
    }

    [Fact]
    public void ThrowIfNotInSet_Values_RejectsANullSet_EvenForNoValues()
    {
        IReadOnlyCollection<int> none = [];
        IReadOnlyCollection<int> some = [1];

        _ = Assert.Throws<ArgumentNullException>(() => NumericsArgumentException.ThrowIfNotInSet<int>(none, null!));
        _ = Assert.Throws<ArgumentNullException>(() => NumericsArgumentException.ThrowIfNotInSet<int>(some, null!));
    }

    [Fact]
    public void ThrowIfNotInSet_Values_AcceptsNoValues_AndRejectsAnyValueForAnEmptySet()
    {
        var emptySet = new HashSet<int>();
        IReadOnlyCollection<int> none = [];
        IReadOnlyCollection<int> some = [1];

        var noneEx = Record.Exception(() => NumericsArgumentException.ThrowIfNotInSet(none, emptySet));
        var ex = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNotInSet(some, emptySet));

        Assert.Null(noneEx);
        Assert.Equal("Value 1 is not in the set.", ex.Message);
    }

#pragma warning disable CS0618 // The obsolete ICollection overload is still part of the public surface
    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 3)]
    public void ThrowIfNotEqualLength_TwoCollections_AcceptsEqualCounts(int x, int y)
    {
        ICollection<int> first = new int[x];
        ICollection<int> second = new List<int>(new int[y]);

        var ex = Record.Exception(() => NumericsArgumentException.ThrowIfNotEqualLength(first, second));

        Assert.Null(ex);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 2)]
    public void ThrowIfNotEqualLength_TwoCollections_RejectsDifferentCounts(int x, int y)
    {
        ICollection<int> first = new int[x];
        ICollection<int> second = new List<int>(new int[y]);

        var ex = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNotEqualLength(first, second));

        Assert.Equal(CollectionsMessage, ex.Message);
    }

    [Fact]
    public void ThrowIfNotEqualLength_TwoCollections_RejectsNull()
    {
        ICollection<int> collection = [1];

        _ = Assert.Throws<ArgumentNullException>(() => NumericsArgumentException.ThrowIfNotEqualLength(null!, collection));
        _ = Assert.Throws<ArgumentNullException>(
            () => NumericsArgumentException.ThrowIfNotEqualLength(collection, (ICollection<int>)null!));
    }
#pragma warning restore CS0618

    [Fact]
    public void ThrowIfNotEqualLength_TwoReadOnlyCollections_RejectsANullSecondCollection()
    {
        IReadOnlyCollection<int> collection = [1];

        _ = Assert.Throws<ArgumentNullException>(
            () => NumericsArgumentException.ThrowIfNotEqualLength(collection, (IReadOnlyCollection<int>)null!));
    }

    [Fact]
    public void ThrowIfNotEqualLength_TwoSpans_NamesSpansInTheMessage()
    {
        var ex = Assert.Throws<NumericsArgumentException>(static () =>
        {
            ReadOnlySpan<int> x = [];
            ReadOnlySpan<int> y = [1];
            NumericsArgumentException.ThrowIfNotEqualLength(x, y);
        });

        Assert.Equal(SpansMessage, ex.Message);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(2, 2, true)]
    [InlineData(2, 3, false)]
    [InlineData(1, 0, false)]
    public void ThrowIfNotEqualLength_CollectionAndSpan_ComparesCountWithLength(int count, int length, bool equal)
    {
        ICollection<int> collection = new List<int>(new int[count]);
        IReadOnlyCollection<int> ReadOnlyListCollection = new int[count];

        var ex = Record.Exception(() =>
        {
            ReadOnlySpan<int> span = new int[length];
            NumericsArgumentException.ThrowIfNotEqualLength(collection, span);
        });
        var readOnlyEx = Record.Exception(() =>
        {
            ReadOnlySpan<int> span = new int[length];
            NumericsArgumentException.ThrowIfNotEqualLength(ReadOnlyListCollection, span);
        });

        AssertOutcome(equal, ex);
        AssertOutcome(equal, readOnlyEx);
    }

    [Fact]
    public void ThrowIfNotEqualLength_CollectionAndSpan_RejectsANullCollection()
    {
        _ = Assert.Throws<ArgumentNullException>(static () =>
        {
            ReadOnlySpan<int> span = [1];
            NumericsArgumentException.ThrowIfNotEqualLength((ICollection<int>)null!, span);
        });
        _ = Assert.Throws<ArgumentNullException>(static () =>
        {
            ReadOnlySpan<int> span = [1];
            NumericsArgumentException.ThrowIfNotEqualLength((IReadOnlyCollection<int>)null!, span);
        });
    }

    [Theory]
    [InlineData(2, 2, 2, true)]
    [InlineData(0, 0, 0, true)]
    [InlineData(2, 3, 2, false)]
    [InlineData(2, 2, 3, false)]
    [InlineData(3, 2, 2, false)]
    public void ThrowIfNotEqualLength_ThreeCollections_ComparesEveryCount(int x, int y, int z, bool equal)
    {
        ICollection<int> first = new int[x];
        ICollection<int> second = new int[y];
        ICollection<int> third = new int[z];
        IReadOnlyCollection<int> readOnlyFirst = new int[x];
        IReadOnlyCollection<int> readOnlySecond = new int[y];
        IReadOnlyCollection<int> readOnlyThird = new int[z];

        var ex = Record.Exception(() => NumericsArgumentException.ThrowIfNotEqualLength(first, second, third));
        var readOnlyEx = Record.Exception(
            () => NumericsArgumentException.ThrowIfNotEqualLength(readOnlyFirst, readOnlySecond, readOnlyThird));

        AssertOutcome(equal, ex);
        AssertOutcome(equal, readOnlyEx);
    }

    [Fact]
    public void ThrowIfNotEqualLength_ThreeCollections_RejectsNull()
    {
        ICollection<int> collection = [1];
        IReadOnlyCollection<int> ReadOnlyListCollection = [1];

        _ = Assert.Throws<ArgumentNullException>(() => NumericsArgumentException.ThrowIfNotEqualLength(null!, collection, collection));
        _ = Assert.Throws<ArgumentNullException>(() => NumericsArgumentException.ThrowIfNotEqualLength(collection, null!, collection));
        _ = Assert.Throws<ArgumentNullException>(() => NumericsArgumentException.ThrowIfNotEqualLength(collection, collection, (ICollection<int>)null!));
        _ = Assert.Throws<ArgumentNullException>(
            () => NumericsArgumentException.ThrowIfNotEqualLength(null!, ReadOnlyListCollection, ReadOnlyListCollection));
        _ = Assert.Throws<ArgumentNullException>(
            () => NumericsArgumentException.ThrowIfNotEqualLength(ReadOnlyListCollection, null!, ReadOnlyListCollection));
        _ = Assert.Throws<ArgumentNullException>(
            () => NumericsArgumentException.ThrowIfNotEqualLength(ReadOnlyListCollection, ReadOnlyListCollection, (IReadOnlyCollection<int>)null!));
    }

    [Theory]
    [InlineData(2, 2, 2, true)]
    [InlineData(2, 3, 2, false)]
    [InlineData(2, 2, 3, false)]
    public void ThrowIfNotEqualLength_ThreeSpans_ComparesEveryLength(int x, int y, int z, bool equal)
    {
        var ex = Record.Exception(() =>
        {
            ReadOnlySpan<int> first = new int[x];
            ReadOnlySpan<int> second = new int[y];
            ReadOnlySpan<int> third = new int[z];
            NumericsArgumentException.ThrowIfNotEqualLength(first, second, third);
        });

        if (equal)
        {
            Assert.Null(ex);
        }
        else
        {
            Assert.Equal(SpansMessage, Assert.IsType<NumericsArgumentException>(ex).Message);
        }
    }

    [Theory]
    [InlineData(2, 2, 2, true)]
    [InlineData(0, 0, 0, true)]
    [InlineData(2, 3, 2, false)]
    [InlineData(2, 2, 3, false)]
    public void ThrowIfNotEqualLength_TwoCollectionsAndSpan_ComparesEveryCount(int x, int y, int z, bool equal)
    {
        ICollection<int> first = new int[x];
        ICollection<int> second = new int[y];
        IReadOnlyCollection<int> readOnlyFirst = new int[x];
        IReadOnlyCollection<int> readOnlySecond = new int[y];

        var ex = Record.Exception(() =>
        {
            ReadOnlySpan<int> span = new int[z];
            NumericsArgumentException.ThrowIfNotEqualLength(first, second, span);
        });
        var readOnlyEx = Record.Exception(() =>
        {
            ReadOnlySpan<int> span = new int[z];
            NumericsArgumentException.ThrowIfNotEqualLength(readOnlyFirst, readOnlySecond, span);
        });

        AssertOutcome(equal, ex);
        AssertOutcome(equal, readOnlyEx);
    }

    [Fact]
    public void ThrowIfNotEqualLength_TwoCollectionsAndSpan_RejectsNull()
    {
        ICollection<int> collection = [1];
        IReadOnlyCollection<int> ReadOnlyListCollection = [1];

        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            ReadOnlySpan<int> span = [1];
            NumericsArgumentException.ThrowIfNotEqualLength(null!, collection, span);
        });
        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            ReadOnlySpan<int> span = [1];
            NumericsArgumentException.ThrowIfNotEqualLength(collection, null!, span);
        });
        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            ReadOnlySpan<int> span = [1];
            NumericsArgumentException.ThrowIfNotEqualLength(null!, ReadOnlyListCollection, span);
        });
        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            ReadOnlySpan<int> span = [1];
            NumericsArgumentException.ThrowIfNotEqualLength(ReadOnlyListCollection, null!, span);
        });
    }

    private static void AssertOutcome(bool equal, Exception? ex)
    {
        if (equal)
        {
            Assert.Null(ex);
        }
        else
        {
            Assert.Equal(CollectionsMessage, Assert.IsType<NumericsArgumentException>(ex).Message);
        }
    }
}

public class CoverageDataEmptySequenceExceptionTests
{
    private const string DefaultMessage = "Sequence contains no elements.";

    [Fact]
    public void IsANumericsArgumentException()
    {
        _ = Assert.IsAssignableFrom<NumericsArgumentException>(new EmptySequenceException());
    }

    [Fact]
    public void Constructors_UseTheDefaultMessageForANullMessage()
    {
        var inner = new InvalidOperationException("inner");

        Assert.Equal(DefaultMessage, new EmptySequenceException().Message);
        Assert.Equal(DefaultMessage, new EmptySequenceException(null!).Message);
        Assert.Equal(DefaultMessage, new EmptySequenceException(null!, inner).Message);
        Assert.Same(inner, new EmptySequenceException(null!, inner).InnerException);
        Assert.Equal("custom", new EmptySequenceException("custom", inner).Message);
    }

    [Fact]
    public void Throw_UsesTheDefaultMessage()
    {
        var ex = Assert.Throws<EmptySequenceException>(EmptySequenceException.Throw);

        Assert.Equal(DefaultMessage, ex.Message);
    }

    [Fact]
    public void ThrowIfEmpty_Collection_RejectsAnEmptyCollectionOnly()
    {
        ICollection<int> empty = new List<int>();
        ICollection<int> nonEmpty = new List<int> { 1 };

        var ex = Assert.Throws<EmptySequenceException>(() => EmptySequenceException.ThrowIfEmpty(empty));
        var none = Record.Exception(() => EmptySequenceException.ThrowIfEmpty(nonEmpty));

        Assert.Equal(DefaultMessage, ex.Message);
        Assert.Null(none);
    }

    [Fact]
    public void ThrowIfEmpty_Collection_RejectsNull()
    {
        _ = Assert.Throws<ArgumentNullException>(() => EmptySequenceException.ThrowIfEmpty((ICollection<int>)null!));
    }

    [Fact]
    public void ThrowIfEmpty_Span_RejectsAnEmptySpanOnly()
    {
        var ex = Assert.Throws<EmptySequenceException>(static () => EmptySequenceException.ThrowIfEmpty(ReadOnlySpan<int>.Empty));
        var none = Record.Exception(static () => EmptySequenceException.ThrowIfEmpty<int>([1]));

        Assert.Equal(DefaultMessage, ex.Message);
        Assert.Null(none);
    }
}
