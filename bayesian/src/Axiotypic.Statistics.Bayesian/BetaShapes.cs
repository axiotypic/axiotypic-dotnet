// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Converts a mean probability and a concentration to the two inputs of the beta kernels.</summary>
internal static class BetaShapes
{
    // Switch before exp(x) becomes subnormal. Here 1 + exp(x) rounds to 1 and the product can still fit.
    private const double SmallestLogit = -700;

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
        if (!GammaLanes.IsHardwareAccelerated)
        {
            for (var i = 0; i < output.Length; i++)
            {
                output[i] = Scale(logits[logits.Length == 1 ? 0 : i], scales[scales.Length == 1 ? 0 : i]);
            }

            return;
        }

        for (var i = 0; i < output.Length; i += Vector<double>.Count)
        {
            var count = Math.Min(Vector<double>.Count, output.Length - i);
            var x = Lanes.LoadShared(logits, i, count);
            Lanes.Store(Scale(x, Lanes.LoadShared(scales, i, count)), output, i, count);
        }
    }

    internal static void AccumulateDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> logits,
        ReadOnlySpan<double> shapes, Span<double> logitTarget, Span<double> scaleTarget)
    {
        // The slope of k σ(x) is the shape times σ(−x). Multiplying the upstream derivative by k first can overflow when it
        // contains the reciprocal of the small shape.
        if (!GammaLanes.IsHardwareAccelerated)
        {
            for (var i = 0; i < upstream.Length; i++)
            {
                var j = logits.Length == 1 ? 0 : i;
                if (!logitTarget.IsEmpty)
                {
                    logitTarget[j] += upstream[i] * Scale(-logits[j], shapes[i]);
                }

                if (!scaleTarget.IsEmpty)
                {
                    scaleTarget[scaleTarget.Length == 1 ? 0 : i] += Scale(logits[j], upstream[i]);
                }
            }

            return;
        }

        for (var i = 0; i < upstream.Length; i += Vector<double>.Count)
        {
            var count = Math.Min(Vector<double>.Count, upstream.Length - i);
            var x = Lanes.LoadShared(logits, i, count);
            var weights = Lanes.Load(upstream, i, count);
            if (!logitTarget.IsEmpty)
            {
                Lanes.Accumulate(logitTarget, i, count, weights * Scale(-x, Lanes.Load(shapes, i, count)));
            }

            if (!scaleTarget.IsEmpty)
            {
                Lanes.Accumulate(scaleTarget, i, count, Scale(x, weights));
            }
        }
    }

    private static double Scale(double logit, double scale) => logit < SmallestLogit
        ? GammaFunctions.ScaledExp(logit, scale, 1)
        : scale * VariableDraws.Logistic(logit);

    private static Vector<double> Scale(Vector<double> logits, Vector<double> scales)
    {
        // Vector.Exp changes its method for a whole vector if one value in it is extreme. Keep every value in range. Below
        // -2800 every product is zero, and above 700 every probability rounds to one.
        var limit = new Vector<double>(-SmallestLogit);
        var size = Vector.Abs(logits);
        var far = Vector.LessThan(logits, -limit);
        if (Vector.AnyWhereAllBitsSet(far))
        {
            size = Vector.ConditionalSelect(far, size * new Vector<double>(0.25), size);
        }

        var tail = Vector.Exp(-Vector.Min(size, limit));
        var one = Vector<double>.One;
        var share = Vector.ConditionalSelect(Vector.LessThan(logits, Vector<double>.Zero), tail, one) / (one + tail);
        return Vector.AnyWhereAllBitsSet(far)
            ? Vector.ConditionalSelect(far, scales * tail * tail * tail * tail, scales * share)
            : scales * share;
    }
}
