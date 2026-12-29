// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.DataFrames;

public static partial class SeriesExtensions
{
    /// <summary>
    /// Returns a one-dimensional <see cref="ReadOnlyTensorSpan{T}"/> view over the elements of
    /// <paramref name="series"/>. Returns <c>default</c> when <paramref name="series"/> is <see langword="null"/>.
    /// </summary>
    public static ReadOnlyTensorSpan<T> AsReadOnlyTensorSpan<T>(this IReadOnlySeries<T>? series)
        where T : IEquatable<T>
    {
        return series.AsReadOnlyTensorSpan([], []);
    }

    /// <summary>
    /// Returns a <see cref="ReadOnlyTensorSpan{T}"/> view over the elements of <paramref name="series"/>
    /// with the given <paramref name="lengths"/>. Returns <c>default</c> when <paramref name="series"/>
    /// is <see langword="null"/>.
    /// </summary>
    public static ReadOnlyTensorSpan<T> AsReadOnlyTensorSpan<T>(
        this IReadOnlySeries<T>? series,
        scoped ReadOnlySpan<nint> lengths)
        where T : IEquatable<T>
    {
        return series.AsReadOnlyTensorSpan(lengths, []);
    }

    /// <summary>
    /// Returns a <see cref="ReadOnlyTensorSpan{T}"/> view over the elements of <paramref name="series"/>
    /// with the given <paramref name="lengths"/> and <paramref name="strides"/>. Returns <c>default</c>
    /// when <paramref name="series"/> is <see langword="null"/>.
    /// </summary>
    public static ReadOnlyTensorSpan<T> AsReadOnlyTensorSpan<T>(
        this IReadOnlySeries<T>? series,
        scoped ReadOnlySpan<nint> lengths,
        scoped ReadOnlySpan<nint> strides)
        where T : IEquatable<T>
    {
        if (series is null)
        {
            return default;
        }

        // Empty memory can have a null reference, which the tensor constructor treats as a default tensor.
        var values = series.AsReadOnlySpan();
        if (values.IsEmpty)
        {
            values = Array.Empty<T>();
        }

        return new ReadOnlyTensorSpan<T>(values, lengths.IsEmpty ? [values.Length] : lengths, strides);
    }

    /// <summary>
    /// Returns a one-dimensional <see cref="TensorSpan{T}"/> view over the elements of
    /// <paramref name="series"/>. Returns <c>default</c> when <paramref name="series"/> is <see langword="null"/>.
    /// </summary>
    public static TensorSpan<T> AsTensorSpan<T>(this ISeries<T>? series)
        where T : IEquatable<T>
    {
        return series.AsTensorSpan([], []);
    }

    /// <summary>
    /// Returns a <see cref="TensorSpan{T}"/> view over the elements of <paramref name="series"/> with
    /// the given <paramref name="lengths"/>. Returns <c>default</c> when <paramref name="series"/> is
    /// <see langword="null"/>.
    /// </summary>
    public static TensorSpan<T> AsTensorSpan<T>(this ISeries<T>? series, scoped ReadOnlySpan<nint> lengths)
        where T : IEquatable<T>
    {
        return series.AsTensorSpan(lengths, []);
    }

    /// <summary>
    /// Returns a <see cref="TensorSpan{T}"/> view over the elements of <paramref name="series"/> with
    /// the given <paramref name="lengths"/> and <paramref name="strides"/>. Returns <c>default</c> when
    /// <paramref name="series"/> is <see langword="null"/>.
    /// </summary>
    public static TensorSpan<T> AsTensorSpan<T>(
        this ISeries<T>? series,
        scoped ReadOnlySpan<nint> lengths,
        scoped ReadOnlySpan<nint> strides)
        where T : IEquatable<T>
    {
        if (series is null)
        {
            return default;
        }

        // Empty memory can have a null reference, which the tensor constructor treats as a default tensor.
        var values = series.AsSpan();
        if (values.IsEmpty)
        {
            values = Array.Empty<T>();
        }

        return new TensorSpan<T>(values, lengths.IsEmpty ? [values.Length] : lengths, strides);
    }
}
