// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// Both labels occur. Use exact sums so that subtracting one class from the total cannot lose the other.
internal readonly struct BinaryWeights
{
    internal BinaryWeights(ReadOnlySpan<double> targets, ReadOnlySpan<double> weights)
    {
        double positive, negative;
        if (weights.IsEmpty)
        {
            Values = [];
            positive = BinaryTargets.CountPositive(targets);
            negative = targets.Length - positive;
            PositiveShare = positive / targets.Length;
            InitialLogOdds = LogOdds.FromCounts(positive, negative);
        }
        else
        {
            // Scale the loss and its penalty together. An even exponent also scales the square root of the penalty
            // exactly. Limit the upward shift so that even the largest penalty has a finite scaled root.
            Exponent = Math.Max(-1020, Math.ILogB(TensorPrimitives.Max(weights)) & ~1);
            Values = new double[weights.Length];
            RowWeights.ScaleB(weights, -Exponent, Values);
            var total = ExactDotProduct.Sum(weights, CancellationToken.None);
            var positives = ExactDotProduct.Compute(weights, targets);
            PositiveShare = positives.GetSum(total);
            var (p, pe) = positives.GetNormalizedSum();
            positives.Multiply(-1);
            total.Add(positives);
            var (n, ne) = total.GetNormalizedSum();
            positive = Math.ScaleB(p, pe - Exponent);
            negative = Math.ScaleB(n, ne - Exponent);

            // Even if the smaller share rounds to zero, its log odds are finite.
            InitialLogOdds = double.IsFinite(Math.Max(positive, negative) / Math.Min(positive, negative))
                ? LogOdds.FromCounts(positive, negative)
                : Math.Log(p / n) + (pe - ne) * Math.Log(2);
        }

        Total = positive + negative;
        // Square root of Σ weight × p (1 − p) at the initial, constant probability. Keep the intercept scale finite.
        CurvatureRoot = Math.Sqrt(Math.Max(double.Epsilon, positive * negative / Total));
    }

    internal double[] Values { get; }
    internal int Exponent { get; }
    internal double InitialLogOdds { get; }
    internal double Total { get; }
    internal double PositiveShare { get; }
    internal double CurvatureRoot { get; }
}
