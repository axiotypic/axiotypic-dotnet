// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Forecasting.StateSpace;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Finds a finite state from the first readings of a series whose starting state is completely unknown.</summary>
/// <remarks>
/// The state is a finite part, which <see cref="FilterState"/> holds, plus an unknown combination of the columns of a
/// basis. A reading that depends on that combination removes one column. This is the exact diffuse start of Koopman
/// (1997), https://doi.org/10.1080/01621459.1997.10473685, with the infinite part of the covariance as a product of
/// factors. Its rank is then a count of columns and never a judgment about rounding.
/// </remarks>
internal sealed class UnknownStart(double[] transition, double[] design, List<double[]> basis)
{
    // A smaller share of the basis leaves fewer than about half the digits in the direction that a reading finds.
    private const double SmallestShare = 1e-8;

    private ExactProductSum _logLikelihood;

    /// <summary>
    /// Gets the log density of the readings that removed an unknown, with a unit coefficient for each starting value.
    /// </summary>
    internal double LogLikelihood => _logLikelihood.GetSum();

    internal void Predict()
    {
        var n = design.Length;
        for (var column = 0; column < basis.Count; column++)
        {
            var next = new double[n];
            for (var i = 0; i < n; i++)
            {
                next[i] = PinnedPrimitives.Dot(transition.AsSpan(i * n, n), basis[column]);
            }

            basis[column] = next;
        }
    }

    /// <summary>Uses a reading that depends on the unknown part, and gives the finite part after it.</summary>
    internal FilterState Observe(FilterState state, double reading, double noise, int row)
    {
        var n = design.Length;
        var direction = new double[basis.Count];
        var size = 0.0;
        for (var column = 0; column < direction.Length; column++)
        {
            direction[column] = PinnedPrimitives.Dot(basis[column], design);
            size += PinnedPrimitives.SumOfSquares(basis[column]);
        }

        var norm = PinnedPrimitives.Norm(direction);
        if (!double.IsFinite(size) || !(norm > SmallestShare * Math.Sqrt(size)))
        {
            throw new ArithmeticException(
                $"The value at row {row} says too little about the slope to separate it from the season.");
        }

        var gain = new double[n];
        for (var column = 0; column < direction.Length; column++)
        {
            for (var i = 0; i < n; i++)
            {
                gain[i] += basis[column][i] * (direction[column] / norm) / norm;
            }
        }

        RemoveColumn(direction, norm);
        _logLikelihood.AddProduct(-0.5, Math.Log(2 * Math.PI));
        _logLikelihood.AddProduct(-1, Math.Log(norm));

        // With gain k and design z, the finite part x becomes (I - kz)x + ky, and the error of the reading adds R kk'.
        // The filter can make that move, so it also does the arithmetic of the covariance here.
        var matrix = new double[n * n];
        var offset = new double[n];
        var covariance = new double[n * n];
        for (var i = 0; i < n; i++)
        {
            offset[i] = gain[i] * reading;
            if (!double.IsFinite(offset[i]))
            {
                throw new OverflowException($"The change to the state at row {row} is too large for a double.");
            }

            for (var j = 0; j < n; j++)
            {
                matrix[i * n + j] = (i == j ? 1 : 0) - gain[i] * design[j];
                covariance[i * n + j] = noise * (gain[i] * gain[j]);
            }
        }

        return state.Predict(new StateTransition(new ReadOnlyTensorSpan<double>(matrix, [n, n]), offset,
            new ReadOnlyTensorSpan<double>(covariance, [n, n])));
    }

    // Reflect the columns so that only the first depends on the reading, then drop it.
    private void RemoveColumn(double[] direction, double norm)
    {
        direction[0] += Math.CopySign(norm, direction[0]);
        var squares = PinnedPrimitives.SumOfSquares<double>(direction);
        for (var i = 0; i < design.Length; i++)
        {
            var product = 0.0;
            for (var column = 0; column < direction.Length; column++)
            {
                product += basis[column][i] * direction[column];
            }

            for (var column = 1; column < direction.Length; column++)
            {
                basis[column][i] -= 2 * product * direction[column] / squares;
            }
        }

        basis.RemoveAt(0);
    }
}
