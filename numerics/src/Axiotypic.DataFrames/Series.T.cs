// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// A serializable sequence of values of known length of type <typeparamref name="T"/>,
/// optionally named, labeled or categorized for use with a <see cref="DataFrame"/>.
/// </summary>
/// <typeparam name="T">
/// One of the element types that <see cref="SeriesDataType"/> tags. The constraint cannot list
/// them, so it admits types such as <see cref="nint"/> and <see cref="Guid"/> that a series
/// cannot hold; creating one throws <see cref="ArgumentException"/>. Generic code checks
/// <see cref="IsSupported"/> first.
/// </typeparam>
/// <remarks>
/// <para>
/// <b>Storage.</b> <c>Series.Wrap</c>, constructors, <c>Series.Create</c> and implicit conversions share an
/// array or <see cref="Memory{T}"/> with the caller. <c>Series.Copy</c> copies the elements, categories and value
/// labels. A series made from a span, tensor, collection expression, length, scalar or JSON has an array of its own.
/// <see cref="AsReadOnly"/>, <see cref="Slice(int, int)"/>, <see cref="SliceWithCopiedMetadata"/> and the
/// <c>With</c> methods share storage. <see cref="CopySlice"/>, <see cref="ToArray"/> and
/// <see cref="ReadOnlySeries{T}.ToSeries"/> copy the elements.
/// </para>
/// <para>
/// <b>Who may write.</b> Anyone holding the series may write through the indexer,
/// <see cref="AsSpan"/>, <see cref="AsMemory()"/> or the elements of a <c>foreach (ref var x in series)</c>.
/// The caller that supplied an array or memory may keep writing to it. Every series and read-only view over
/// the same storage sees each write. Only the indexer checks a value against <see cref="Categories"/>. To keep
/// values that no one else can change, copy them in, for example with
/// <c>Series.Copy</c>.
/// </para>
/// </remarks>
[CollectionBuilder(typeof(Series), nameof(Create))]
[JsonConverter(typeof(SeriesJsonConverter))]
public class Series<T>
    : Series,
      ISeries<T>,
      IEquatable<Series<T>>,
      IEquatable<ReadOnlySeries<T>>
    where T : IEquatable<T>
{
    private readonly Memory<T> _memory;
    private CategorySet<T>? _categories;
    private ValueLabelCollection<T>? _valueLabels;

    /// <summary>
    /// Gets whether a series can hold <typeparamref name="T"/>: whether it is one of the element
    /// types that <see cref="SeriesDataType"/> tags.
    /// </summary>
    public static bool IsSupported => SeriesElementType<T>.IsSupported;

    /// <summary>Creates a new series of the given <paramref name="length"/> backed by a new array.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    public Series(int length) : this(NewArray<T>(length))
    {
    }

    /// <summary>
    /// Creates a series over <paramref name="array"/>, with optional name, category set and
    /// value-label collection. The series shares the array: it does not copy it, and a later write
    /// to the array shows through the series.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="array"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    /// <exception cref="NumericsArgumentException">An element of <paramref name="array"/> is neither in
    /// <paramref name="categories"/> nor missing.</exception>
    public Series(
        T[] array,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        : this(AsMemory(array), name, categories, valueLabels)
    {
    }

    /// <summary>
    /// Creates a series over <paramref name="memory"/>, with optional name, category set and
    /// value-label collection. The series shares the memory: it does not copy it.
    /// </summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    /// <exception cref="NumericsArgumentException">An element of <paramref name="memory"/> is neither in
    /// <paramref name="categories"/> nor missing.</exception>
    public Series(
        Memory<T> memory,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        : this(memory, name, categories, valueLabels, skipCategoryValidation: false)
    {
    }

    // Shared slices skip revalidation. Other views and copies validate inherited categories
    // only when the source is categorical. A newly supplied set is always checked, even if empty.
    internal Series(
        Memory<T> memory,
        string? name,
        CategorySet<T>? categories,
        ValueLabelCollection<T>? valueLabels,
        bool skipCategoryValidation)
        : base(GetDataType<T>(), typeof(T), memory.Length, name)
    {
        _memory = memory;
        _categories = categories;
        _valueLabels = valueLabels;

        if (!skipCategoryValidation && categories is not null)
        {
            CategoryValidation.ThrowIfNotCategory<T>(memory.Span, categories);
        }
    }

    /// <summary>
    /// Gets or sets the element at <paramref name="index"/>. When the series is
    /// categorical (<see cref="SeriesBase.IsCategorical"/>), the assigned value must
    /// be a member of <see cref="Categories"/> or a missing value; otherwise the assignment throws.
    /// </summary>
    /// <exception cref="IndexOutOfRangeException"><paramref name="index"/> is outside <c>[0, Length)</c>.</exception>
    /// <exception cref="NumericsArgumentException">The series is categorical and the value is neither in the
    /// category set nor missing.</exception>
    public T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _memory.Span[index];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            if (IsCategorical)
            {
                CategoryValidation.ThrowIfNotCategory(value, _categories);
            }

            _memory.Span[index] = value;
        }
    }

#pragma warning disable CA1033 // Interface methods should be callable by child types
    int IReadOnlyCollection<T>.Count => Length;
#pragma warning restore CA1033 // Interface methods should be callable by child types

    /// <inheritdoc />
    [MemberNotNullWhen(true, nameof(_categories))]
    public override bool IsCategorical => _categories is not null && !_categories.IsEmpty;

    // Leave a lazily created empty set behind, but retain rules for future additions.
    internal CategorySet<T>? CategoriesToCarry =>
        IsCategorical || _categories is { IsOrdered: true } or { Comparers.PreserveWhenEmpty: true }
            ? _categories : null;

    /// <summary>
    /// The set of allowed values for this series.
    /// </summary>
    /// <remarks>
    /// The series checks an element when it is created and when the indexer sets it. It does not check again if this set
    /// changes later, so it can then hold a value that is not in the set. See <see cref="CategorySet{T}"/>.
    /// </remarks>
    public CategorySet<T> Categories => _categories ??= [];

    /// <summary>
    /// The collection of human-readable labels for values in this series.
    /// </summary>
    /// <remarks>
    /// Like <see cref="Categories"/>, the collection is retained by reference and
    /// external mutation is visible; see <see cref="Categories"/> for guidance.
    /// </remarks>
    public ValueLabelCollection<T> ValueLabels => _valueLabels ??= [];

    /// <inheritdoc />
    public override bool HasValueLabels => _valueLabels is not null && _valueLabels.Count > 0;

    IValueLabelCollection<T> ISeries<T>.ValueLabels => ValueLabels;

    IReadOnlyValueLabelCollection<T> IReadOnlySeries<T>.ValueLabels => ValueLabels;

    IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => ValueLabels;

    /// <inheritdoc />
    protected override IReadOnlyCategorySet GetReadOnlyCategorySet()
    {
        return Categories;
    }

    /// <inheritdoc />
    protected override IReadOnlyValueLabelCollection GetReadOnlyValueLabelCollection()
    {
        return ValueLabels;
    }

    /// <inheritdoc />
    public override SeriesValue GetValue(int index)
    {
        return SeriesValue.FromValue(this[index]);
    }

    /// <summary>
    /// Gets a span over the elements of the series.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Span<T> AsSpan()
    {
        return _memory.Span;
    }

    /// <summary>
    /// Gets the memory that holds the elements of the series. A write through it bypasses the
    /// category check that the indexer makes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Memory<T> AsMemory()
    {
        return _memory;
    }

    private static Memory<T> AsMemory(T[] array)
    {
        ArgumentNullException.ThrowIfNull(array);
        return array.AsMemory();
    }

    /// <summary>
    /// Gets a read-only span over the elements of the series.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySpan<T> AsReadOnlySpan()
    {
        return _memory.Span;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj switch
        {
            Series<T> series => Equals(series),
            ReadOnlySeries<T> ros => Equals(ros),
            _ => false,
        };
    }

    /// <summary>
    /// Returns a hash code from the element type and length, which never change.
    /// </summary>
    /// <remarks>
    /// Equality compares the name and the elements, and both can change after the series is
    /// created, so neither is in the hash. A series in a hash set or used as a dictionary key is
    /// still found after a write. Equal series have equal hash codes, and a read-only series hashes
    /// in the same way. Unequal series of the same type and length share a hash code.
    /// </remarks>
    public override int GetHashCode()
    {
        return SeriesHash(DataType, Length);
    }

    /// <summary>
    /// Returns a read-only view of this series. The returned view shares the
    /// underlying storage and category set. The value-label collection is copied. A categorical
    /// series checks every element again.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The series is categorical and holds an element that is not in its category set.</exception>
    public new ReadOnlySeries<T> AsReadOnly()
    {
        return CreateView(skipCategoryValidation: !IsCategorical);
    }

    /// <inheritdoc />
    internal override ReadOnlySeries AsReadOnlyUnchecked()
    {
        return CreateView(skipCategoryValidation: true);
    }

    private ReadOnlySeries<T> CreateView(bool skipCategoryValidation)
    {
        return new ReadOnlySeries<T>(
            _memory,
            Name,
            CategoriesToCarry?.AsReadOnly(),
            HasValueLabels ? _valueLabels?.AsReadOnly() : null,
            skipCategoryValidation);
    }

    /// <summary>
    /// Returns a new <see cref="Series{T}"/> that wraps the same underlying storage as
    /// this instance but with <see cref="ISeries.Name"/> overridden. Categories and
    /// value labels (if any) are carried through by reference. A categorical series checks every
    /// element again.
    /// </summary>
    /// <param name="name">The name to assign to the new series. Pass <see langword="null"/> to clear.</param>
    /// <exception cref="NumericsArgumentException">The series is categorical and holds an element that is not in its category set.</exception>
    public Series<T> WithName(string? name)
    {
        return new Series<T>(
            _memory, name, CategoriesToCarry, _valueLabels, skipCategoryValidation: !IsCategorical);
    }

    /// <summary>
    /// Returns a new <see cref="Series{T}"/> that wraps the same underlying storage as
    /// this instance but with <see cref="Categories"/> overridden. Name and value labels
    /// (if any) are carried through.
    /// </summary>
    /// <param name="categories">The category set to attach. Pass <see langword="null"/> to
    /// remove categorical constraints.</param>
    /// <remarks>
    /// The returned series keeps a reference to <paramref name="categories"/>. It checks every element against the set
    /// once, and does not check again if the set changes later.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public Series<T> WithCategories(CategorySet<T>? categories)
    {
        return new Series<T>(_memory, Name, categories, _valueLabels);
    }

    /// <summary>
    /// Returns a new <see cref="Series{T}"/> that wraps the same underlying storage as
    /// this instance but with <see cref="ValueLabels"/> overridden. Name and categories
    /// (if any) are carried through. A categorical series checks every element again.
    /// </summary>
    /// <param name="valueLabels">The value-label collection to attach. Pass
    /// <see langword="null"/> to clear.</param>
    /// <remarks>
    /// The supplied <paramref name="valueLabels"/> is retained by reference by the
    /// returned series; external mutation of the collection is visible to the returned
    /// series and to any other series that shares the same collection instance.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The series is categorical and holds an element that is not in its category set.</exception>
    public Series<T> WithValueLabels(ValueLabelCollection<T>? valueLabels)
    {
        return new Series<T>(
            _memory, Name, CategoriesToCarry, valueLabels, skipCategoryValidation: !IsCategorical);
    }

    IReadOnlySeries<T> ISeries<T>.AsReadOnly()
    {
        return AsReadOnly();
    }

    /// <inheritdoc />
    protected override ReadOnlySeries CreateReadOnly()
    {
        return AsReadOnly();
    }

    /// <summary>Returns <see langword="true"/> when the names and elements of the two series match.</summary>
    public bool Equals(Series<T>? other)
    {
        return other is not null && Name == other.Name && AsSpan().SequenceEqual(other.AsSpan());
    }

    /// <summary>Returns <see langword="true"/> when the names and elements of the two series match.</summary>
    public bool Equals(ReadOnlySeries<T>? other)
    {
        return other is not null && Name == other.Name && AsSpan().SequenceEqual(other.AsReadOnlySpan());
    }

    bool IEquatable<IReadOnlySeries<T>?>.Equals(IReadOnlySeries<T>? other)
    {
        return other is not null && Name == other.Name && AsSpan().SequenceEqual(other.AsReadOnlySpan());
    }

    /// <summary>Returns <see langword="true"/> when this series' elements match the contents of <paramref name="other"/>.</summary>
    public bool SequenceEqual(ReadOnlySpan<T> other)
    {
        return AsSpan().SequenceEqual(other);
    }

    /// <summary>
    /// Returns a struct enumerator over the elements. <c>foreach</c> uses this method, so a loop allocates no enumerator.
    /// It gives each element by reference, so that <c>foreach (ref var x in series)</c>
    /// can write to the series, without a check against <see cref="Categories"/>.
    /// </summary>
    public MemoryEnumerator<T> GetEnumerator()
    {
        return _memory.GetEnumerator();
    }

    IEnumerator<T> IEnumerable<T>.GetEnumerator()
    {
        return MemoryMarshal.ToEnumerable((ReadOnlyMemory<T>)_memory).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable<T>)this).GetEnumerator();
    }

    /// <summary>
    /// Returns a slice of this series starting at <paramref name="start"/>. The returned
    /// slice preserves the source's <see cref="ISeries.Name"/>, <see cref="Categories"/>
    /// and <see cref="ValueLabels"/>. The category set and value
    /// labels that the source has now are <b>shared by reference</b>; any that it gains later are
    /// not. Call <see cref="SliceWithCopiedMetadata"/> to isolate them, or <see cref="CopySlice"/> to copy everything.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Series<T> Slice(int start)
    {
        return new Series<T>(_memory[start..], Name, _categories, _valueLabels, skipCategoryValidation: true);
    }

    /// <summary>
    /// Returns a slice of this series. The returned slice preserves the source's
    /// <see cref="ISeries.Name"/>, <see cref="Categories"/> and
    /// <see cref="ValueLabels"/>. The category set and value
    /// labels that the source has now are <b>shared by reference</b>; any that it gains later are
    /// not. Call <see cref="SliceWithCopiedMetadata"/> to isolate them, or <see cref="CopySlice"/> to copy everything.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Series<T> Slice(int start, int length)
    {
        return new Series<T>(
            _memory.Slice(start, length), Name, _categories, _valueLabels, skipCategoryValidation: true);
    }

    /// <summary>
    /// Returns a slice that shares element storage even when metadata is copied.
    /// </summary>
    /// <param name="start">Start index of the slice.</param>
    /// <param name="length">Length of the slice.</param>
    /// <param name="copy">
    /// When <see langword="false"/> (the default behavior of
    /// <see cref="Slice(int, int)"/>), the returned slice shares its
    /// <see cref="Categories"/> and <see cref="ValueLabels"/> references with the
    /// source. When <see langword="true"/>, the slice receives deep copies so that
    /// subsequent mutation of the source's metadata does not affect the slice (and
    /// vice versa).
    /// </param>
    /// <exception cref="NumericsArgumentException"><paramref name="copy"/> is <see langword="true"/>, and the series is
    /// categorical and holds an element that is not in its category set.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Series<T> Slice(int start, int length, bool copy)
    {
        return copy ? SliceWithCopiedMetadata(start, length) : Slice(start, length);
    }

    /// <summary>Returns a slice with its own elements, categories and value labels, keeping the series name.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The requested range is outside the series.</exception>
    /// <exception cref="NumericsArgumentException">A categorical slice contains a value outside its categories.</exception>
    public Series<T> CopySlice(int start, int length)
    {
        return WithCopiedMetadata(_memory.Slice(start, length).ToArray());
    }

    /// <summary>
    /// Returns a slice that shares the elements and copies the categories and value labels, keeping the series name.
    /// Equivalent to <c>Slice(start, length, copy: true)</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The requested range is outside the series.</exception>
    /// <exception cref="NumericsArgumentException">A categorical slice contains a value outside its categories.</exception>
    public Series<T> SliceWithCopiedMetadata(int start, int length)
    {
        return WithCopiedMetadata(_memory.Slice(start, length));
    }

    private Series<T> WithCopiedMetadata(Memory<T> values)
    {
        // Copy gives the set its own storage and keeps its order. Passing a CategorySet<T>
        // to the constructor would select the ISet<T> overload, which shares the storage.
        return new Series<T>(
            values,
            Name,
            CategoriesToCarry?.Copy(),
            _valueLabels is null ? null : new(_valueLabels),
            skipCategoryValidation: !IsCategorical);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    IReadOnlySeries<T> IReadOnlySeries<T>.Slice(int start, int length)
    {
        return Slice(start, length);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    ISeries<T> ISeries<T>.Slice(int start, int length)
    {
        return Slice(start, length);
    }

    /// <summary>
    /// Copies the contents of the series to a new array.
    /// </summary>
    public T[] ToArray()
    {
#pragma warning disable IDE0305 // Simplify collection initialization
        return _memory.ToArray();
#pragma warning restore IDE0305 // Simplify collection initialization
    }

    /// <summary>Wraps a <see cref="Memory{T}"/> as an unnamed series, without copying it.</summary>
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates",
        Justification = "By design")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator Series<T>(Memory<T> memory)
    {
        return Create(memory);
    }

    /// <summary>Wraps an array as an unnamed series, without copying it.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="array"/> is <see langword="null"/>.</exception>
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates",
        Justification = "By design")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator Series<T>(T[] array)
    {
        return Create(array);
    }

    /// <summary>Returns the underlying <see cref="Memory{T}"/>, or <c>default</c> when <paramref name="series"/> is <see langword="null"/>.</summary>
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates",
        Justification = "By design")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator Memory<T>(Series<T>? series)
    {
        return series is not null ? series._memory : default;
    }

    /// <summary>Returns a read-only view via <see cref="AsReadOnly"/>, or the shared empty series when <paramref name="series"/> is <see langword="null"/>.</summary>
    /// <exception cref="NumericsArgumentException">The series is categorical and holds an element that is not in its category set.</exception>
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates",
        Justification = "By design")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static implicit operator ReadOnlySeries<T>(Series<T> series)
    {
        return series is not null ? series.AsReadOnly() : [];
    }
}
