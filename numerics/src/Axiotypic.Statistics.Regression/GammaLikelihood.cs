// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The log likelihood of a fitted gamma model.</summary>
/// <remarks>
/// A row with the precision ω has the shape ων, for the shape ν of a precision of one. With D the deviance and f the
/// frequencies, the best ν solves <c>Σ f ω (ln(ων) - ψ(ων)) = D / 2</c>. The means do not depend on it.
/// </remarks>
internal static class GammaLikelihood
{
    /// <summary>Gets the log likelihood at the best shape, or at a shape of one for an exponential model.</summary>
    internal static double Maximize(GlmSpec spec, ObservationWeights weights, int[] rows, double deviance)
    {
        var shape = spec.Kind == GlmKind.Exponential ? 1 : FindShape(weights, rows, deviance);
        if (double.IsInfinity(shape))
        {
            return double.PositiveInfinity;
        }

        // Stirling's formula for the gamma function cancels the large terms.
        var values = ((GaussianResponse)spec.Response).Values;
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        foreach (var row in rows)
        {
            var (frequency, precision) = GetWeights(weights, row);
            var own = precision * shape;
            sum.Add(frequency * (0.5 * Math.Log(own) - NormalFunctions.LogSqrtTwoPi - GammaFunctions.StirlingError(own)
                - Math.Log(values[row])));
        }

        sum.Add(-0.5 * shape * deviance);
        return sum.GetSum();
    }

    private static double FindShape(ObservationWeights weights, int[] rows, double deviance)
    {
        var observations = 0.0;
        foreach (var row in rows)
        {
            observations += GetWeights(weights, row).Frequency;
        }

        // The digamma error is between 1 / 2z and 1 / z, so the shape is between one and two times this unit.
        var unit = observations / deviance;
        if (!double.IsFinite(unit))
        {
            return double.PositiveInfinity;
        }

        var root = RootFinding.Brent(multiple =>
        {
            var sum = 0.0;
            foreach (var row in rows)
            {
                var (frequency, precision) = GetWeights(weights, row);
                sum += frequency * precision * GammaFunctions.DigammaError(precision * multiple * unit);
            }

            return 2 * sum / deviance - 1;
        }, 0.5, 3);
        return root.X * unit;
    }

    private static (double Frequency, double Precision) GetWeights(ObservationWeights weights, int row) =>
        (weights.Frequencies.IsEmpty ? 1 : weights.Frequencies[row], weights.Precisions.IsEmpty ? 1 : weights.Precisions[row]);
}
