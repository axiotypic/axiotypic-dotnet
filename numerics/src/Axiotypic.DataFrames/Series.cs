// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.Content;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// A serializable, contiguous sequence of values of known length and data type.
/// Optionally named, labeled or categorized for use with a <see cref="DataFrame"/>.
/// </summary>
[JsonConverter(typeof(SeriesJsonConverter))]
public abstract partial class Series : SeriesBase, ISeries, IContentSource
{
    /// <summary>
    /// Initializes a series with the metadata of its storage and an optional name.
    /// </summary>
    /// <param name="dataType">The data type tag of the elements.</param>
    /// <param name="itemType">The CLR type of the elements.</param>
    /// <param name="length">The number of elements.</param>
    /// <param name="name">The optional series name.</param>
    protected internal Series(SeriesDataType dataType, Type itemType, int length, string? name)
        : base(dataType, itemType, length)
    {
        Name = name;
    }

    /// <summary>
    /// Gets or sets a name for the series (optional).
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets the element at <paramref name="index"/> as a <see cref="SeriesValue"/>. A <see cref="decimal"/> or 128-bit
    /// integer is boxed.
    /// </summary>
    public abstract SeriesValue GetValue(int index);

    /// <summary>
    /// Describes the series as a table of its first and last values, with the number of values. It reads only the values that it
    /// shows.
    /// </summary>
    /// <param name="options">The culture, the formatters, and the most values and digits to show.</param>
    /// <returns>A table with one column.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public RichContent ToContent(ContentOptions options) => DataContent.Describe(this, options);

    /// <summary>
    /// Returns the content of the series as text, in the invariant culture. It shows at most 20 values and
    /// rounds floating-point numbers to 6 significant digits. For other limits or another culture, use
    /// <see cref="TextContentWriter.Render"/>.
    /// </summary>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>
    /// Returns a read-only view of this series. Implemented by derived types to
    /// produce a strongly-typed <see cref="ReadOnlySeries{T}"/>.
    /// </summary>
    protected abstract ReadOnlySeries CreateReadOnly();

    /// <summary>
    /// Returns the view that <see cref="AsReadOnly"/> returns, without a check of the elements against the categories.
    /// </summary>
    /// <remarks>
    /// This is safe only for a series that was created, and so checked, in the same operation, and that no other code
    /// has seen. Anyone else who holds the series or its storage can have written a value that is not a category.
    /// </remarks>
    internal virtual ReadOnlySeries AsReadOnlyUnchecked()
    {
        return AsReadOnly();
    }

    /// <summary>
    /// Returns a read-only view of this series. See <see cref="Series{T}.AsReadOnly"/>
    /// for details of which data is shared or copied.
    /// </summary>
    public ReadOnlySeries AsReadOnly()
    {
        return CreateReadOnly();
    }

    IReadOnlySeries ISeries.AsReadOnly()
    {
        return AsReadOnly();
    }

#pragma warning disable CA1033 // Interface methods should be callable by child types

    IReadOnlyCategorySet IReadOnlySeries.Categories => GetReadOnlyCategorySet();

    IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => GetReadOnlyValueLabelCollection();

#pragma warning restore CA1033 // Interface methods should be callable by child types

    /// <summary>
    /// Returns the value-label collection as a read-only view. Implemented by
    /// derived types.
    /// </summary>
    protected abstract IReadOnlyValueLabelCollection GetReadOnlyValueLabelCollection();

    /// <summary>
    /// Gets <see langword="true"/> when at least one value-label is attached
    /// to the series.
    /// </summary>
    public abstract bool HasValueLabels { get; }

    /// <summary>
    /// Returns the category set as a read-only view. Implemented by derived types.
    /// </summary>
    protected abstract IReadOnlyCategorySet GetReadOnlyCategorySet();

    /// <inheritdoc cref="IReadOnlySeries.IsOrdinal"/>
    public bool IsOrdinal => IsCategorical && GetReadOnlyCategorySet().IsOrdered;

    /// <summary>Creates a series that shares the array, categories and value labels with the caller.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    /// <exception cref="NumericsArgumentException">An element is neither in the supplied categories nor missing.</exception>
    public static Series<T> Wrap<T>(
        T[] values,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        return Create(values, name, categories, valueLabels);
    }

    /// <summary>Creates an unnamed series that shares the memory with the caller.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    public static Series<T> Wrap<T>(Memory<T> values)
        where T : IEquatable<T>
    {
        return Create(values);
    }

    /// <summary>Creates a series with independent copies of the elements, categories and value labels.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    /// <exception cref="NumericsArgumentException">An element is neither in the supplied categories nor missing.</exception>
    public static Series<T> Copy<T>(
        T[] values,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        return new Series<T>(
            CopyToNewArray<T>(values), name, categories?.Copy(), valueLabels is null ? null : new(valueLabels));
    }

    /// <summary>Creates an unnamed series with an independent copy of the elements.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    public static Series<T> Copy<T>(ReadOnlySpan<T> values)
        where T : IEquatable<T>
    {
        return Create(values);
    }

    /// <summary>Creates an unnamed series of <paramref name="count"/> copies of <paramref name="value"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    public static Series<T> Repeat<T>(T value, int count)
        where T : IEquatable<T>
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return Create(count, scalar: value);
    }

    /// <summary>
    /// Creates a series backed by <paramref name="values"/> (taken by reference)
    /// with optional name, category set and value-label collection.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static Series<T> Create<T>(
        Memory<T> values,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        return new Series<T>(values, name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a series backed by <paramref name="values"/> (taken by reference)
    /// with optional name, category set and value-label collection.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static Series<T> Create<T>(
        T[] values,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        return new Series<T>(values.AsMemory(), name, categories, valueLabels);
    }

    /// <summary>Copies a rank-one tensor into a new series in logical order.</summary>
    /// <exception cref="NumericsArgumentException"><paramref name="values"/> does not have rank one, or an element is
    /// neither in <paramref name="categories"/> nor missing.</exception>
    [OverloadResolutionPriority(-1)]
    public static Series<T> Create<T>(
        ReadOnlyTensorSpan<T> values,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        var data = NewArray<T>(TensorViews.VectorLength(values));
        values.FlattenTo(data);
        return Create(data, name, categories, valueLabels);
    }

    /// <summary>Copies a rank-one tensor into a new series in logical order.</summary>
    /// <exception cref="NumericsArgumentException"><paramref name="values"/> does not have rank one, or an element is
    /// neither in <paramref name="categories"/> nor missing.</exception>
    [OverloadResolutionPriority(-1)]
    public static Series<T> Create<T>(
        TensorSpan<T> values,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        return Create(values.AsReadOnlyTensorSpan(), name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a series with a copy of <paramref name="values"/>. Collection expressions call this method.
    /// </summary>
    public static Series<T> Create<T>(ReadOnlySpan<T> values)
        where T : IEquatable<T>
    {
        return Create(values, null, null);
    }

    /// <summary>
    /// Creates a series by copying <paramref name="values"/> into a fresh
    /// array, with optional name, category set and value-label collection.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static Series<T> Create<T>(
        ReadOnlySpan<T> values,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        return new Series<T>(CopyToNewArray(values).AsMemory(), name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a zero-initialized series of the given <paramref name="length"/>
    /// with optional name, category set and value-label collection.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static Series<T> Create<T>(
        int length,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        return Create(NewArray<T>(length), name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a series of the given <paramref name="length"/> with all
    /// elements initialized to <paramref name="scalar"/>.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static Series<T> Create<T>(
        int length,
        T scalar,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        var values = NewArray<T>(length);
        values.AsSpan().Fill(scalar);
        return Create(values, name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a series of the given <paramref name="length"/> with all
    /// elements initialized to <see cref="INumberBase{TSelf}.Zero"/>.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static Series<T> CreateZeroes<T>(
        int length,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : struct, INumber<T>
    {
        return Create(length, T.Zero, name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a series of the given <paramref name="length"/> with all
    /// elements initialized to <see cref="INumberBase{TSelf}.One"/>.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static Series<T> CreateOnes<T>(
        int length,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : struct, INumber<T>
    {
        return Create(length, T.One, name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a series of the given <paramref name="length"/> whose elements are zero, or the default value of
    /// <typeparamref name="T"/>, until written. Useful as a destination for primitive operations that overwrite every
    /// element.
    /// </summary>
    /// <remarks>
    /// If <paramref name="categories"/> does not include the default value, create the series without categories, write
    /// the elements, and then call <see cref="Series{T}.WithCategories"/>.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The series is not empty, and the default value of
    /// <typeparamref name="T"/> is neither in <paramref name="categories"/> nor missing.</exception>
    public static Series<T> CreateUninitialized<T>(
        int length,
        string? name = null,
        CategorySet<T>? categories = null,
        ValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        return Create(NewArray<T>(length), name, categories, valueLabels);
    }
}
