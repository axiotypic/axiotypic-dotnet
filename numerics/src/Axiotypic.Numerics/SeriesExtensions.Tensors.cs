// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesExtensions
{
    /// <summary>
    /// Returns a one-dimensional <see cref="ReadOnlyTensorSpan{T}"/> view over the elements of
    /// <paramref name="series"/>. Returns <c>default</c> when <paramref name="series"/> is <see langword="null"/>.
    /// </summary>
    public static ReadOnlyTensorSpan<T> AsReadOnlyTensorSpan<T>(this IReadOnlySeries<T>? series)
        where T : IEquatable<T>
    {
        if (series is null)
        {
            return default;
        }

        return new ReadOnlyTensorSpan<T>(series.AsReadOnlySpan());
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
        if (series is null)
        {
            return default;
        }

        return new ReadOnlyTensorSpan<T>(series.AsReadOnlySpan(), lengths);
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

        return new ReadOnlyTensorSpan<T>(series.AsReadOnlySpan(), lengths, strides);
    }

    /// <summary>
    /// Returns a one-dimensional <see cref="TensorSpan{T}"/> view over the elements of
    /// <paramref name="series"/>. Returns <c>default</c> when <paramref name="series"/> is <see langword="null"/>.
    /// </summary>
    public static TensorSpan<T> AsTensorSpan<T>(this ISeries<T>? series)
        where T : IEquatable<T>
    {
        if (series is null)
        {
            return default;
        }

        return new TensorSpan<T>(series.AsSpan());
    }

    /// <summary>
    /// Returns a <see cref="TensorSpan{T}"/> view over the elements of <paramref name="series"/> with
    /// the given <paramref name="lengths"/>. Returns <c>default</c> when <paramref name="series"/> is
    /// <see langword="null"/>.
    /// </summary>
    public static TensorSpan<T> AsTensorSpan<T>(this ISeries<T>? series, scoped ReadOnlySpan<nint> lengths)
        where T : IEquatable<T>
    {
        if (series is null)
        {
            return default;
        }

        return new TensorSpan<T>(series.AsSpan(), lengths);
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

        return new TensorSpan<T>(series.AsSpan(), lengths, strides);
    }
}
