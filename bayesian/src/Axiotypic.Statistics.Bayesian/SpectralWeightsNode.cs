// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

// The weight of each basis function, from an operand that holds the length scale and then the variance. Every weight
// needs both, so the rows cannot be divided among blocks.
internal sealed class SpectralWeightsNode(HilbertSpaceBasis basis)
{
    // The reverse pass writes the weights again and their two derivatives.
    internal int WorkspaceLength { get; } = checked(3 * basis.Count);

    // A parameter outside the domain gives NaN, which rejects the position.
    internal void Forward(ReadOnlySpan<double> parameters, Span<double> weights)
    {
        if (IsValid(parameters))
        {
            basis.Weights(parameters[0], parameters[1], weights);
        }
        else
        {
            weights.Fill(double.NaN);
        }
    }

    internal void Reverse(ReadOnlySpan<double> parameters, ReadOnlySpan<double> upstream, Span<double> scratch,
        Span<double> target)
    {
        var count = basis.Count;
        var byLengthScale = scratch.Slice(count, count);
        var byVariance = scratch.Slice(2 * count, count);

        // A weight is proportional to the root of the variance. At a variance of one no derivative leaves the double range.
        // Scale each sum afterward, so that an overflow reaches only its own parameter, which can be fixed.
        basis.Weights(parameters[0], 1, scratch[..count], byLengthScale, byVariance);
        var (lengthScaleSum, varianceSum) = (0.0, 0.0);

        // Add in order. The order in a vectorized sum can depend on the address of the data, and so can its rounding.
        for (var j = 0; j < count; j++)
        {
            lengthScaleSum += upstream[j] * byLengthScale[j];
            varianceSum += upstream[j] * byVariance[j];
        }

        var root = Math.Sqrt(parameters[1]);
        target[0] += lengthScaleSum * root;
        target[1] += varianceSum / root;
    }

    private static bool IsValid(ReadOnlySpan<double> parameters) =>
        parameters[0] > 0 && parameters[1] > 0 && double.IsFinite(parameters[0]) && double.IsFinite(parameters[1]);
}
