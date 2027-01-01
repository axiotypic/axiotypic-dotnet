// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

// Combines the scores of separate models with two labels, one for each class.
internal static class OneVersusRest
{
    /// <summary>Replaces the log odds of one row with pₖ / Σ pⱼ, where pₖ = 1 / (1 + exp(−sₖ)).</summary>
    /// <remarks>The logarithm of each pₖ is finite wherever the log odds are, even if pₖ itself rounds to 0. No log
    /// odds may be NaN. If all of them are negative infinity, each class gets the same probability.</remarks>
    internal static void ToProbabilities(Span<double> logOdds)
    {
        foreach (ref var value in logOdds)
        {
            // Both forms are −log(1 + exp(−s)). Each one keeps its exponential at 1 or below.
            value = value >= 0 ? -double.LogP1(Math.Exp(-value)) : value - double.LogP1(Math.Exp(value));
        }

        if (TensorPrimitives.Max<double>(logOdds) == double.NegativeInfinity)
        {
            logOdds.Fill(1.0 / logOdds.Length);
            return;
        }

        Softmax.ToProbabilities(logOdds);
    }
}
