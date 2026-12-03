// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Collections.Memory;

namespace Axiotypic.Numerics;

#pragma warning disable AXIOTYPIC001 // ArrayBuilder ref struct


/// <summary>
/// Extensions for materialising sequences of <see cref="DataPoint{T}"/> values
/// into <see cref="Memory{T}"/>, <see cref="TensorSpan{T}"/>, or <see cref="Tensor{T}"/>
/// for downstream processing.
/// </summary>
public static class DataPointCollectionExtensions
{
    /// <summary>Materialises <paramref name="source"/> into a <see cref="Memory{T}"/> of <see cref="DataPoint{T}"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public static Memory<DataPoint<T>> ToMemory<T>(
        this IEnumerable<DataPoint<T>> source)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(source);

        using var builder = new ArrayBuilder<DataPoint<T>>();

        foreach (var item in source)
        {
            builder.Add(item);
        }

        return builder.ToMemory();
    }

    /// <summary>
    /// Materialises <paramref name="source"/> into an <c>[N, 2]</c> tensor span:
    /// the first column holds X values, the second holds Y values.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public static TensorSpan<T> ToTensorSpan<T>(
        this IEnumerable<DataPoint<T>> source)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(source);

        var initialCapacity = 512;

        if (source is ICollection<DataPoint<T>> collection)
        {
            initialCapacity = collection.Count * 2;
        }
        else if (source is IReadOnlyCollection<DataPoint<T>> ReadOnlyListCollection)
        {
            initialCapacity = ReadOnlyListCollection.Count * 2;
        }

        using var builder = new ArrayBuilder<T>(initialCapacity, rentFromPool: true);

        foreach (var point in source)
        {
            builder.Add(point.X);
            builder.Add(point.Y);
        }

        return new TensorSpan<T>(builder.ToMemory().Span, [builder.Count / 2, 2], []);
    }

    /// <summary>
    /// Materialises <paramref name="source"/> into an <c>[N, 2]</c> <see cref="Tensor{T}"/>:
    /// the first column holds X values, the second holds Y values.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public static Tensor<T> ToTensor<T>(
        this IEnumerable<DataPoint<T>> source)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(source);

        var initialCapacity = 512;

        if (source is ICollection<DataPoint<T>> collection)
        {
            initialCapacity = collection.Count * 2;
        }
        else if (source is IReadOnlyCollection<DataPoint<T>> ReadOnlyListCollection)
        {
            initialCapacity = ReadOnlyListCollection.Count * 2;
        }

        using var builder = new ArrayBuilder<T>(initialCapacity, rentFromPool: true);

        foreach (var point in source)
        {
            builder.Add(point.X);
            builder.Add(point.Y);
        }

        return Tensor.Create(builder.ToArray(), [builder.Count / 2, 2]);
    }
}
