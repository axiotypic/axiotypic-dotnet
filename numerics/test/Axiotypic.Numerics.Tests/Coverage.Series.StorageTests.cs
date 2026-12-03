// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Collections;

namespace Axiotypic.Numerics;

/// <summary>
/// Storage of <see cref="Series{T}"/> and <see cref="ReadOnlySeries{T}"/>: which construction paths
/// share the caller's memory and which copy it, slices, conversions, the interface members,
/// equality, and the element types and category values a series refuses.
/// </summary>
public sealed class SeriesStorageCoverageTests
{
    private static CategorySet<int> Categories(params int[] values)
    {
        return new CategorySet<int>(values);
    }

    private static ValueLabelCollection<int> Labels(int value, string label)
    {
        return new ValueLabelCollection<int> { { value, label } };
    }

    private static ReadOnlyCategorySet<int> ReadOnlyCategories(params int[] values)
    {
        return new ReadOnlyCategorySet<int>((IEnumerable<int>)values);
    }

    private static ReadOnlyValueLabelCollection<int> ReadOnlyLabels(int value, string label)
    {
        return new ReadOnlyValueLabelCollection<int>([new ValueLabel<int>(value, label)]);
    }

    // True when the span is exactly the storage of the array: the same first element and the same length.
    private static bool IsStorageOf<T>(ReadOnlySpan<T> span, T[] array)
    {
        return span.Length == array.Length && span.Overlaps(array, out var offset) && offset == 0;
    }

    // -------- Construction: sharing and copying --------

    [Fact]
    public void Ctor_Length_CreatesAZeroedSeriesWithTheTypeTags()
    {
        var series = new Series<int>(3);

        Assert.Equal(3, series.Length);
        Assert.Equal([0, 0, 0], series.ToArray());
        Assert.Null(series.Name);
        Assert.Equal(SeriesDataType.Int32, series.DataType);
        Assert.Equal(typeof(int), series.ItemType);
        Assert.True(series.IsNumeric);
        Assert.False(series.IsNullable);
        Assert.False(series.IsCategorical);
        Assert.False(series.HasValueLabels);
        Assert.False(series.IsEmpty);
        Assert.True(new Series<int>(0).IsEmpty);
    }

    [Fact]
    public void Ctor_Array_SharesTheArray()
    {
        int[] values = [1, 2, 3];
        var series = new Series<int>(values, "shared");

        values[0] = 9;
        series[1] = 7;

        Assert.Equal(9, series[0]);
        Assert.Equal(7, values[1]);
        Assert.True(IsStorageOf<int>(series.AsMemory().Span, values));
        Assert.True(series.AsSpan().Overlaps(values));
        Assert.True(series.AsReadOnlySpan().Overlaps(values));
        Assert.Equal("shared", series.Name);
    }

    [Fact]
    public void Ctor_Memory_SharesTheMemory()
    {
        int[] values = [1, 2, 3, 4, 5];
        var series = new Series<int>(values.AsMemory(1, 3));

        Assert.Equal([2, 3, 4], series.ToArray());

        series[0] = 20;
        values[3] = 40;

        Assert.Equal(20, values[1]);
        Assert.Equal(40, series[2]);
    }

    [Fact]
    public void Create_FromAnArrayOrMemory_SharesIt()
    {
        int[] values = [1, 2, 3];

        var fromArray = Series.Create(values, "a");
        var fromMemory = Series.Create(values.AsMemory(), "m");

        Assert.True(IsStorageOf<int>(fromArray.AsMemory().Span, values));
        Assert.True(IsStorageOf<int>(fromMemory.AsMemory().Span, values));

        fromArray[0] = 10;
        Assert.Equal(10, values[0]);
        Assert.Equal(10, fromMemory[0]);
    }

    [Fact]
    public void Create_FromASpanOrCollectionExpression_CopiesIt()
    {
        int[] values = [1, 2, 3];
        ReadOnlySpan<int> span = values;

        var fromSpan = Series.Create(span);
        var fromNamedSpan = Series.Create(span, "named", Categories(1, 2, 3), Labels(1, "one"));
        Series<int> fromExpression = [.. values];

        values[0] = 99;

        Assert.Equal([1, 2, 3], fromSpan.ToArray());
        Assert.Equal([1, 2, 3], fromNamedSpan.ToArray());
        Assert.Equal([1, 2, 3], fromExpression.ToArray());
        Assert.False(fromSpan.AsSpan().Overlaps(values));
        Assert.False(fromNamedSpan.AsSpan().Overlaps(values));
        Assert.False(fromExpression.AsSpan().Overlaps(values));
        Assert.Null(fromSpan.Name);
        Assert.Equal("named", fromNamedSpan.Name);
        Assert.True(fromNamedSpan.IsCategorical);
        Assert.True(fromNamedSpan.HasValueLabels);
    }

    [Fact]
    public void ToArray_CopiesTheElements()
    {
        var series = Series.Create([1, 2, 3]);

        var copy = series.ToArray();
        copy[0] = 99;

        Assert.Equal(1, series[0]);
        Assert.NotSame(copy, series.ToArray());
    }

    [Fact]
    public void ReadOnly_Ctor_Array_And_Memory_ShareTheStorage()
    {
        int[] values = [1, 2, 3];

        var fromArray = new ReadOnlySeries<int>(values, "a");
        var fromMemory = new ReadOnlySeries<int>(new ReadOnlyMemory<int>(values, 1, 2));

        values[1] = 20;

        Assert.Equal(20, fromArray[1]);
        Assert.Equal(20, fromMemory[0]);
        Assert.True(IsStorageOf(fromArray.AsReadOnlyMemory().Span, values));
        Assert.Equal(2, fromMemory.AsReadOnlyMemory().Length);
        Assert.True(fromArray.AsReadOnlySpan().Overlaps(values));
        Assert.Equal("a", fromArray.Name);
        Assert.Null(fromMemory.Name);
    }

    [Fact]
    public void ReadOnly_Create_FromAnArrayOrMemory_SharesIt_AndFromASpanCopiesIt()
    {
        int[] values = [1, 2, 3];
        ReadOnlySpan<int> span = values;

        var fromArray = ReadOnlySeries.Create(values);
        var fromMemory = ReadOnlySeries.Create(new ReadOnlyMemory<int>(values), "m");
        var fromSpan = ReadOnlySeries.Create(span);
        var fromNamedSpan = ReadOnlySeries.Create(span, "s", ReadOnlyCategories(1, 2, 3), ReadOnlyLabels(1, "one"));
        ReadOnlySeries<int> fromExpression = [.. values];

        values[0] = 99;

        Assert.Equal(99, fromArray[0]);
        Assert.Equal(99, fromMemory[0]);
        Assert.Equal("m", fromMemory.Name);
        Assert.Equal([1, 2, 3], fromSpan.AsReadOnlySpan().ToArray());
        Assert.Equal([1, 2, 3], fromNamedSpan.AsReadOnlySpan().ToArray());
        Assert.Equal([1, 2, 3], fromExpression.AsReadOnlySpan().ToArray());
        Assert.Equal("s", fromNamedSpan.Name);
        Assert.True(fromNamedSpan.IsCategorical);
        Assert.True(fromNamedSpan.HasValueLabels);
    }

    [Fact]
    public void ReadOnly_Create_ReturnsTheSharedEmptySeries_OnlyWhenNothingDistinguishesTheResult()
    {
        var empty = ReadOnlySeries<int>.Empty;
        Assert.True(empty.IsEmpty);
        Assert.Null(empty.Name);

        Assert.Same(empty, ReadOnlySeries.Create(ReadOnlyMemory<int>.Empty));
        Assert.Same(empty, ReadOnlySeries.Create(Array.Empty<int>()));
        Assert.Same(empty, ReadOnlySeries.Create(ReadOnlySpan<int>.Empty));
        Assert.Same(empty, ReadOnlySeries.Create(ReadOnlySpan<int>.Empty, name: null));

        var emptyCategories = new ReadOnlyCategorySet<int>();
        var emptyLabels = new ReadOnlyValueLabelCollection<int>([]);

        AssertDistinctEmpty(ReadOnlySeries.Create(ReadOnlyMemory<int>.Empty, "n"), "n");
        AssertDistinctEmpty(ReadOnlySeries.Create(ReadOnlyMemory<int>.Empty, categories: emptyCategories), null);
        AssertDistinctEmpty(ReadOnlySeries.Create(ReadOnlyMemory<int>.Empty, valueLabels: emptyLabels), null);

        AssertDistinctEmpty(ReadOnlySeries.Create(Array.Empty<int>(), "n"), "n");
        AssertDistinctEmpty(ReadOnlySeries.Create(Array.Empty<int>(), categories: emptyCategories), null);
        AssertDistinctEmpty(ReadOnlySeries.Create(Array.Empty<int>(), valueLabels: emptyLabels), null);

        AssertDistinctEmpty(ReadOnlySeries.Create(ReadOnlySpan<int>.Empty, "n"), "n");
        AssertDistinctEmpty(ReadOnlySeries.Create(ReadOnlySpan<int>.Empty, categories: emptyCategories), null);
        AssertDistinctEmpty(ReadOnlySeries.Create(ReadOnlySpan<int>.Empty, valueLabels: emptyLabels), null);

        static void AssertDistinctEmpty(ReadOnlySeries<int> series, string? name)
        {
            Assert.NotSame(ReadOnlySeries<int>.Empty, series);
            Assert.True(series.IsEmpty);
            Assert.Equal(name, series.Name);
        }
    }

    [Fact]
    public void ReadOnly_Create_FilledSeries()
    {
        Assert.Equal([7, 7, 7], ReadOnlySeries.Create(3, 7, "sevens").AsReadOnlySpan().ToArray());
        Assert.Equal("sevens", ReadOnlySeries.Create(3, 7, "sevens").Name);

        Assert.Equal([0.0, 0.0], ReadOnlySeries.CreateZeroes<double>(2, "zeroes").AsReadOnlySpan().ToArray());
        Assert.Equal("zeroes", ReadOnlySeries.CreateZeroes<double>(2, "zeroes").Name);
        Assert.Equal([1.0, 1.0], ReadOnlySeries.CreateOnes<double>(2, "ones").AsReadOnlySpan().ToArray());
        Assert.Equal("ones", ReadOnlySeries.CreateOnes<double>(2, "ones").Name);

        Assert.Same(ReadOnlySeries<double>.Empty, ReadOnlySeries.CreateZeroes<double>(0));
    }

    [Fact]
    public void NullArray_IsRejected()
    {
        int[] none = null!;

        _ = Assert.Throws<ArgumentNullException>(() => new Series<int>(none));
        _ = Assert.Throws<ArgumentNullException>(() => Series.Create(none));
        _ = Assert.Throws<ArgumentNullException>(() => new ReadOnlySeries<int>(none));
        _ = Assert.Throws<ArgumentNullException>(() => ReadOnlySeries.Create(none));
        _ = Assert.Throws<ArgumentNullException>(() =>
        {
            ReadOnlySeries<int> series = none;
            return series;
        });
    }

    // -------- Unsupported element types --------

    [Fact]
    public void UnsupportedElementTypes_AreRejectedAtConstruction()
    {
        decimal[] decimals = [1m, 2m];
        Guid[] guids = [Guid.Empty];

        _ = Assert.Throws<ArgumentException>(() => new Series<decimal>(2));
        _ = Assert.Throws<ArgumentException>(() => new Series<decimal>(new decimal[2]));
        _ = Assert.Throws<ArgumentException>(() => new Series<Guid>(new Guid[2].AsMemory()));
        _ = Assert.Throws<ArgumentException>(() => Series.Create(decimals));
        _ = Assert.Throws<ArgumentException>(() => Series.Create(2, Guid.Empty));
        _ = Assert.Throws<ArgumentException>(() => Series.CreateZeroes<decimal>(2));
        _ = Assert.Throws<ArgumentException>(() => new ReadOnlySeries<decimal>(new decimal[2]));
        _ = Assert.Throws<ArgumentException>(() => new ReadOnlySeries<Guid>(new ReadOnlyMemory<Guid>(new Guid[2])));
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries.Create(guids));
    }

    // -------- Category validation --------

    [Fact]
    public void Construction_ValidatesElementsAgainstTheCategorySet()
    {
        int[] outsideTheSet = [1, 2, 5];
        var valid = new Series<int>([1, 2, 2, 3], "valid", Categories(1, 2, 3));
        Assert.True(valid.IsCategorical);
        Assert.Equal(3, valid.Categories.Count);

        _ = Assert.Throws<NumericsArgumentException>(() => new Series<int>([1, 2, 5], categories: Categories(1, 2, 3)));
        _ = Assert.Throws<NumericsArgumentException>(
            () => new Series<int>(outsideTheSet.AsMemory(), categories: Categories(1, 2, 3)));
        _ = Assert.Throws<NumericsArgumentException>(() => Series.Create([1, 2, 5], categories: Categories(1, 2, 3)));
        _ = Assert.Throws<NumericsArgumentException>(() => Series.Create(2, 5, categories: Categories(1, 2, 3)));
        _ = Assert.Throws<NumericsArgumentException>(
            () => new ReadOnlySeries<int>([1, 2, 5], categories: ReadOnlyCategories(1, 2, 3)));
        _ = Assert.Throws<NumericsArgumentException>(
            () => ReadOnlySeries.Create([1, 2, 5], categories: ReadOnlyCategories(1, 2, 3)));

        var readOnly = new ReadOnlySeries<int>([3, 1], categories: ReadOnlyCategories(1, 2, 3));
        Assert.True(readOnly.IsCategorical);
        Assert.Equal(3, readOnly.Categories.Count);
    }

    [Fact]
    public void Indexer_ValidatesAnAssignedValueAgainstTheCategorySet()
    {
        var series = new Series<int>([1, 2, 3], categories: Categories(1, 2, 3));

        series[0] = 3;
        Assert.Equal(3, series[0]);

        _ = Assert.Throws<NumericsArgumentException>(() => series[1] = 4);
        Assert.Equal(2, series[1]);

        // A write through the span or the memory is not checked.
        series.AsSpan()[1] = 4;
        series.AsMemory().Span[2] = 5;
        Assert.Equal([3, 4, 5], series.ToArray());
    }

    [Fact]
    public void Indexer_OfAnUncategorisedSeries_AcceptsAnyValue()
    {
        var series = new Series<int>(2);
        _ = series.Categories;

        series[1] = 42;

        Assert.Equal(42, series[1]);
        Assert.False(series.IsCategorical);
    }

    [Fact]
    public void Indexer_OutsideTheSeries_Throws()
    {
        var series = Series.Create([1, 2, 3]);
        var readOnly = series.AsReadOnly();

        _ = Assert.Throws<IndexOutOfRangeException>(() => series[3]);
        _ = Assert.Throws<IndexOutOfRangeException>(() => series[-1]);
        _ = Assert.Throws<IndexOutOfRangeException>(() => series[3] = 1);
        _ = Assert.Throws<IndexOutOfRangeException>(() => readOnly[3]);
        _ = Assert.Throws<IndexOutOfRangeException>(() => readOnly[-1]);
    }

    [Fact]
    public void CategoriesAndValueLabels_AreCreatedOnFirstUse()
    {
        var series = new Series<int>(2);
        Assert.Empty(series.Categories);
        Assert.Same(series.Categories, series.Categories);
        Assert.Empty(series.ValueLabels);
        Assert.Same(series.ValueLabels, series.ValueLabels);
        Assert.False(series.IsCategorical);
        Assert.False(series.HasValueLabels);

        series.ValueLabels.Add(0, "zero");
        Assert.True(series.HasValueLabels);

        var readOnly = new ReadOnlySeries<int>(new int[2]);
        Assert.Empty(readOnly.Categories);
        Assert.Same(readOnly.Categories, readOnly.Categories);
        Assert.Empty(readOnly.ValueLabels);
        Assert.Same(readOnly.ValueLabels, readOnly.ValueLabels);
        Assert.False(readOnly.IsCategorical);
        Assert.False(readOnly.HasValueLabels);
    }

    // -------- Slices --------

    [Fact]
    public void Slice_FromAStart_SharesStorageAndKeepsMetadata()
    {
        var categories = Categories(1, 2, 3, 4, 5);
        var labels = Labels(1, "one");
        var series = new Series<int>([1, 2, 3, 4, 5], "s", categories, labels);

        var tail = series.Slice(2);

        Assert.Equal([3, 4, 5], tail.ToArray());
        Assert.Equal("s", tail.Name);
        Assert.Same(categories, tail.Categories);
        Assert.Same(labels, tail.ValueLabels);

        tail[0] = 5;
        Assert.Equal(5, series[2]);

        Assert.True(series.Slice(5).IsEmpty);
        Assert.Equal(5, series.Slice(0).Length);
    }

    [Fact]
    public void Slice_StartAndLength_SharesStorage()
    {
        var series = Series.Create([1, 2, 3, 4, 5], "s");

        var middle = series.Slice(1, 3);

        Assert.Equal([2, 3, 4], middle.ToArray());
        Assert.Equal("s", middle.Name);

        series[2] = 30;
        Assert.Equal(30, middle[1]);

        Assert.True(series.Slice(5, 0).IsEmpty);
        Assert.True(series.Slice(0, 0).IsEmpty);
        Assert.Equal(series.ToArray(), series.Slice(0, 5).ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Slice_CopyFlag_DecidesWhetherMetadataIsShared_NotTheElements(bool copy)
    {
        var categories = Categories(1, 2, 3, 4, 5);
        var labels = Labels(1, "one");
        var series = new Series<int>([1, 2, 3, 4, 5], "s", categories, labels);

        var slice = series.Slice(1, 3, copy);

        Assert.Equal([2, 3, 4], slice.ToArray());
        Assert.Equal("s", slice.Name);
        Assert.True(slice.IsCategorical);
        Assert.True(slice.HasValueLabels);
        Assert.Equal(!copy, ReferenceEquals(categories, slice.Categories));
        Assert.Equal(!copy, ReferenceEquals(labels, slice.ValueLabels));
        Assert.True(slice.Categories.SetEquals(categories));
        Assert.True(slice.ValueLabels.ContainsValue(1));

        slice[0] = 5;
        Assert.Equal(5, series[1]);
    }

    [Fact]
    public void Slice_Copy_OfAnUndecoratedSeries_StaysUndecorated()
    {
        var slice = Series.Create([1, 2, 3]).Slice(0, 2, copy: true);

        Assert.False(slice.IsCategorical);
        Assert.False(slice.HasValueLabels);
    }

    [Fact]
    public void Slice_OutsideTheSeries_Throws()
    {
        var series = Series.Create([1, 2, 3]);
        var readOnly = series.AsReadOnly();

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => series.Slice(4));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => series.Slice(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => series.Slice(2, 2));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => series.Slice(0, -1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => series.Slice(4, 0));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => series.Slice(2, 2, copy: true));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => series.Slice(2, 2, copy: false));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ((ISeries<int>)series).Slice(2, 2));

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => readOnly.Slice(4));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => readOnly.Slice(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => readOnly.Slice(2, 2));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => readOnly.Slice(2, 2, copy: true));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ((IReadOnlySeries<int>)readOnly).Slice(2, 2));
    }

    [Fact]
    public void Slice_ThroughTheInterfaces_ReturnsASeriesOverTheSameStorage()
    {
        var series = Series.Create([1, 2, 3, 4], "s");

        var mutable = ((ISeries<int>)series).Slice(1, 2);
        var readOnly = ((IReadOnlySeries<int>)series).Slice(1, 2);

        _ = Assert.IsType<Series<int>>(mutable);
        _ = Assert.IsType<Series<int>>(readOnly);
        Assert.Equal("s", mutable.Name);

        mutable[0] = 20;
        Assert.Equal(20, series[1]);
        Assert.Equal(20, readOnly[0]);
    }

    [Fact]
    public void ReadOnly_Slice_AllForms()
    {
        int[] values = [1, 2, 3, 4, 5];
        var categories = ReadOnlyCategories(1, 2, 3, 4, 5);
        var labels = ReadOnlyLabels(1, "one");
        var series = new ReadOnlySeries<int>(values, "r", categories, labels);

        var tail = series.Slice(3);
        Assert.Equal([4, 5], tail.AsReadOnlySpan().ToArray());
        Assert.Equal("r", tail.Name);
        Assert.Same(categories, tail.Categories);
        Assert.Same(labels, tail.ValueLabels);
        Assert.True(series.Slice(5).IsEmpty);

        var middle = series.Slice(1, 2);
        Assert.Equal([2, 3], middle.AsReadOnlySpan().ToArray());
        Assert.Same(categories, middle.Categories);

        var shared = series.Slice(1, 2, copy: false);
        Assert.Equal([2, 3], shared.AsReadOnlySpan().ToArray());
        Assert.Same(categories, shared.Categories);
        Assert.Same(labels, shared.ValueLabels);

        var copied = series.Slice(1, 2, copy: true);
        Assert.Equal([2, 3], copied.AsReadOnlySpan().ToArray());
        Assert.NotSame(categories, copied.Categories);
        Assert.NotSame(labels, copied.ValueLabels);
        Assert.True(copied.Categories.SetEquals(categories));
        Assert.True(copied.ValueLabels.ContainsValue(1));

        var viaInterface = ((IReadOnlySeries<int>)series).Slice(1, 2);
        _ = Assert.IsType<ReadOnlySeries<int>>(viaInterface);
        Assert.Equal("r", viaInterface.Name);

        // Every slice is a view of the same storage.
        values[1] = 20;
        Assert.Equal(20, middle[0]);
        Assert.Equal(20, shared[0]);
        Assert.Equal(20, copied[0]);
        Assert.Equal(20, viaInterface[0]);
    }

    [Fact]
    public void ReadOnly_Slice_Copy_OfAnUndecoratedSeries_StaysUndecorated()
    {
        var slice = new ReadOnlySeries<int>([1, 2, 3]).Slice(0, 2, copy: true);

        Assert.False(slice.IsCategorical);
        Assert.False(slice.HasValueLabels);
    }

    // -------- Conversions --------

    [Fact]
    public void ImplicitConversions_ToASeries_ShareTheSource()
    {
        int[] values = [1, 2, 3];

        Series<int> fromArray = values;
        Series<int> fromMemory = values.AsMemory(1);

        Assert.Null(fromArray.Name);
        Assert.True(IsStorageOf<int>(fromArray.AsMemory().Span, values));
        Assert.Equal([2, 3], fromMemory.ToArray());

        fromMemory[0] = 20;
        Assert.Equal(20, values[1]);
        Assert.Equal(20, fromArray[1]);
    }

    [Fact]
    public void ImplicitConversion_ToMemory_ReturnsTheStorage_OrDefaultForNull()
    {
        int[] values = [1, 2, 3];
        var series = new Series<int>(values);
        Series<int>? none = null;

        Memory<int> memory = series;
        Memory<int> fromNull = none;

        Assert.True(IsStorageOf<int>(memory.Span, values));
        Assert.Equal(3, memory.Length);
        Assert.True(fromNull.IsEmpty);
    }

    [Fact]
    public void ImplicitConversion_ToAReadOnlySeries_IsAView_OrEmptyForNull()
    {
        var series = new Series<int>([1, 2, 3], "s");
        Series<int> none = null!;

        ReadOnlySeries<int> view = series;
        ReadOnlySeries<int> fromNull = none;

        Assert.Equal("s", view.Name);
        series[0] = 10;
        Assert.Equal(10, view[0]);
        Assert.True(fromNull.IsEmpty);
    }

    [Fact]
    public void ReadOnly_ImplicitConversions()
    {
        int[] values = [1, 2, 3];
        ReadOnlySeries<int> none = null!;

        ReadOnlySeries<int> fromArray = values;
        ReadOnlySeries<int> fromMemory = new ReadOnlyMemory<int>(values, 1, 2);
        ReadOnlyMemory<int> memory = fromArray;
        ReadOnlyMemory<int> fromNull = none;

        values[1] = 20;

        Assert.Equal(20, fromArray[1]);
        Assert.Equal([20, 3], fromMemory.AsReadOnlySpan().ToArray());
        Assert.True(IsStorageOf(memory.Span, values));
        Assert.True(fromNull.IsEmpty);
    }

    [Fact]
    public void AsReadOnly_SharesStorageAndCategories_AndCopiesValueLabels()
    {
        var categories = Categories(1, 2, 3, 4);
        var labels = Labels(1, "one");
        var series = new Series<int>([1, 2, 3], "s", categories, labels);

        var view = series.AsReadOnly();

        Assert.Equal("s", view.Name);
        Assert.True(view.IsCategorical);
        Assert.True(view.Categories.SetEquals(categories));
        Assert.True(view.HasValueLabels);
        Assert.True(view.ValueLabels.TryGetLabel(1, out var label));
        Assert.Equal("one", label);

        series[0] = 3;
        Assert.Equal(3, view[0]);

        // The value labels were copied, so a later label does not reach the view.
        labels.Add(2, "two");
        Assert.False(view.ValueLabels.ContainsValue(2));
    }

    [Fact]
    public void AsReadOnly_OfAnUndecoratedSeries_IsUndecorated()
    {
        var series = Series.Create([1, 2, 3]);
        _ = series.Categories;
        _ = series.ValueLabels;

        var view = series.AsReadOnly();

        Assert.Null(view.Name);
        Assert.False(view.IsCategorical);
        Assert.False(view.HasValueLabels);
    }

    [Fact]
    public void AsReadOnly_ThroughTheBaseAndTheInterfaces_ReturnsTheTypedView()
    {
        var series = Series.Create([1, 2, 3], "s");
        Series untyped = series;

        var fromBase = untyped.AsReadOnly();
        var fromInterface = ((ISeries)series).AsReadOnly();
        var fromGenericInterface = ((ISeries<int>)series).AsReadOnly();

        Assert.Equal([1, 2, 3], Assert.IsType<ReadOnlySeries<int>>(fromBase).AsReadOnlySpan().ToArray());
        Assert.Equal("s", Assert.IsType<ReadOnlySeries<int>>(fromInterface).Name);
        Assert.Equal(3, Assert.IsType<ReadOnlySeries<int>>(fromGenericInterface).Length);
    }

    [Fact]
    public void ToSeries_CopiesStorageAndMetadata()
    {
        int[] values = [1, 2, 3];
        var decorated = new ReadOnlySeries<int>(values, "r", ReadOnlyCategories(1, 2, 3), ReadOnlyLabels(1, "one"));
        var plain = new ReadOnlySeries<int>(values);
        _ = plain.Categories;
        _ = plain.ValueLabels;

        var copy = decorated.ToSeries();
        var plainCopy = plain.ToSeries();

        Assert.Equal("r", copy.Name);
        Assert.True(copy.IsCategorical);
        Assert.True(copy.Categories.SetEquals(decorated.Categories));
        Assert.True(copy.HasValueLabels);
        Assert.True(copy.ValueLabels.ContainsValue(1));
        Assert.False(plainCopy.IsCategorical);
        Assert.False(plainCopy.HasValueLabels);

        copy[0] = 3;
        plainCopy[0] = 99;
        Assert.Equal(1, values[0]);
    }

    [Fact]
    public void ReadOnly_WithValueLabels_KeepsTheCategories()
    {
        var categories = ReadOnlyCategories(1, 2, 3);
        var labels = ReadOnlyLabels(2, "two");
        var series = new ReadOnlySeries<int>([1, 2, 3], "r", categories);

        var labelled = series.WithValueLabels(labels);

        Assert.Same(categories, labelled.Categories);
        Assert.Same(labels, labelled.ValueLabels);
        Assert.Equal("r", labelled.Name);
        Assert.False(series.HasValueLabels);
    }

    // -------- Interface members --------

    [Fact]
    public void ISeriesOfT_Members()
    {
        var labels = Labels(1, "one");
        var series = new Series<int>([1, 2, 3], "s", valueLabels: labels);
        ISeries<int> typed = series;

        typed[0] = 10;
        typed.AsSpan()[1] = 20;
        typed.Name = "renamed";

        Assert.Equal(10, typed[0]);
        Assert.Equal([10, 20, 3], series.ToArray());
        Assert.Equal("renamed", series.Name);
        Assert.Same(labels, typed.ValueLabels);
        Assert.True(typed.AsSpan().Overlaps(series.AsSpan()));
    }

    [Fact]
    public void IReadOnlySeriesOfT_Members()
    {
        var labels = Labels(1, "one");
        var series = new Series<int>([1, 2, 3], "s", valueLabels: labels);
        IReadOnlySeries<int> typed = series;
        IReadOnlySeries<int> readOnly = new ReadOnlySeries<int>([1, 2, 3], "s", valueLabels: ReadOnlyLabels(1, "one"));

        Assert.Equal(3, typed.Count);
        Assert.Equal(3, readOnly.Count);
        Assert.Equal(2, typed[1]);
        Assert.Equal(2, readOnly[1]);
        Assert.Equal([1, 2, 3], typed.AsReadOnlySpan().ToArray());
        Assert.Same(labels, typed.ValueLabels);
        Assert.Equal("one", readOnly.ValueLabels[1]);

        // IEnumerable<T> and IEnumerable.
        Assert.Equal([1, 2, 3], typed.ToList());
        Assert.Equal([1, 2, 3], readOnly.ToList());
        Assert.Equal([1, 2, 3], ((IEnumerable)typed).Cast<int>());
        Assert.Equal([1, 2, 3], ((IEnumerable)readOnly).Cast<int>());
    }

    [Fact]
    public void IReadOnlySeries_Members()
    {
        var categories = Categories(1, 2, 3);
        var labels = Labels(1, "one");
        IReadOnlySeries mutable = new Series<int>([1, 2, 3], "s", categories, labels);
        IReadOnlySeries readOnly = new ReadOnlySeries<NaFloat<double>>(new NaFloat<double>[2], "r");

        Assert.Equal("s", mutable.Name);
        Assert.Equal(3, mutable.Length);
        Assert.True(mutable.IsCategorical);
        Assert.True(mutable.IsNumeric);
        Assert.Equal(SeriesDataType.Int32, mutable.DataType);
        Assert.False(mutable.IsEmpty);
        Assert.False(mutable.IsNullable);
        Assert.Equal(typeof(int), mutable.ItemType);
        Assert.Equal(2, mutable.GetValue(1).ToInt32());
        Assert.Same(categories, mutable.Categories);
        Assert.Same(labels, mutable.ValueLabels);
        Assert.True(mutable.HasValueLabels);

        Assert.Equal("r", readOnly.Name);
        Assert.Equal(2, readOnly.Length);
        Assert.False(readOnly.IsCategorical);
        Assert.True(readOnly.IsNumeric);
        Assert.Equal(SeriesDataType.NaFloat64, readOnly.DataType);
        Assert.True(readOnly.IsNullable);
        Assert.Equal(typeof(NaFloat<double>), readOnly.ItemType);
        Assert.NotNull(readOnly.Categories);
        Assert.NotNull(readOnly.ValueLabels);
        Assert.False(readOnly.HasValueLabels);

        var values = Assert.IsAssignableFrom<IReadOnlySeries>(new ReadOnlySeries<int>([4, 5]));
        Assert.Equal(5, values.GetValue(1).ToInt32());
    }

    [Fact]
    public void ISeries_NameCanBeSet()
    {
        var series = Assert.IsAssignableFrom<ISeries>(new Series<string>(["a", "b"]));

        series.Name = "letters";

        Assert.Equal("letters", series.Name);
        Assert.Equal("letters", ((IReadOnlySeries)series).Name);
        Assert.False(series.IsNumeric);
        Assert.Equal(SeriesDataType.String, series.DataType);
    }

    [Fact]
    public void Enumeration_VisitsEveryElementInOrder()
    {
        var series = Series.Create([1, 2, 3]);
        var readOnly = series.AsReadOnly();
        List<int> seen = [];
        List<int> seenReadOnly = [];

        foreach (var value in series)
        {
            seen.Add(value);
        }

        foreach (var value in readOnly)
        {
            seenReadOnly.Add(value);
        }

        Assert.Equal([1, 2, 3], seen);
        Assert.Equal([1, 2, 3], seenReadOnly);
    }

    [Fact]
    public void Enumeration_OfASeries_YieldsReferencesToTheElements()
    {
        var series = Series.Create([1, 2, 3]);

        foreach (ref var value in series)
        {
            value *= 10;
        }

        Assert.Equal([10, 20, 30], series.ToArray());
    }

    // -------- Equality --------

    [Fact]
    public void Series_Equals_ComparesNameAndContents()
    {
        var series = Series.Create([1, 2, 3], "s");

        Assert.True(series.Equals(Series.Create([1, 2, 3], "s")));
        Assert.False(series.Equals(Series.Create([1, 2, 3], "other")));
        Assert.False(series.Equals(Series.Create([1, 2, 3])));
        Assert.False(series.Equals(Series.Create([1, 2, 4], "s")));
        Assert.False(series.Equals(Series.Create([1, 2], "s")));
        Assert.False(series.Equals((Series<int>?)null));

        Assert.True(series.Equals(ReadOnlySeries.Create([1, 2, 3], "s")));
        Assert.False(series.Equals(ReadOnlySeries.Create([1, 2, 3], "other")));
        Assert.False(series.Equals(ReadOnlySeries.Create([1, 9, 3], "s")));
        Assert.False(series.Equals((ReadOnlySeries<int>?)null));
    }

    [Fact]
    public void Series_Equals_IgnoresCategoriesAndValueLabels()
    {
        var plain = Series.Create([1, 2, 3], "s");
        var decorated = new Series<int>([1, 2, 3], "s", Categories(1, 2, 3), Labels(1, "one"));

        Assert.True(plain.Equals(decorated));
        Assert.Equal(plain.GetHashCode(), decorated.GetHashCode());
    }

    [Fact]
    public void Series_EqualsObject()
    {
        var series = Series.Create([1, 2, 3], "s");

        Assert.True(series.Equals((object)Series.Create([1, 2, 3], "s")));
        Assert.True(series.Equals((object)ReadOnlySeries.Create([1, 2, 3], "s")));
        Assert.False(series.Equals((object)Series.Create([1, 2, 3], "t")));
        Assert.False(series.Equals((object)Series.Create([1.0, 2.0, 3.0], "s")));
        Assert.False(series.Equals((object)"s"));
        Assert.False(series.Equals((object?)null));
    }

    [Fact]
    public void Series_Equals_ThroughIEquatableOfTheReadOnlyInterface()
    {
        var series = Series.Create([1, 2, 3], "s");
        IEquatable<IReadOnlySeries<int>?> equatable = series;

        Assert.True(equatable.Equals(Series.Create([1, 2, 3], "s")));
        Assert.True(equatable.Equals(ReadOnlySeries.Create([1, 2, 3], "s")));
        Assert.False(equatable.Equals(ReadOnlySeries.Create([1, 2, 3], "t")));
        Assert.False(equatable.Equals(ReadOnlySeries.Create([3, 2, 1], "s")));
        Assert.False(equatable.Equals(null));
    }

    [Fact]
    public void Series_SequenceEqual_ComparesContentsOnly()
    {
        var series = Series.Create([1, 2, 3], "s");

        Assert.True(series.SequenceEqual([1, 2, 3]));
        Assert.False(series.SequenceEqual([1, 2]));
        Assert.False(series.SequenceEqual([1, 2, 4]));
    }

    [Fact]
    public void ReadOnlySeries_Equals_ComparesNameAndContents()
    {
        var series = ReadOnlySeries.Create([1, 2, 3], "s");

        Assert.True(series.Equals(ReadOnlySeries.Create([1, 2, 3], "s")));
        Assert.False(series.Equals(ReadOnlySeries.Create([1, 2, 3], "t")));
        Assert.False(series.Equals(ReadOnlySeries.Create([1, 2, 4], "s")));
        Assert.False(series.Equals((ReadOnlySeries<int>?)null));

        Assert.True(series.Equals((IReadOnlySeries<int>)Series.Create([1, 2, 3], "s")));
        Assert.False(series.Equals((IReadOnlySeries<int>)Series.Create([1, 2, 3], "t")));
        Assert.False(series.Equals((IReadOnlySeries<int>)Series.Create([1, 2], "s")));
        Assert.False(series.Equals((IReadOnlySeries<int>?)null));

        Assert.True(series.Equals(new ReadOnlySpan<int>([1, 2, 3])));
        Assert.False(series.Equals(new ReadOnlySpan<int>([1, 2])));
    }

    [Fact]
    public void ReadOnlySeries_EqualsObject()
    {
        var series = ReadOnlySeries.Create([1, 2, 3], "s");

        Assert.True(series.Equals((object)ReadOnlySeries.Create([1, 2, 3], "s")));
        Assert.True(series.Equals((object)Series.Create([1, 2, 3], "s")));
        Assert.False(series.Equals((object)Series.Create([1, 2, 3], "t")));
        Assert.False(series.Equals((object)ReadOnlySeries.Create([1.0, 2.0, 3.0], "s")));
        Assert.False(series.Equals((object)"s"));
        Assert.False(series.Equals((object?)null));
    }

    [Fact]
    public void ReadOnlySeries_EqualityOperators()
    {
        var series = ReadOnlySeries.Create([1, 2, 3], "s");
        var same = ReadOnlySeries.Create([1, 2, 3], "s");
        var other = ReadOnlySeries.Create([1, 2, 3], "t");
        ReadOnlySeries<int>? none = null;

        Assert.True(series == same);
        Assert.False(series != same);
        Assert.False(series == other);
        Assert.True(series != other);
        Assert.False(series == none);
        Assert.False(none == series);
        Assert.True(series != none);
    }

    [Fact]
    public void GetHashCode_FollowsEquality()
    {
        var series = Series.Create([1, 2, 3], "s");
        var readOnly = ReadOnlySeries.Create([1, 2, 3], "s");

        Assert.Equal(series.GetHashCode(), Series.Create([1, 2, 3], "s").GetHashCode());
        Assert.Equal(readOnly.GetHashCode(), ReadOnlySeries.Create([1, 2, 3], "s").GetHashCode());

        // A series equals a read-only series with the same name and contents, so their hash codes match.
        Assert.True(series.Equals(readOnly));
        Assert.Equal(series.GetHashCode(), readOnly.GetHashCode());

        // The hash leaves out the name and elements, which can change, so these unequal series of
        // the same type and length share one. SeriesHashTests covers why.
        Assert.False(series.Equals(Series.Create([1, 2, 3], "t")));
        Assert.Equal(series.GetHashCode(), Series.Create([1, 2, 3], "t").GetHashCode());
        Assert.Equal(series.GetHashCode(), Series.Create([1, 2, 4], "s").GetHashCode());
        Assert.Equal(readOnly.GetHashCode(), ReadOnlySeries.Create([3, 2, 1], "s").GetHashCode());
    }

    // -------- The non-generic bases --------

    private sealed class BareSeries : Series
    {
        private readonly IReadOnlyCategorySet _categories = new ReadOnlyCategorySet<int>();
        private readonly IReadOnlyValueLabelCollection _labels = new ReadOnlyValueLabelCollection<int>([]);

        public BareSeries(SeriesDataType dataType, Type itemType, int length, string? name)
            : base(dataType, itemType, length, name)
        {
        }

        public IReadOnlyCategorySet CategoriesHook => _categories;

        public IReadOnlyValueLabelCollection LabelsHook => _labels;

        public ReadOnlySeries ReadOnlyHook { get; } = new ReadOnlySeries<int>([1]);

        public override bool HasValueLabels => false;

        public override SeriesValue GetValue(int index)
        {
            return SeriesValue.FromInt32(index);
        }

        protected override ReadOnlySeries CreateReadOnly()
        {
            return ReadOnlyHook;
        }

        protected override IReadOnlyCategorySet GetReadOnlyCategorySet()
        {
            return _categories;
        }

        protected override IReadOnlyValueLabelCollection GetReadOnlyValueLabelCollection()
        {
            return _labels;
        }
    }

    private sealed class BareReadOnlySeries : ReadOnlySeries
    {
        private readonly IReadOnlyCategorySet _categories = new ReadOnlyCategorySet<int>();
        private readonly IReadOnlyValueLabelCollection _labels = new ReadOnlyValueLabelCollection<int>([]);

        public BareReadOnlySeries(SeriesDataType dataType, Type itemType, int length, string? name)
            : base(dataType, itemType, length, name)
        {
        }

        public IReadOnlyCategorySet CategoriesHook => _categories;

        public IReadOnlyValueLabelCollection LabelsHook => _labels;

        public override bool HasValueLabels => false;

        public override SeriesValue GetValue(int index)
        {
            return SeriesValue.FromInt32(index);
        }

        protected override IReadOnlyCategorySet GetReadOnlyCategorySet()
        {
            return _categories;
        }

        protected override IReadOnlyValueLabelCollection GetReadOnlyValueLabelCollection()
        {
            return _labels;
        }
    }

    private sealed class HookSeries : Series<int>
    {
        public HookSeries(int[] values, CategorySet<int> categories, ValueLabelCollection<int> labels)
            : base(values, "hook", categories, labels)
        {
        }

        public IReadOnlyCategorySet CategoriesHook => GetReadOnlyCategorySet();

        public IReadOnlyValueLabelCollection LabelsHook => GetReadOnlyValueLabelCollection();

        public ReadOnlySeries ReadOnlyHook => CreateReadOnly();
    }

    private sealed class HookReadOnlySeries : ReadOnlySeries<int>
    {
        public HookReadOnlySeries(int[] values, ReadOnlyCategorySet<int> categories, ReadOnlyValueLabelCollection<int> labels)
            : base(values, "hook", categories, labels)
        {
        }

        public IReadOnlyCategorySet CategoriesHook => GetReadOnlyCategorySet();

        public IReadOnlyValueLabelCollection LabelsHook => GetReadOnlyValueLabelCollection();
    }

    [Fact]
    public void SeriesBase_ServesTheInterfacesFromTheDerivedTypesHooks()
    {
        var series = new BareSeries(SeriesDataType.NaInt32, typeof(NaInt<int>), 4, "bare");

        Assert.Equal("bare", series.Name);
        Assert.Equal(4, series.Length);
        Assert.False(series.IsEmpty);
        Assert.Equal(SeriesDataType.NaInt32, series.DataType);
        Assert.Equal(typeof(NaInt<int>), series.ItemType);
        Assert.True(series.IsNumeric);
        Assert.True(series.IsNullable);
        Assert.False(series.IsCategorical);

        Assert.Same(series.CategoriesHook, ((IReadOnlySeries)series).Categories);
        Assert.Same(series.LabelsHook, ((IReadOnlySeries)series).ValueLabels);
        Assert.Same(series.ReadOnlyHook, series.AsReadOnly());
        Assert.Same(series.ReadOnlyHook, ((ISeries)series).AsReadOnly());
        Assert.Equal(3, ((IReadOnlySeries)series).GetValue(3).ToInt32());

        series.Name = null;
        Assert.Null(((IReadOnlySeries)series).Name);
    }

    [Fact]
    public void ReadOnlySeriesBase_ServesTheInterfaceFromTheDerivedTypesHooks()
    {
        var series = new BareReadOnlySeries(SeriesDataType.String, typeof(string), 0, "bare");

        Assert.Equal("bare", series.Name);
        Assert.True(series.IsEmpty);
        Assert.Equal(SeriesDataType.String, series.DataType);
        Assert.Equal(typeof(string), series.ItemType);
        Assert.False(series.IsNumeric);
        Assert.False(series.IsNullable);
        Assert.False(series.IsCategorical);

        Assert.Same(series.CategoriesHook, ((IReadOnlySeries)series).Categories);
        Assert.Same(series.LabelsHook, ((IReadOnlySeries)series).ValueLabels);
    }

    [Fact]
    public void SeriesBases_ValidateTheirArguments()
    {
        _ = Assert.Throws<ArgumentNullException>(() => new BareSeries(SeriesDataType.Int32, null!, 1, null));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new BareSeries(SeriesDataType.Int32, typeof(int), -1, null));
        _ = Assert.Throws<ArgumentNullException>(() => new BareReadOnlySeries(SeriesDataType.Int32, null!, 1, null));
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => new BareReadOnlySeries(SeriesDataType.Int32, typeof(int), -1, null));
    }

    [Fact]
    public void TypedSeries_HooksReturnTheTypedCollections()
    {
        var categories = Categories(1, 2);
        var labels = Labels(1, "one");
        var series = new HookSeries([1, 2], categories, labels);

        Assert.Same(categories, series.CategoriesHook);
        Assert.Same(labels, series.LabelsHook);
        Assert.Equal([1, 2], Assert.IsType<ReadOnlySeries<int>>(series.ReadOnlyHook).AsReadOnlySpan().ToArray());

        var readOnlyCategories = ReadOnlyCategories(1, 2);
        var readOnlyLabels = ReadOnlyLabels(1, "one");
        var readOnly = new HookReadOnlySeries([1, 2], readOnlyCategories, readOnlyLabels);

        Assert.Same(readOnlyCategories, readOnly.CategoriesHook);
        Assert.Same(readOnlyLabels, readOnly.LabelsHook);
    }
}
