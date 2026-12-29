// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning;

// Training and prediction must accept the same numeric inputs, even when conversion hides an invalid value.
internal static class NumericInput
{
    private static readonly BigInteger s_largest = new(double.MaxValue);

    // An integer just past the largest double rounds back to it. Check before conversion.
    internal static bool InRange<T>(T value) where T : struct, INumberBase<T> =>
        T.IsFinite(value) && (typeof(T) != typeof(BigInteger) || BigInteger.Abs((BigInteger)(object)value) <= s_largest);

    internal static double[] Features<T>(in ReadOnlyTensorSpan<T> features, int rows, int columns,
        bool acceptsMissingFeatures, CancellationToken cancellationToken = default) where T : struct, INumberBase<T>
    {
        var result = new double[checked(rows * columns)];
        if (DenseData.TryConvert(features, result, cancellationToken))
        {
            return result;
        }

        for (var row = 0; row < rows; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < columns; column++)
            {
                result[(row * columns) + column] = ToDouble(features[row, column], nameof(features), row, column,
                    acceptsMissingFeatures);
            }
        }

        return result;
    }

    internal static double ToDouble<T>(T value, string parameter, int row, int? column = null,
        bool acceptsMissingFeatures = false) where T : struct, INumberBase<T>
    {
        if (CategorySet.IsMissing(value))
        {
            return acceptsMissingFeatures ? double.NaN
                : throw new ArgumentException($"{Position()} is missing.", parameter);
        }

        if (!InRange(value))
        {
            throw new ArgumentException($"{Position()} must fit in a finite double.", parameter);
        }

        double result;
        try
        {
            result = double.CreateChecked(value);
        }
        catch (OverflowException error)
        {
            throw new ArgumentException($"{Position()} does not fit in a double.", parameter, error);
        }
        catch (NotSupportedException error)
        {
            throw new ArgumentException($"{Position()} has no conversion from {typeof(T).Name} to double.", parameter, error);
        }

        // A type with a wider range can convert to an infinity instead of throwing.
        return double.IsFinite(result)
            ? result : throw new ArgumentException($"{Position()} does not fit in a double.", parameter);

        string Position() => column is null ? $"Target at row {row}" : $"Feature at row {row}, column {column}";
    }
}
