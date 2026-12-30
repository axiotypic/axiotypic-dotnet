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
/// <param name="transition">How the state moves in one period.</param>
/// <param name="design">What a reading sees of the state.</param>
/// <param name="basis">The unknown columns.</param>
/// <param name="fades">Whether the state has a slope that fades.</param>
internal sealed class UnknownStart(double[] transition, double[] design, List<double[]> basis, bool fades)
{
    // A reading that depends on this little of the basis leaves a variance of up to one over its square. Later readings remove
    // most of that, and the rounding of the large variance stays. The error grows with one over the square of the share. In
    // 3,912 histories with gaps, the log likelihood, the forecasts and their standard errors stayed within 1e-9 above this
    // share. The forecasts missed 1e-9 at a third of it.
    private const double SmallestShare = 1e-3;

    // Below this share, a later loss of precision can come from the same cause.
    private const double WeakShare = 0.1;

    private ExactProductSum _logLikelihood;
    private bool _isWeak;

    internal bool IsResolved => basis.Count == 0;

    /// <summary>
    /// Gets the log density of the readings that removed an unknown, with a unit coefficient for each starting value.
    /// </summary>
    internal double LogLikelihood => _logLikelihood.GetSum();

    /// <summary>Gets what to do about a later loss of precision if a reading said little about the slope.</summary>
    internal string Explanation =>
        _isWeak ? $" This can happen if the start of the history says little about the slope. {Remedy}" : "";

    private string Remedy =>
        "Leave out the rows before the gap, if the others have a value for every part of the season and one more."
            + (fades ? " Otherwise use a trend that fades more slowly, or one that does not fade." : "");

    internal void Predict()
    {
        var n = design.Length;
        for (var column = 0; column < basis.Count; column++)
        {
            var next = new double[n];
            for (var i = 0; i < n; i++)
            {
                next[i] = TensorPrimitives.Dot(transition.AsSpan(i * n, n), basis[column]);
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
            direction[column] = TensorPrimitives.Dot(basis[column], design);
            size += TensorPrimitives.SumOfSquares(basis[column]);
        }

        var norm = TensorPrimitives.Norm(direction);
        var share = norm / Math.Sqrt(size);
        if (!(share > SmallestShare))
        {
            throw new ArithmeticException(
                $"The value at row {row} says too little about the slope to separate it from the season, because "
                    + (fades ? "the slope has almost faded since" : "the gap is too long after") + $" the first known value. {Remedy}");
        }

        _isWeak |= share < WeakShare;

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
        var squares = TensorPrimitives.SumOfSquares<double>(direction);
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
