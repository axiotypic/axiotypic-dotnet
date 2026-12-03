// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class NumericsArgumentExceptionTests
{
    private static readonly int[] s_inSet = [1, 2];
    private static readonly int[] s_mixedSet = [1, 99];

    [Fact]
    public void DefaultConstructor_HasMessage()
    {
        var ex = new NumericsArgumentException();
        Assert.NotNull(ex.Message);
    }

    [Fact]
    public void MessageConstructor_SetsMessage()
    {
        var ex = new NumericsArgumentException("oops");
        Assert.Contains("oops", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MessageAndInnerConstructor_PreservesInner()
    {
        var inner = new InvalidOperationException("inner");
        var ex = new NumericsArgumentException("oops", inner);
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void MessageAndParamNameConstructor_SetsParamName()
    {
        var ex = new NumericsArgumentException("oops", "x");
        Assert.Equal("x", ex.ParamName);
    }

    [Fact]
    public void Throw_NoArgs_Throws()
    {
        _ = Assert.Throws<NumericsArgumentException>(NumericsArgumentException.Throw);
    }

    [Fact]
    public void Throw_Message_PassesMessage()
    {
        var ex = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.Throw("oops"));
        Assert.Contains("oops", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Throw_MessageAndInner_PassesBoth()
    {
        var inner = new InvalidOperationException("inner");
        var ex = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.Throw("oops", inner));
        Assert.Same(inner, ex.InnerException);
    }

    [Fact]
    public void ThrowIfNot_True_NoThrow()
    {
        NumericsArgumentException.ThrowIfNot(true);
    }

    [Fact]
    public void ThrowIfNot_False_Throws()
    {
        _ = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNot(false));
    }

    [Fact]
    public void ThrowIfNotInSet_Single_InSet_NoThrow()
    {
        var set = new HashSet<int> { 1, 2, 3 };
        NumericsArgumentException.ThrowIfNotInSet(2, set);
    }

    [Fact]
    public void ThrowIfNotInSet_Single_OutOfSet_Throws()
    {
        var set = new HashSet<int> { 1, 2, 3 };
        _ = Assert.Throws<NumericsArgumentException>(() => NumericsArgumentException.ThrowIfNotInSet(99, set));
    }

    [Fact]
    public void ThrowIfNotInSet_Single_NullSet_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => NumericsArgumentException.ThrowIfNotInSet(2, null!));
    }

    [Fact]
    public void ThrowIfNotInSet_Collection_AllInSet_NoThrow()
    {
        var set = new HashSet<int> { 1, 2, 3 };
        NumericsArgumentException.ThrowIfNotInSet(s_inSet, set);
    }

    [Fact]
    public void ThrowIfNotInSet_Collection_OutOfSet_Throws()
    {
        var set = new HashSet<int> { 1, 2, 3 };
        _ = Assert.Throws<NumericsArgumentException>(
            () => NumericsArgumentException.ThrowIfNotInSet(s_mixedSet, set));
    }

    [Fact]
    public void ThrowIfNotInSet_Collection_Empty_NoThrow()
    {
        var set = new HashSet<int> { 1, 2, 3 };
        NumericsArgumentException.ThrowIfNotInSet(Array.Empty<int>(), set);
    }

    [Fact]
    public void ThrowIfNotInSet_Collection_NullValues_Throws()
    {
        var set = new HashSet<int> { 1, 2, 3 };
        _ = Assert.Throws<ArgumentNullException>(
            () => NumericsArgumentException.ThrowIfNotInSet(null!, set));
    }

    [Fact]
    public void ThrowIfNotEqualLength_TwoSpans_Equal_NoThrow()
    {
        ReadOnlySpan<int> x = [1, 2, 3];
        ReadOnlySpan<int> y = [4, 5, 6];
        NumericsArgumentException.ThrowIfNotEqualLength(x, y);
    }

    [Fact]
    public void ThrowIfNotEqualLength_TwoSpans_Different_Throws()
    {
        _ = Assert.Throws<NumericsArgumentException>(static () =>
        {
            ReadOnlySpan<int> x = [1, 2, 3];
            ReadOnlySpan<int> y = [4, 5];
            NumericsArgumentException.ThrowIfNotEqualLength(x, y);
        });
    }

    [Fact]
    public void ThrowIfNotEqualLength_ThreeSpans_Equal_NoThrow()
    {
        Assert.True(true);
        ThreeSpansEqualLength();

        static void ThreeSpansEqualLength()
        {
            ReadOnlySpan<int> x = [1, 2, 3];
            ReadOnlySpan<int> y = [4, 5, 6];
            ReadOnlySpan<int> z = [7, 8, 9];
            NumericsArgumentException.ThrowIfNotEqualLength(x, y, z);
        }
    }

    [Fact]
    public void ThrowIfNotEqualLength_ThreeSpans_Different_Throws()
    {
        _ = Assert.Throws<NumericsArgumentException>(static () =>
        {
            ReadOnlySpan<int> x = [1, 2, 3];
            ReadOnlySpan<int> y = [4, 5, 6];
            ReadOnlySpan<int> z = [7, 8];
            NumericsArgumentException.ThrowIfNotEqualLength(x, y, z);
        });
    }

    [Fact]
    public void ThrowIfNotEqualLength_TwoIReadOnlyCollections_Equal_NoThrow()
    {
        IReadOnlyCollection<int> x = [1, 2, 3];
        IReadOnlyCollection<int> y = [4, 5, 6];
        NumericsArgumentException.ThrowIfNotEqualLength(x, y);
    }

    [Fact]
    public void ThrowIfNotEqualLength_TwoIReadOnlyCollections_Different_Throws()
    {
        IReadOnlyCollection<int> x = [1, 2, 3];
        IReadOnlyCollection<int> y = [4, 5];
        _ = Assert.Throws<NumericsArgumentException>(
            () => NumericsArgumentException.ThrowIfNotEqualLength(x, y));
    }

    [Fact]
    public void ThrowIfNotEqualLength_TwoIReadOnlyCollections_NullX_Throws()
    {
        IReadOnlyCollection<int> y = [4, 5];
        _ = Assert.Throws<ArgumentNullException>(
            () => NumericsArgumentException.ThrowIfNotEqualLength(null!, y));
    }

    [Fact]
    public void ThrowIfNotEqualLength_ThreeIReadOnlyCollections_Equal_NoThrow()
    {
        IReadOnlyCollection<int> x = [1, 2, 3];
        IReadOnlyCollection<int> y = [4, 5, 6];
        IReadOnlyCollection<int> z = [7, 8, 9];
        NumericsArgumentException.ThrowIfNotEqualLength(x, y, z);
    }

    [Fact]
    public void ThrowIfNotEqualLength_ThreeIReadOnlyCollections_Different_Throws()
    {
        IReadOnlyCollection<int> x = [1, 2, 3];
        IReadOnlyCollection<int> y = [4, 5, 6];
        IReadOnlyCollection<int> z = [7, 8];
        _ = Assert.Throws<NumericsArgumentException>(
            () => NumericsArgumentException.ThrowIfNotEqualLength(x, y, z));
    }

    [Fact]
    public void ThrowIfNotEqualLength_NestedCollectionsWithNullElements_ThrowsArgumentNullException()
    {
        IReadOnlySeries[] seriesWithNullFirst = [null!];
        IReadOnlySeries[] seriesWithNullSecond = [Series.Create([1, 2]), null!];
        _ = Assert.Throws<ArgumentNullException>(() => NumericsArgumentException.ThrowIfNotEqualLength(seriesWithNullFirst));
        _ = Assert.Throws<ArgumentNullException>(() => NumericsArgumentException.ThrowIfNotEqualLength(seriesWithNullSecond));

        IReadOnlyCollection<int>[] collectionsWithNullFirst = [null!];
        IReadOnlyCollection<int>[] collectionsWithNullSecond = [[1, 2], null!];
        _ = Assert.Throws<ArgumentNullException>(() => NumericsArgumentException.ThrowIfNotEqualLength(collectionsWithNullFirst));
        _ = Assert.Throws<ArgumentNullException>(() => NumericsArgumentException.ThrowIfNotEqualLength(collectionsWithNullSecond));
    }
}
