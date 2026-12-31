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
/// A serializable, contiguous, fixed-length sequence of read-only values of data type
/// <typeparamref name="T"/>. Optionally named, labeled or categorized for use with
/// a <see cref="IReadOnlyDataFrame"/>.
/// </summary>
/// <typeparam name="T">
/// One of the element types that <see cref="SeriesDataType"/> tags. The constraint cannot list
/// them, so it admits types such as <see cref="nint"/> and <see cref="Guid"/> that a series
/// cannot hold; creating one throws <see cref="ArgumentException"/>. Generic code checks
/// <see cref="IsSupported"/> first.
/// </typeparam>
/// <remarks>
/// <para>
/// <b>Storage.</b> A read-only series never writes to its storage. A series made from an array,
/// a <see cref="ReadOnlyMemory{T}"/> or <see cref="Series{T}.AsReadOnly"/> shares that storage.
/// Writes through the original array, memory or series show through the view.
/// </para>
/// <para>
/// A series made from a span, a tensor, a collection expression or a scalar, or read from JSON, has its own array.
/// Changes to the input do not affect it. <see cref="ToSeries"/> copies the values into a new, writable series.
/// </para>
/// </remarks>
[CollectionBuilder(typeof(ReadOnlySeries), nameof(Create))]
[JsonConverter(typeof(ReadOnlySeriesJsonConverter))]
public class ReadOnlySeries<T> : ReadOnlySeries, IReadOnlySeries<T>
    where T : IEquatable<T>
{
    /// <summary>
    /// Gets whether a series can hold <typeparamref name="T"/>: whether it is one of the element
    /// types that <see cref="SeriesDataType"/> tags.
    /// </summary>
    public static bool IsSupported => SeriesElementType<T>.IsSupported;

    internal override bool IsBuiltIn => GetType() == typeof(ReadOnlySeries<T>);

    /// <summary>The shared empty series.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    public static ReadOnlySeries<T> Empty => s_empty ?? CreateEmpty();

    // Created on first use, so that an unsupported element type fails with the constructor's
    // ArgumentException and not with a TypeInitializationException.
    private static ReadOnlySeries<T>? s_empty;

    // Threads that race here each make a series, and all of them return the one that was stored first.
    private static ReadOnlySeries<T> CreateEmpty()
    {
        var created = new ReadOnlySeries<T>(ReadOnlyMemory<T>.Empty);
        return Interlocked.CompareExchange(ref s_empty, created, null) ?? created;
    }

    private readonly ReadOnlyMemory<T> _memory;
    private ReadOnlyCategorySet<T>? _categories;
    private ReadOnlyValueLabelCollection<T>? _valueLabels;

    /// <summary>
    /// Creates a read-only series over <paramref name="array"/>, with optional name, category set
    /// and value-label collection. The series shares the array: it does not copy it, and a later
    /// write to the array shows through the series.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="array"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    /// <exception cref="NumericsArgumentException">An element of <paramref name="array"/> is neither in
    /// <paramref name="categories"/> nor missing.</exception>
    public ReadOnlySeries(
        T[] array,
        string? name = null,
        ReadOnlyCategorySet<T>? categories = null,
        ReadOnlyValueLabelCollection<T>? valueLabels = null)
        : this(AsReadOnlyMemory(array), name, categories, valueLabels)
    {
    }

    /// <summary>
    /// Creates a read-only series over <paramref name="memory"/>, with optional name, category set
    /// and value-label collection. The series shares the memory: it does not copy it.
    /// </summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    /// <exception cref="NumericsArgumentException">An element of <paramref name="memory"/> is neither in
    /// <paramref name="categories"/> nor missing.</exception>
    public ReadOnlySeries(
        ReadOnlyMemory<T> memory,
        string? name = null,
        ReadOnlyCategorySet<T>? categories = null,
        ReadOnlyValueLabelCollection<T>? valueLabels = null)
        : this(memory, name, categories, valueLabels, skipCategoryValidation: false)
    {
    }

    // Shared slices skip revalidation. Other views and copies validate inherited categories
    // only when the source is categorical. A newly supplied set is always checked, even if empty.
    internal ReadOnlySeries(
        ReadOnlyMemory<T> memory,
        string? name,
        ReadOnlyCategorySet<T>? categories,
        ReadOnlyValueLabelCollection<T>? valueLabels,
        bool skipCategoryValidation)
        : base(Series.GetDataType<T>(), typeof(T), memory.Length, name)
    {
        _memory = memory;
        _categories = categories;
        _valueLabels = valueLabels;

        if (!skipCategoryValidation && categories is not null)
        {
            CategoryValidation.ThrowIfNotCategory(memory.Span, categories);
        }
    }

    /// <summary>Gets the element at <paramref name="index"/>.</summary>
    /// <exception cref="IndexOutOfRangeException"><paramref name="index"/> is outside <c>[0, Length)</c>.</exception>
    public T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _memory.Span[index];
    }

#pragma warning disable CA1033 // Interface methods should be callable by child types
    int IReadOnlyCollection<T>.Count => Length;
#pragma warning restore CA1033 // Interface methods should be callable by child types

    /// <summary>Gets the memory that holds the elements of the series.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlyMemory<T> AsReadOnlyMemory()
    {
        return _memory;
    }

    private static ReadOnlyMemory<T> AsReadOnlyMemory(T[] array)
    {
        ArgumentNullException.ThrowIfNull(array);
        return array.AsMemory();
    }

    /// <inheritdoc />
    [MemberNotNullWhen(true, nameof(_categories))]
    public override bool IsCategorical => _categories is not null && !_categories.IsEmpty;

    // Leave a lazily created empty set behind, but retain rules for future additions.
    private ReadOnlyCategorySet<T>? CategoriesToCarry =>
        IsCategorical || _categories is { IsOrdered: true } or { Comparers.PreserveWhenEmpty: true }
            ? _categories : null;

    /// <summary>Gets the (lazily-initialized) read-only set of allowed values for this series.</summary>
    public ReadOnlyCategorySet<T> Categories => _categories ??= [];

    /// <summary>Gets the (lazily-initialized) read-only collection of value labels for this series.</summary>
    public ReadOnlyValueLabelCollection<T> ValueLabels => _valueLabels ??= [];

    /// <inheritdoc />
    public override bool HasValueLabels => _valueLabels is not null && _valueLabels.Count > 0;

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

    /// <summary>Returns a read-only span over the series' elements.</summary>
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
            ReadOnlySeries<T> ros => Equals(ros),
            Series<T> series => Equals(series),
            _ => false,
        };
    }

    /// <summary>
    /// Returns a hash code from the element type and length, which never change.
    /// </summary>
    /// <remarks>
    /// Equality compares the name and the elements. The elements can change through the storage
    /// this view shares, so they are not in the hash, and neither is the name, so that a read-only
    /// series and an equal <see cref="Series{T}"/> hash alike. A read-only series in a hash set or
    /// used as a dictionary key is still found after its storage changes. Unequal series of the same
    /// type and length share a hash code.
    /// </remarks>
    public override int GetHashCode()
    {
        return Series.SeriesHash(DataType, Length);
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="other"/>'s name and elements match this series.</summary>
    public bool Equals(ReadOnlySeries<T>? other)
    {
        return other is not null && Name == other.Name && Equals(other.AsReadOnlySpan());
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="other"/>'s name and elements match this series.</summary>
    public bool Equals(Series<T>? other)
    {
        // Without this overload the compiler would convert the argument to a read-only series, which makes null an
        // empty series and checks every category again.
        return other is not null && Name == other.Name && Equals(other.AsReadOnlySpan());
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="other"/>'s name and elements match this series.</summary>
    public bool Equals(IReadOnlySeries<T>? other)
    {
        return other is not null && Name == other.Name && Equals(other.AsReadOnlySpan());
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="other"/> matches this series' elements.</summary>
    public bool Equals(ReadOnlySpan<T> other)
    {
        return AsReadOnlySpan().SequenceEqual(other);
    }

    /// <summary>
    /// Returns a struct enumerator over the elements. <c>foreach</c> uses this method, so a loop allocates no enumerator.
    /// </summary>
    public ReadOnlyMemoryEnumerator<T> GetEnumerator()
    {
        return _memory.GetEnumerator();
    }

    IEnumerator<T> IEnumerable<T>.GetEnumerator()
    {
        return MemoryMarshal.ToEnumerable(_memory).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return ((IEnumerable<T>)this).GetEnumerator();
    }

    /// <summary>
    /// Returns a new <see cref="ReadOnlySeries{T}"/> that wraps the same underlying
    /// storage as this instance but with <see cref="IReadOnlySeries.Name"/> overridden.
    /// Categories and value labels (if any) are carried through by reference. A categorical
    /// series checks every element again.
    /// </summary>
    /// <param name="name">The name to assign to the new series. Pass <see langword="null"/> to clear.</param>
    /// <exception cref="NumericsArgumentException">The series is categorical and holds an element that is not in its category set.</exception>
    public ReadOnlySeries<T> WithName(string? name) => WithValuesAndName(_memory, name);

    internal ReadOnlySeries<T> WithValuesAndName(ReadOnlyMemory<T> values, string? name) =>
        new(values, name, CategoriesToCarry, _valueLabels, skipCategoryValidation: !IsCategorical);

    /// <summary>
    /// Returns a new <see cref="ReadOnlySeries{T}"/> that wraps the same underlying
    /// storage as this instance but with <see cref="Categories"/> overridden. Name and
    /// value labels (if any) are carried through.
    /// </summary>
    /// <param name="categories">The read-only category set to attach. Pass
    /// <see langword="null"/> to remove categorical constraints.</param>
    /// <remarks>
    /// The returned series keeps a reference to <paramref name="categories"/>. It checks every element against the set
    /// once, and does not check again if the set changes later.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public ReadOnlySeries<T> WithCategories(ReadOnlyCategorySet<T>? categories)
    {
        return new ReadOnlySeries<T>(_memory, Name, categories, _valueLabels);
    }

    /// <summary>
    /// Returns a new <see cref="ReadOnlySeries{T}"/> that wraps the same underlying
    /// storage as this instance but with <see cref="ValueLabels"/> overridden. Name and
    /// categories (if any) are carried through. A categorical series checks every element again.
    /// </summary>
    /// <param name="valueLabels">The read-only value-label collection to attach. Pass
    /// <see langword="null"/> to clear.</param>
    /// <remarks>The returned series shares <paramref name="valueLabels"/>, which cannot change.</remarks>
    /// <exception cref="NumericsArgumentException">The series is categorical and holds an element that is not in its category set.</exception>
    public ReadOnlySeries<T> WithValueLabels(ReadOnlyValueLabelCollection<T>? valueLabels)
    {
        return new ReadOnlySeries<T>(
            _memory, Name, CategoriesToCarry, valueLabels, skipCategoryValidation: !IsCategorical);
    }

    /// <summary>
    /// Returns a slice of this series starting at <paramref name="start"/>. The returned
    /// slice preserves the source's <see cref="IReadOnlySeries.Name"/>,
    /// <see cref="Categories"/> and <see cref="ValueLabels"/>. The category set and value
    /// labels that the source has now are <b>shared by reference</b>; any that it gains later are
    /// not. Call <see cref="SliceWithCopiedMetadata"/> to isolate them, or <see cref="CopySlice"/> to copy everything.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySeries<T> Slice(int start)
    {
        return new ReadOnlySeries<T>(
            _memory[start..], Name, _categories, _valueLabels, skipCategoryValidation: true);
    }

    /// <summary>
    /// Returns a slice of this series. The returned slice preserves the source's
    /// <see cref="IReadOnlySeries.Name"/>, <see cref="Categories"/> and
    /// <see cref="ValueLabels"/>. The category set and value
    /// labels that the source has now are <b>shared by reference</b>; any that it gains later are
    /// not. Call <see cref="SliceWithCopiedMetadata"/> to isolate them, or <see cref="CopySlice"/> to copy everything.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySeries<T> Slice(int start, int length)
    {
        return new ReadOnlySeries<T>(
            _memory.Slice(start, length), Name, _categories, _valueLabels, skipCategoryValidation: true);
    }

    /// <summary>
    /// Returns a slice that shares element storage even when metadata is copied.
    /// </summary>
    /// <param name="start">Start index of the slice.</param>
    /// <param name="length">Length of the slice.</param>
    /// <param name="copy">
    /// When <see langword="false"/>, the returned slice shares its
    /// <see cref="Categories"/> and <see cref="ValueLabels"/> references with the
    /// source (matching <see cref="Slice(int, int)"/>). When <see langword="true"/>,
    /// the slice receives deep copies.
    /// </param>
    /// <exception cref="NumericsArgumentException"><paramref name="copy"/> is <see langword="true"/>, and the series is
    /// categorical and holds an element that is not in its category set.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ReadOnlySeries<T> Slice(int start, int length, bool copy)
    {
        return copy ? SliceWithCopiedMetadata(start, length) : Slice(start, length);
    }

    /// <summary>Returns a slice with its own elements, categories and value labels, keeping the series name.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The requested range is outside the series.</exception>
    /// <exception cref="NumericsArgumentException">A categorical slice contains a value outside its categories.</exception>
    public ReadOnlySeries<T> CopySlice(int start, int length)
    {
        return WithCopiedMetadata(_memory.Slice(start, length).ToArray());
    }

    /// <summary>
    /// Returns a slice that shares the elements and copies the categories and value labels, keeping the series name.
    /// Equivalent to <c>Slice(start, length, copy: true)</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The requested range is outside the series.</exception>
    /// <exception cref="NumericsArgumentException">A categorical slice contains a value outside its categories.</exception>
    public ReadOnlySeries<T> SliceWithCopiedMetadata(int start, int length)
    {
        return WithCopiedMetadata(_memory.Slice(start, length));
    }

    internal ReadOnlySeries<T> WithCopiedMetadata(ReadOnlyMemory<T> values)
    {
        // Copy gives the set its own storage and keeps its order. Passing a ReadOnlyCategorySet<T>
        // to the constructor would select the IReadOnlySet<T> overload, which shares the storage.
        return new ReadOnlySeries<T>(
            values,
            Name,
            CategoriesToCarry?.Copy(),
            _valueLabels is null ? null : new ReadOnlyValueLabelCollection<T>(_valueLabels),
            skipCategoryValidation: !IsCategorical);
    }

    IReadOnlySeries<T> IReadOnlySeries<T>.Slice(int start, int length)
    {
        return Slice(start, length);
    }

    /// <summary>
    /// Returns <see langword="true"/> when both operands are <see langword="null"/>, or when neither is and their names
    /// and elements match.
    /// </summary>
    public static bool operator ==(ReadOnlySeries<T>? left, ReadOnlySeries<T>? right)
    {
        return left is null ? right is null : right is not null && left.Equals(right);
    }

    /// <summary>Negation of <see cref="op_Equality(ReadOnlySeries{T}?, ReadOnlySeries{T}?)"/>.</summary>
    public static bool operator !=(ReadOnlySeries<T>? left, ReadOnlySeries<T>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc cref="op_Equality(ReadOnlySeries{T}?, ReadOnlySeries{T}?)"/>
    public static bool operator ==(ReadOnlySeries<T>? left, Series<T>? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Negation of <see cref="op_Equality(ReadOnlySeries{T}?, Series{T}?)"/>.</summary>
    public static bool operator !=(ReadOnlySeries<T>? left, Series<T>? right)
    {
        return !(left == right);
    }

    /// <inheritdoc cref="op_Equality(ReadOnlySeries{T}?, ReadOnlySeries{T}?)"/>
    public static bool operator ==(Series<T>? left, ReadOnlySeries<T>? right)
    {
        return right == left;
    }

    /// <summary>Negation of <see cref="op_Equality(Series{T}?, ReadOnlySeries{T}?)"/>.</summary>
    public static bool operator !=(Series<T>? left, ReadOnlySeries<T>? right)
    {
        return !(right == left);
    }

    /// <summary>
    /// Creates a mutable copy of this read-only series. A categorical series checks every element again.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The series is categorical and holds an element that is not in its category set.</exception>
    public Series<T> ToSeries()
    {
        return new Series<T>(
            _memory.ToArray(),
            Name,
            CategoriesToCarry?.ToCategorySet(),
            HasValueLabels ? ValueLabels.ToValueLabelCollection() : null,
            skipCategoryValidation: !IsCategorical);
    }

    /// <summary>Wraps a <see cref="ReadOnlyMemory{T}"/> as an unnamed read-only series.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates",
        Justification = "By design")]
    public static implicit operator ReadOnlySeries<T>(ReadOnlyMemory<T> memory)
    {
        return new(memory);
    }

    /// <summary>Wraps an array as an unnamed read-only series, without copying it. A later write to the array shows through the series.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="array"/> is <see langword="null"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates",
        Justification = "By design")]
    public static implicit operator ReadOnlySeries<T>(T[] array)
    {
        return new(array);
    }

    /// <summary>Returns the underlying <see cref="ReadOnlyMemory{T}"/>, or <c>default</c> when <paramref name="series"/> is <see langword="null"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates",
        Justification = "By design")]
    public static implicit operator ReadOnlyMemory<T>(ReadOnlySeries<T> series)
    {
        return series is not null ? series._memory : default;
    }
}
