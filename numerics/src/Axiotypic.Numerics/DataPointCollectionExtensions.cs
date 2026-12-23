// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Collections.Memory;

namespace Axiotypic.Numerics;

/// <summary>
/// Extensions for materializing sequences of <see cref="DataPoint{T}"/> values
/// into <see cref="Memory{T}"/>, <see cref="TensorSpan{T}"/>, or <see cref="Tensor{T}"/>
/// for downstream processing.
/// </summary>
public static class DataPointCollectionExtensions
{
    /// <summary>Materializes <paramref name="source"/> into a <see cref="Memory{T}"/> of <see cref="DataPoint{T}"/>.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public static Memory<DataPoint<T>> ToMemory<T>(
        this IEnumerable<DataPoint<T>> source)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.ToArray();
    }

    /// <summary>
    /// Materializes <paramref name="source"/> into an <c>[N, 2]</c> tensor span:
    /// the first column holds X values, the second holds Y values.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public static TensorSpan<T> ToTensorSpan<T>(
        this IEnumerable<DataPoint<T>> source)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(source);

        var coordinates = CollectCoordinates(source);
        return new TensorSpan<T>(coordinates, [coordinates.Length / 2, 2], []);
    }

    /// <summary>
    /// Materializes <paramref name="source"/> into an <c>[N, 2]</c> <see cref="Tensor{T}"/>:
    /// the first column holds X values, the second holds Y values.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public static Tensor<T> ToTensor<T>(
        this IEnumerable<DataPoint<T>> source)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(source);

        var coordinates = CollectCoordinates(source);
        return Tensor.Create(coordinates, [coordinates.Length / 2, 2]);
    }

    private static T[] CollectCoordinates<T>(IEnumerable<DataPoint<T>> source)
        where T : struct, INumber<T>
    {
        // Fill the result directly when the count is known. If it changes during
        // enumeration the builder can still grow or trim to the actual size.
        if (!source.TryGetNonEnumeratedCount(out var count) && source is IReadOnlyCollection<DataPoint<T>> points)
        {
            count = points.Count;
        }

        T[] coordinates = count == 0 ? [] : new T[checked(count * 2)];
#pragma warning disable AXIOTYPIC001 // The builder stays in this scope and owns any overflow buffer.
        using var builder = new ArrayBuilder<T>(coordinates, rentFromPool: true);
#pragma warning restore AXIOTYPIC001

        foreach (var point in source)
        {
            builder.Add(point.X);
            builder.Add(point.Y);
        }

        return builder.Count == coordinates.Length ? coordinates : builder.ToArray();
    }
}
