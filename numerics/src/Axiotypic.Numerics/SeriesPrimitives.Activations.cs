// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Computes the sigmoid activation function element-wise: <c>1 / (1 + exp(-x))</c>.
    /// An empty series gives an empty series.
    /// </summary>
    public static Series<T> Sigmoid<T>(this IReadOnlySeries<T> x)
        where T : struct, IExponentialFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];

        // TensorPrimitives rejects an empty input here, unlike its other element-wise methods.
        if (result.Length > 0)
        {
            TensorPrimitives.Sigmoid(x.AsReadOnlySpan(), result);
        }

        return new Series<T>(result, x.Name);
    }

    /// <summary>
    /// Computes the softmax of a series: <c>exp(xᵢ) / Σ exp(xⱼ)</c>.
    /// An empty series gives an empty series.
    /// </summary>
    public static Series<T> SoftMax<T>(this IReadOnlySeries<T> x)
        where T : struct, IExponentialFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = new T[x.Length];

        // TensorPrimitives rejects an empty input here, unlike its other element-wise methods.
        if (result.Length > 0)
        {
            TensorPrimitives.SoftMax(x.AsReadOnlySpan(), result);
        }

        return new Series<T>(result, x.Name);
    }
}
