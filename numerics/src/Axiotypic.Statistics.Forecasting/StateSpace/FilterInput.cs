// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Conditioning;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

// Copies what a caller supplies and checks the copy, so that a later change to the original has no effect.
internal static class FilterInput
{
    // A view can repeat one entry. Each dimension needs a square covariance, even in a rectangular design.
    internal static (int Rows, int Columns) Shape(in ReadOnlyTensorSpan<double> matrix, bool square = false,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
    {
        if (matrix.Rank == 2 && !matrix.IsEmpty)
        {
            GaussianConditioning.CheckOrder(Math.Max(matrix.Lengths[0], matrix.Lengths[1]), name);
        }

        return DenseMatrix.Shape(matrix, square, name);
    }

    internal static double[] CopyVector(ReadOnlySpan<double> values, int length,
        [CallerArgumentExpression(nameof(values))] string? name = null)
    {
        if (values.Length != length)
        {
            throw new ArgumentException($"Expected {length} entries, but there are {values.Length}.", name);
        }

        var copy = values.ToArray();
        DenseMatrix.CheckEntries(copy, name);
        return copy;
    }

    internal static double[] CopyCovariance(in ReadOnlyTensorSpan<double> matrix, int order,
        [CallerArgumentExpression(nameof(matrix))] string? name = null)
    {
        if (Shape(matrix, name: name) != (order, order))
        {
            throw new ArgumentException($"Expected a {order} by {order} matrix.", name);
        }

        var copy = DenseMatrix.Copy(matrix, order, order, name: name);
        return GaussianConditioning.IsCovariance(new ReadOnlyTensorSpan<double>(copy, [order, order]))
            ? copy
            : throw new ArgumentException("The matrix must be symmetric and positive semidefinite.", name);
    }

    // NaN marks a missing reading. An infinite one is an error.
    internal static void CheckObservation(StateMeasurement measurement, ReadOnlySpan<double> observation,
        [CallerArgumentExpression(nameof(observation))] string? name = null)
    {
        if (observation.Length != measurement.ObservationLength)
        {
            throw new ArgumentException(
                $"The measurement has {measurement.ObservationLength} readings, but there are {observation.Length}.", name);
        }

        History.ThrowIfInfinite(observation, name!);
    }
}
