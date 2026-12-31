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
/// A serializable, fixed-length, contiguous sequence of read-only values.
/// </summary>
[JsonConverter(typeof(ReadOnlySeriesJsonConverter))]
public abstract class ReadOnlySeries : SeriesBase, IReadOnlySeries, IContentSource
{
    /// <summary>
    /// Initializes a read-only series with the metadata of its storage and an optional name.
    /// </summary>
    /// <param name="dataType">The data type tag of the elements.</param>
    /// <param name="itemType">The CLR type of the elements.</param>
    /// <param name="length">The number of elements.</param>
    /// <param name="name">The optional series name.</param>
    protected ReadOnlySeries(SeriesDataType dataType, Type itemType, int length, string? name = null)
        : base(dataType, itemType, length)
    {
        Name = name;
    }

    /// <summary>
    /// Gets a name for the series (optional).
    /// </summary>
    public string? Name { get; }

    // A subclass can implement IReadOnlySeries again with different names, lengths or types.
    internal virtual bool IsBuiltIn => false;

#pragma warning disable CA1033 // Interface methods should be callable by child types

    IReadOnlyCategorySet IReadOnlySeries.Categories => GetReadOnlyCategorySet();

    IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => GetReadOnlyValueLabelCollection();

#pragma warning restore CA1033 // Interface methods should be callable by child types

    /// <summary>
    /// Returns the value-label collection as a read-only view.
    /// </summary>
    protected abstract IReadOnlyValueLabelCollection GetReadOnlyValueLabelCollection();

    /// <summary>
    /// Gets <see langword="true"/> when at least one value-label is attached to the series.
    /// </summary>
    public abstract bool HasValueLabels { get; }

    /// <summary>
    /// Returns the category set as a read-only view.
    /// </summary>
    protected abstract IReadOnlyCategorySet GetReadOnlyCategorySet();

    /// <inheritdoc cref="IReadOnlySeries.IsOrdinal"/>
    public bool IsOrdinal => IsCategorical && GetReadOnlyCategorySet().IsOrdered;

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
    /// Creates a read-only series wrapping <paramref name="values"/>, with
    /// optional name, category set and value-label collection.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static ReadOnlySeries<T> Create<T>(
        ReadOnlyMemory<T> values,
        string? name = null,
        ReadOnlyCategorySet<T>? categories = null,
        ReadOnlyValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        if (values.Length == 0 && name is null && categories is null && valueLabels is null)
        {
            return ReadOnlySeries<T>.Empty;
        }

        return new ReadOnlySeries<T>(values, name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a read-only series wrapping <paramref name="values"/> by
    /// reference, with optional name, category set and value-label collection.
    /// A later write to <paramref name="values"/> shows through the series; copy
    /// the values with <see cref="Create{T}(ReadOnlySpan{T})"/> to keep them fixed.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static ReadOnlySeries<T> Create<T>(
        T[] values,
        string? name = null,
        ReadOnlyCategorySet<T>? categories = null,
        ReadOnlyValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.Length == 0 && name is null && categories is null && valueLabels is null)
        {
            return ReadOnlySeries<T>.Empty;
        }

        return new ReadOnlySeries<T>(values, name, categories, valueLabels);
    }

    /// <summary>Copies a rank-one tensor into a new read-only series in logical order.</summary>
    /// <exception cref="NumericsArgumentException"><paramref name="values"/> does not have rank one, or an element is
    /// neither in <paramref name="categories"/> nor missing.</exception>
    [OverloadResolutionPriority(-1)]
    public static ReadOnlySeries<T> Create<T>(
        ReadOnlyTensorSpan<T> values,
        string? name = null,
        ReadOnlyCategorySet<T>? categories = null,
        ReadOnlyValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        var data = Series.NewArray<T>(TensorViews.VectorLength(values));
        values.FlattenTo(data);
        return Create(data, name, categories, valueLabels);
    }

    /// <summary>Copies a rank-one tensor into a new read-only series in logical order.</summary>
    /// <exception cref="NumericsArgumentException"><paramref name="values"/> does not have rank one, or an element is
    /// neither in <paramref name="categories"/> nor missing.</exception>
    [OverloadResolutionPriority(-1)]
    public static ReadOnlySeries<T> Create<T>(
        TensorSpan<T> values,
        string? name = null,
        ReadOnlyCategorySet<T>? categories = null,
        ReadOnlyValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        return Create(values.AsReadOnlyTensorSpan(), name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a series with a copy of <paramref name="values"/>. Collection expressions call this method.
    /// </summary>
    public static ReadOnlySeries<T> Create<T>(ReadOnlySpan<T> values)
        where T : IEquatable<T>
    {
        if (values.Length == 0)
        {
            return ReadOnlySeries<T>.Empty;
        }

        return Create(Series.CopyToNewArray(values));
    }

    /// <summary>
    /// Creates a read-only series by copying <paramref name="values"/> into a
    /// fresh array, with optional name, category set and value-label collection.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static ReadOnlySeries<T> Create<T>(
        ReadOnlySpan<T> values,
        string? name = null,
        ReadOnlyCategorySet<T>? categories = null,
        ReadOnlyValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        if (values.Length == 0 && name is null && categories is null && valueLabels is null)
        {
            return ReadOnlySeries<T>.Empty;
        }

        return Create(Series.CopyToNewArray(values), name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a read-only series of the given <paramref name="length"/> with
    /// every element initialized to <paramref name="scalar"/>.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static ReadOnlySeries<T> Create<T>(
        int length,
        T scalar,
        string? name = null,
        ReadOnlyCategorySet<T>? categories = null,
        ReadOnlyValueLabelCollection<T>? valueLabels = null)
        where T : IEquatable<T>
    {
        var values = Series.NewArray<T>(length);
        values.AsSpan().Fill(scalar);
        return Create(values, name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a read-only series of the given <paramref name="length"/>
    /// initialized to <see cref="INumberBase{TSelf}.Zero"/>.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static ReadOnlySeries<T> CreateZeroes<T>(
        int length,
        string? name = null,
        ReadOnlyCategorySet<T>? categories = null,
        ReadOnlyValueLabelCollection<T>? valueLabels = null)
        where T : struct, INumber<T>
    {
        return Create(length, T.Zero, name, categories, valueLabels);
    }

    /// <summary>
    /// Creates a read-only series of the given <paramref name="length"/>
    /// initialized to <see cref="INumberBase{TSelf}.One"/>.
    /// </summary>
    /// <exception cref="NumericsArgumentException">An element is neither in <paramref name="categories"/> nor
    /// missing.</exception>
    public static ReadOnlySeries<T> CreateOnes<T>(
        int length,
        string? name = null,
        ReadOnlyCategorySet<T>? categories = null,
        ReadOnlyValueLabelCollection<T>? valueLabels = null)
        where T : struct, INumber<T>
    {
        return Create(length, T.One, name, categories, valueLabels);
    }
}
