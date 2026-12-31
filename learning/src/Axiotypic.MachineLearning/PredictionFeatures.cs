// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// Regression and classification use the same conversions. Keep a borrowed view when the input is already double.
internal static class PredictionFeatures
{
    internal static Tensor<double> Prepare<T>(Tensor<T> features, int featureCount, bool acceptsMissingFeatures,
        CancellationToken cancellationToken = default) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(features);
        if (features is Tensor<double> doubles)
        {
            return doubles;
        }

        var view = features.AsReadOnlyTensorSpan();
        var (rows, columns) = Shape(featureCount, view);
        return Tensor.Create(NumericInput.Features(view, rows, columns, acceptsMissingFeatures, cancellationToken),
            [rows, columns]);
    }

    internal static ReadOnlyTensorSpan<double> Prepare<T>(in ReadOnlyTensorSpan<T> features, Span<double> destination,
        int featureCount, bool acceptsMissingFeatures, int outputs = 1) where T : struct, INumberBase<T>
    {
        if (typeof(T) == typeof(double))
        {
            unsafe
            {
                // SAFETY: T is double here. The returned view borrows the same storage as the input.
                return Unsafe.As<ReadOnlyTensorSpan<T>, ReadOnlyTensorSpan<double>>(ref Unsafe.AsRef(in features));
            }
        }

        var (rows, columns) = Shape(featureCount, features);
        if ((long)rows * outputs != destination.Length)
        {
            throw new ArgumentException($"Supply one destination element per row{(outputs == 1 ? "" : " and class")}.",
                nameof(destination));
        }

        // The model sees only a copy of the features, so it cannot find an overlap with the originals.
        if (GuardMatrix.Overlaps(features, destination, stackalloc nint[2]))
        {
            throw new ArgumentException("The destination overlaps the input features.", nameof(destination));
        }

        var values = NumericInput.Features(features, rows, columns, acceptsMissingFeatures);
        return values.AsReadOnlyTensorSpan([rows, columns]);
    }

    // Check the shape first, so that a wrong shape costs no conversion.
    private static (int Rows, int Columns) Shape<T>(int featureCount, in ReadOnlyTensorSpan<T> features)
    {
        if (features.Rank != 2 || features.Lengths[1] != featureCount)
        {
            throw new ArgumentException($"Expected a matrix with {featureCount} features per row.", nameof(features));
        }

        return (checked((int)features.Lengths[0]), checked((int)features.Lengths[1]));
    }
}
