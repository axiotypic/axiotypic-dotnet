// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Computes the sigmoid activation function element-wise: <c>1 / (1 + exp(-x))</c>.
    /// An empty series gives an empty series.
    /// </summary>
    /// <remarks>
    /// A <see cref="float"/> input is evaluated in <see cref="double"/> and rounded once to <see cref="float"/>.
    /// The result has the same bits at any memory address on the same processor and runtime.
    /// The last bits may differ between machines.
    /// </remarks>
    public static Series<T> Sigmoid<T>(this IReadOnlySeries<T> x)
        where T : struct, IExponentialFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = Series.NewArray<T>(x.Length);

        if (typeof(T) == typeof(Half))
        {
            // Without vectors, TensorPrimitives computes in Half, where exp(-x) overflows below -11 and gives 0.
            var values = x.AsReadOnlySpan();
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = T.CreateSaturating(1 / (1 + float.Exp(-float.CreateSaturating(values[i]))));
            }
        }
        // TensorPrimitives rejects an empty input here, unlike its other element-wise methods.
        else if (result.Length > 0)
        {
            ExponentialKernels.Sigmoid(x.AsReadOnlySpan(), result);
        }

        return new Series<T>(result, x.Name);
    }

    /// <summary>
    /// Computes the softmax of a series: <c>exp(xᵢ) / Σ exp(xⱼ)</c>.
    /// An empty series gives an empty series.
    /// </summary>
    /// <remarks>
    /// The result has the same bits at any memory address, on the same processor and runtime. The last bits may differ
    /// between machines.
    /// </remarks>
    public static Series<T> SoftMax<T>(this IReadOnlySeries<T> x)
        where T : struct, IExponentialFunctions<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        var result = Series.NewArray<T>(x.Length);

        // The largest of no values does not exist.
        if (result.Length == 0)
        {
            return new Series<T>(result, x.Name);
        }

        if (NumericsNumberHelper.IsNarrowerThanDouble<T>())
        {
            // The total of the exponentials would stop growing in a narrow type, at 2,048 in Half.
            using var buffer = new PooledBuffer<double>(result.Length);
            var wide = buffer.Values;
            PinnedPrimitives.ConvertSaturating(x.AsReadOnlySpan(), wide);
            SoftMax<double>(wide, wide);
            PinnedPrimitives.ConvertSaturating<double, T>(wide, result);
        }
        else
        {
            SoftMax(x.AsReadOnlySpan(), result);
        }

        return new Series<T>(result, x.Name);
    }

    private static void SoftMax<T>(ReadOnlySpan<T> values, Span<T> result)
        where T : struct, IExponentialFunctions<T>
    {
        var largest = values[0];
        foreach (var value in values)
        {
            if (Comparer<T>.Default.Compare(value, largest) > 0)
            {
                largest = value;
            }
        }

        // An exponential overflows for a large value, and they all give 0 for very negative ones. Subtracting
        // the largest value prevents both and leaves the ratios unchanged.
        if (T.IsFinite(largest))
        {
            PinnedPrimitives.Subtract(values, largest, result);
            values = result;
        }

        // These are the steps of TensorPrimitives.SoftMax, whose exponentials can depend on the address. Its sum of
        // doubles does not.
        ExponentialKernels.Exp(values, result);
        PinnedPrimitives.Divide(result, PinnedPrimitives.Sum<T>(result), result);
    }
}
