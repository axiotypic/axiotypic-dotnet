// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

// Regression and classification use the same conversions. Keep a borrowed view when the input is already double.
internal static class PredictionFeatures
{
    private static readonly BigInteger s_largest = new(double.MaxValue);

    internal static Tensor<double> Prepare<T>(Tensor<T> features, int featureCount, bool acceptsMissingFeatures)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(features);
        if (features is Tensor<double> doubles)
        {
            return doubles;
        }

        var view = features.AsReadOnlyTensorSpan();
        var (rows, columns) = Shape(featureCount, view);
        return Tensor.Create(Convert(view, rows, columns, acceptsMissingFeatures), [rows, columns]);
    }

    internal static ReadOnlyTensorSpan<double> Prepare<T>(in ReadOnlyTensorSpan<T> features, Span<double> destination,
        int featureCount, bool acceptsMissingFeatures) where T : struct, INumberBase<T>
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
        if (rows != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        // The model sees only a copy of the features, so it cannot find an overlap with the originals.
        if (GuardMatrix.Overlaps(features, destination, stackalloc nint[2]))
        {
            throw new ArgumentException("The destination overlaps the input features.", nameof(destination));
        }

        var values = Convert(features, rows, columns, acceptsMissingFeatures);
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

    private static double[] Convert<T>(in ReadOnlyTensorSpan<T> features, int rows, int columns, bool acceptsMissingFeatures)
        where T : struct, INumberBase<T>
    {
        var result = new double[checked(rows * columns)];
        if (DenseData.TryConvert(features, result))
        {
            return result;
        }

        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                result[(row * columns) + column] = ToDouble(features[row, column], row, column, acceptsMissingFeatures,
                    nameof(features));
            }
        }

        return result;
    }

    private static double ToDouble<T>(T value, int row, int column, bool acceptsMissingFeatures, string parameter)
        where T : struct, INumberBase<T>
    {
        // Check the source first. The conversion can hide a missing value or an infinity of another type.
        if (CategorySet.IsMissing(value))
        {
            return acceptsMissingFeatures ? double.NaN
                : throw new ArgumentException($"Missing feature at row {row}, column {column}.", parameter);
        }

        if (!T.IsFinite(value))
        {
            throw new ArgumentException($"Feature at row {row}, column {column} must be finite.", parameter);
        }

        // An integer just past the largest double rounds back to it, so the check after the conversion would miss it.
        if (typeof(T) == typeof(BigInteger) && BigInteger.Abs((BigInteger)(object)value) > s_largest)
        {
            throw new ArgumentException($"Feature at row {row}, column {column} does not fit in a double.", parameter);
        }

        double result;
        try
        {
            result = double.CreateChecked(value);
        }
        catch (OverflowException error)
        {
            throw new ArgumentException($"Feature at row {row}, column {column} does not fit in a double.", parameter, error);
        }
        catch (NotSupportedException error)
        {
            throw new ArgumentException(
                $"Feature at row {row}, column {column} has no conversion from {typeof(T).Name} to double.", parameter, error);
        }

        // A type with a wider range can convert to an infinity instead of throwing.
        return double.IsFinite(result)
            ? result
            : throw new ArgumentException($"Feature at row {row}, column {column} does not fit in a double.", parameter);
    }
}
