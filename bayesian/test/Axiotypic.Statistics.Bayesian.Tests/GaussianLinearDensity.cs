// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// A reference target for graph and sampler development. The errors and coefficients are independently
/// standard normal. Every coefficient, including the intercept, has the same prior.
/// </summary>
internal sealed class GaussianLinearDensity : ILogDensity
{
    private readonly double[] _design;
    private readonly double[] _observed;
    private readonly double _constant;

    internal GaussianLinearDensity(ReadOnlyTensorSpan<double> design, ReadOnlySpan<double> observed)
    {
        if (design.Rank != 2 || design.Lengths[0] == 0 || design.Lengths[1] == 0)
        {
            throw new ArgumentException("Expected a nonempty observation by coefficient matrix.", nameof(design));
        }

        if (observed.Length != design.Lengths[0])
        {
            throw new ArgumentException("Supply one observation per design row.", nameof(observed));
        }

        CoordinateCount = checked((int)design.Lengths[1]);
        _design = new double[checked(observed.Length * CoordinateCount)];
        _observed = observed.ToArray();
        for (var row = 0; row < observed.Length; row++)
        {
            if (!double.IsFinite(_observed[row]))
            {
                throw new ArgumentException("Observations must be finite.", nameof(observed));
            }

            for (var column = 0; column < CoordinateCount; column++)
            {
                var entry = design[row, column];
                if (!double.IsFinite(entry))
                {
                    throw new ArgumentException("Design entries must be finite.", nameof(design));
                }

                _design[(row * CoordinateCount) + column] = entry;
            }
        }

        _constant = -0.5 * (observed.Length + (double)CoordinateCount) * Math.Log(2 * Math.PI);
    }

    public int CoordinateCount { get; }

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
    {
        if (position.Length != CoordinateCount)
        {
            throw new ArgumentException("Supply one value per coefficient.", nameof(position));
        }

        if (gradient.Length != CoordinateCount || position.Overlaps(gradient))
        {
            throw new ArgumentException("Supply separate storage for each partial derivative.", nameof(gradient));
        }

        // Start with the prior, then add each observation's contribution X[i, :] * (y[i] - X[i, :] β).
        var squares = 0.0;
        for (var j = 0; j < CoordinateCount; j++)
        {
            squares += position[j] * position[j];
            gradient[j] = -position[j];
        }

        for (var i = 0; i < _observed.Length; i++)
        {
            var row = _design.AsSpan(i * CoordinateCount, CoordinateCount);
            var residual = _observed[i];
            for (var j = 0; j < row.Length; j++)
            {
                residual -= row[j] * position[j];
            }

            squares += residual * residual;
            for (var j = 0; j < row.Length; j++)
            {
                gradient[j] += row[j] * residual;
            }
        }

        var density = _constant - (0.5 * squares);
        foreach (var partial in gradient)
        {
            if (!double.IsFinite(density) || !double.IsFinite(partial))
            {
                gradient.Fill(double.NaN);
                return double.NegativeInfinity;
            }
        }

        return density;
    }
}
