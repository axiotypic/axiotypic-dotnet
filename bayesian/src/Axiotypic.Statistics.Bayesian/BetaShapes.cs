// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Converts a mean probability and a concentration to the two inputs of the beta kernels.</summary>
internal static class BetaShapes
{
    internal static Expr[] FromMeanAndConcentration(Expr mean, Expr concentration)
    {
        if (mean.Operation == Operation.Constant && Array.Exists(mean.Data!, m => m is not (> 0 and < 1)))
        {
            throw new ArgumentOutOfRangeException(nameof(mean), "The mean must be strictly between 0 and 1.");
        }

        DistributionInputs.CheckPositive(concentration, nameof(concentration));
        if (mean.Length != 1 && concentration.Length != 1 && mean.Length != concentration.Length)
        {
            throw new ArgumentException("The vectors must have the same length.", nameof(concentration));
        }

        var resolved = Functions.ResolveProbability(mean);
        if (resolved.Operation == Operation.Logistic)
        {
            var logit = resolved.Left!;
            // Compute each tail from its own log odds. Subtracting the larger probability from one can give zero.
            return [Expr.Binary(Operation.BetaShapeFromLogit, logit, concentration),
                Expr.Binary(Operation.BetaShapeFromLogit, -logit, concentration)];
        }

        if (resolved.Operation is Operation.InverseCloglog or Operation.CloglogSurvival)
        {
            var success = Expr.Binary(Operation.BetaShapeFromCloglog, resolved.Left!, concentration);
            var failure = Expr.Binary(Operation.BetaShapeFromCloglogSurvival, resolved.Left!, concentration);
            return resolved.Operation == Operation.InverseCloglog ? [success, failure] : [failure, success];
        }

        if (resolved.Operation == Operation.Phi)
        {
            return [resolved * concentration, Functions.ResolveProbability(1 - mean) * concentration];
        }

        if (mean.Operation != Operation.Constant || concentration.Operation != Operation.Constant)
        {
            return [mean * concentration, (1 - mean) * concentration];
        }

        var length = Math.Max(mean.Length, concentration.Length);
        var alpha = new double[length];
        var beta = new double[length];
        for (var i = 0; i < length; i++)
        {
            var m = mean.Data![mean.Length == 1 ? 0 : i];
            var k = concentration.Data![concentration.Length == 1 ? 0 : i];
            alpha[i] = m * k;
            beta[i] = (1 - m) * k;
            if (alpha[i] == 0 || beta[i] == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(concentration), "A beta shape rounds to zero.");
            }
        }

        return [new Expr(Operation.Constant, length, data: alpha), new Expr(Operation.Constant, length, data: beta)];
    }

    internal static void FromLogit(ReadOnlySpan<double> logits, ReadOnlySpan<double> scales, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            output[i] = Scale(logits[logits.Length == 1 ? 0 : i], scales[scales.Length == 1 ? 0 : i]);
        }
    }

    internal static void AccumulateDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> logits,
        ReadOnlySpan<double> shapes, Span<double> logitTarget, Span<double> scaleTarget)
    {
        for (var i = 0; i < upstream.Length; i++)
        {
            var j = logits.Length == 1 ? 0 : i;
            if (!logitTarget.IsEmpty)
            {
                // The slope of k σ(x) is the shape times σ(−x). Multiplying the upstream derivative by k first
                // can overflow when it contains the reciprocal of the small shape.
                logitTarget[j] += upstream[i] * Scale(-logits[j], shapes[i]);
            }

            if (!scaleTarget.IsEmpty)
            {
                scaleTarget[scaleTarget.Length == 1 ? 0 : i] += Scale(logits[j], upstream[i]);
            }
        }
    }

    // Switch before exp(x) becomes subnormal. Here 1 + exp(x) rounds to 1 and the product can still fit.
    private static double Scale(double logit, double scale) => logit < -700
        ? GammaFunctions.ScaledExp(logit, scale, 1)
        : scale * VariableDraws.Logistic(logit);
}
