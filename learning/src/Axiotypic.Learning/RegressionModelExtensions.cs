// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Predictions from features of any number type, for every fitted regression model.</summary>
/// <remarks>
/// Each method converts the features to doubles once, into a new array, and then calls the model's own method. Features
/// that are already doubles are not copied. The conversion can round, for example a large <see cref="long"/> or a
/// <see cref="decimal"/>. Predictions stay doubles.
/// These are extension methods, so a model that implements <see cref="IRegressionModel"/> needs no new member, and a
/// call that its own methods accept never reaches them.
/// </remarks>
public static class RegressionModelExtensions
{
    private static readonly BigInteger s_largest = new(double.MaxValue);

    /// <summary>Returns predictions in input row order for features of any number type.</summary>
    /// <exception cref="ArgumentException">
    /// The features have the wrong shape, or a value is missing, not finite or out of range for a double.
    /// </exception>
    public static double[] Predict<T>(this IRegressionModel model, Tensor<T> features) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(features);
        if (features is Tensor<double> doubles)
        {
            // A class that implements the interface explicitly can bring a double call here. Do not copy it.
            return model.Predict(doubles);
        }

        var view = features.AsReadOnlyTensorSpan();
        var (rows, columns) = Shape(model, view);
        return model.Predict(Tensor.Create(Convert(view, rows, columns), [rows, columns]));
    }

    /// <summary>
    /// Writes one prediction per row to a destination of exactly that length, for features of any number type.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The features or the destination have the wrong shape, they overlap, or a value is missing, not finite or out of
    /// range for a double. The destination is then unchanged.
    /// </exception>
    public static void PredictInto<T>(this IRegressionModel model, in ReadOnlyTensorSpan<T> features,
        Span<double> destination) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        if (typeof(T) == typeof(double))
        {
            unsafe
            {
                // SAFETY: T is double here, so this is the same view with its type spelled out. The call only borrows it.
                model.PredictInto(in Unsafe.As<ReadOnlyTensorSpan<T>, ReadOnlyTensorSpan<double>>(
                    ref Unsafe.AsRef(in features)), destination);
            }

            return;
        }

        var (rows, columns) = Shape(model, features);
        if (rows != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        // The model sees only a copy of the features, so it cannot find an overlap with the originals.
        CheckOverlap(features, rows, columns, destination);
        model.PredictInto(Convert(features, rows, columns).AsReadOnlyTensorSpan([rows, columns]), destination);
    }

    // Check the shape first, so that a wrong shape costs no conversion.
    private static (int Rows, int Columns) Shape<T>(IRegressionModel model, in ReadOnlyTensorSpan<T> features)
    {
        if (features.Rank != 2 || features.Lengths[1] != model.FeatureCount)
        {
            throw new ArgumentException($"Expected a matrix with {model.FeatureCount} features per row.", nameof(features));
        }

        return (checked((int)features.Lengths[0]), checked((int)features.Lengths[1]));
    }

    // Check logical elements only. The output may use the padding between them.
    private static void CheckOverlap<T>(in ReadOnlyTensorSpan<T> features, int rows, int columns, Span<double> destination)
        where T : struct
    {
        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            // Memory that holds references cannot be viewed as doubles.
            return;
        }

        unsafe
        {
            // SAFETY: T and double hold no references. The bytes are compared by address and never read.
            var output = MemoryMarshal.AsBytes(destination);
            if (DenseData.TryGetValues(features, out var values))
            {
                if (MemoryMarshal.AsBytes(values).Overlaps(output))
                {
                    throw new ArgumentException("The destination overlaps the input features.", nameof(destination));
                }

                return;
            }

            for (var row = 0; row < rows; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    var element = new ReadOnlySpan<T>(in features[row, column]);
                    if (MemoryMarshal.AsBytes(element).Overlaps(output))
                    {
                        throw new ArgumentException("The destination overlaps the input features.", nameof(destination));
                    }
                }
            }
        }
    }

    private static double[] Convert<T>(in ReadOnlyTensorSpan<T> features, int rows, int columns)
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
                result[(row * columns) + column] = ToDouble(features[row, column], row, column, nameof(features));
            }
        }

        return result;
    }

    private static double ToDouble<T>(T value, int row, int column, string parameter) where T : struct, INumberBase<T>
    {
        // Check the source first. The conversion can hide a missing value or an infinity of another type.
        if (CategorySet.IsMissing(value))
        {
            throw new ArgumentException($"Missing feature at row {row}, column {column}.", parameter);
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
