// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Runs the scalar functions of Numerics over the rows of the log gamma and beta operations.</summary>
/// <remarks>A shape that is not positive, or a sum of shapes that overflows, gives NaN and so rejects the position.</remarks>
internal static class BetaKernels
{
    internal static double CountTerm(double successes, double failures) => BetaDensity.CountTerm(successes, failures);

    internal static double ValueTerm(double value) => BetaDensity.ValueTerm(value);

    internal static void LogGamma(ReadOnlySpan<double> x, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            output[i] = GammaFunctions.LogGamma(x[i]);
        }
    }

    internal static void AccumulateLogGammaDerivative(Span<double> target, ReadOnlySpan<double> upstream,
        ReadOnlySpan<double> x)
    {
        for (var i = 0; i < target.Length; i++)
        {
            if (upstream[i] != 0)
            {
                // ψ(x) = ψ(x + 1) − 1/x. For subnormal x the first term rounds away, and 1/x alone can overflow.
                target[i] += x[i] < DoubleConstants.SmallestNormal
                    ? -upstream[i] / x[i] : upstream[i] * GammaFunctions.Digamma(x[i]);
            }
        }
    }

    /// <summary>Writes the log density of each logit, including the change of variables.</summary>
    internal static void LogDensity(ReadOnlySpan<double> logits, ReadOnlySpan<double> alpha, ReadOnlySpan<double> beta,
        Span<double> output)
    {
        var shapes = new ShapeReader(alpha, beta);
        var term = 0.0;
        for (var i = 0; i < output.Length; i++)
        {
            if (!shapes.Read(i, out var a, out var b))
            {
                output[i] = double.NaN;
                continue;
            }

            if (i == 0 || shapes.Vary)
            {
                term = BetaDensity.ShapeTerm(a, b);
            }

            output[i] = BetaDensity.LogAtLogit(logits[i], a, b, term);
        }
    }

    /// <summary>Adds the derivatives of <see cref="LogDensity"/>. An empty target needs none.</summary>
    internal static void AccumulateDensityDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> logits,
        ReadOnlySpan<double> alpha, ReadOnlySpan<double> beta, Span<double> logitTarget, Span<double> alphaTarget,
        Span<double> betaTarget)
    {
        var shapes = new ShapeReader(alpha, beta);
        var remainders = default((double, double, double));
        for (var i = 0; i < upstream.Length; i++)
        {
            shapes.Read(i, out var a, out var b);
            if (!alphaTarget.IsEmpty && (i == 0 || shapes.Vary))
            {
                remainders = BetaDensity.DigammaRemainders(a, b);
            }

            var (logit, first, second) = BetaDensity.LogitGradient(logits[i], a, b, remainders);
            if (!logitTarget.IsEmpty)
            {
                logitTarget[i] += upstream[i] * logit;
            }

            if (!alphaTarget.IsEmpty)
            {
                alphaTarget[alpha.Length == 1 ? 0 : i] += upstream[i] * first;
                betaTarget[beta.Length == 1 ? 0 : i] += upstream[i] * second;
            }
        }
    }

    /// <summary>Writes the log density of each value between 0 and 1.</summary>
    internal static void LogDataDensity(ReadOnlySpan<double> data, ReadOnlySpan<double> dataTerms,
        ReadOnlySpan<double> alpha, ReadOnlySpan<double> beta, Span<double> output)
    {
        var shapes = new ShapeReader(alpha, beta);
        var term = 0.0;
        for (var i = 0; i < output.Length; i++)
        {
            if (!shapes.Read(i, out var a, out var b))
            {
                output[i] = double.NaN;
                continue;
            }

            if (i == 0 || shapes.Vary)
            {
                term = BetaDensity.ShapeTerm(a, b);
            }

            output[i] = BetaDensity.LogAtValue(data[i], a, b, dataTerms[i], term);
        }
    }

    /// <summary>Adds the derivatives of <see cref="LogDataDensity"/>. An empty target needs none.</summary>
    internal static void AccumulateDataDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> data,
        ReadOnlySpan<double> alpha, ReadOnlySpan<double> beta, Span<double> alphaTarget, Span<double> betaTarget)
    {
        var shapes = new ShapeReader(alpha, beta);
        var remainders = default((double, double, double));
        for (var i = 0; i < upstream.Length; i++)
        {
            shapes.Read(i, out var a, out var b);
            if (i == 0 || shapes.Vary)
            {
                remainders = BetaDensity.DigammaRemainders(a, b);
            }

            var (first, second) = BetaDensity.ValueGradient(data[i], a, b, remainders);
            AccumulateShapes(i, upstream[i], first, second, alpha, beta, alphaTarget, betaTarget);
        }
    }

    /// <summary>Writes the log probability of each count.</summary>
    internal static void LogProbability(ReadOnlySpan<double> successes, ReadOnlySpan<double> failures,
        ReadOnlySpan<double> countTerms, ReadOnlySpan<double> alpha, ReadOnlySpan<double> beta, Span<double> output)
    {
        var shapes = new ShapeReader(alpha, beta);
        var term = 0.0;
        for (var i = 0; i < output.Length; i++)
        {
            if (!shapes.Read(i, out var a, out var b))
            {
                output[i] = double.NaN;
                continue;
            }

            if (i == 0 || shapes.Vary)
            {
                term = BetaDensity.ShapeTerm(a, b);
            }

            // Without trials the terms cancel, but only up to rounding. For a count that is almost certain, rounding can
            // leave a value just above zero, which no log probability has.
            output[i] = successes[i] == 0 && failures[i] == 0 ? 0
                : Math.Min(0, BetaDensity.LogCount(successes[i], failures[i], a, b, countTerms[i], term));
        }
    }

    /// <summary>Adds the derivatives of <see cref="LogProbability"/>. An empty target needs none.</summary>
    internal static void AccumulateProbabilityDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> successes,
        ReadOnlySpan<double> failures, ReadOnlySpan<double> alpha, ReadOnlySpan<double> beta, Span<double> alphaTarget,
        Span<double> betaTarget)
    {
        var shapes = new ShapeReader(alpha, beta);
        var remainders = default((double, double, double));
        for (var i = 0; i < upstream.Length; i++)
        {
            shapes.Read(i, out var a, out var b);
            if (i == 0 || shapes.Vary)
            {
                remainders = BetaDensity.DigammaRemainders(a, b);
            }

            if (successes[i] == 0 && failures[i] == 0)
            {
                continue;
            }

            var (first, second) = BetaDensity.CountGradient(successes[i], failures[i], a, b, remainders);
            AccumulateShapes(i, upstream[i], first, second, alpha, beta, alphaTarget, betaTarget);
        }
    }

    // Both targets are the same storage when one expression supplies both shapes.
    private static void AccumulateShapes(int row, double upstream, double first, double second, ReadOnlySpan<double> alpha,
        ReadOnlySpan<double> beta, Span<double> alphaTarget, Span<double> betaTarget)
    {
        if (!alphaTarget.IsEmpty)
        {
            alphaTarget[alpha.Length == 1 ? 0 : row] += upstream * first;
        }

        if (!betaTarget.IsEmpty)
        {
            betaTarget[beta.Length == 1 ? 0 : row] += upstream * second;
        }
    }

    // Each shape has one value for all rows or one per row.
    private readonly ref struct ShapeReader(ReadOnlySpan<double> alpha, ReadOnlySpan<double> beta)
    {
        private readonly ReadOnlySpan<double> _alpha = alpha;
        private readonly ReadOnlySpan<double> _beta = beta;

        internal bool Vary => _alpha.Length != 1 || _beta.Length != 1;

        internal bool Read(int row, out double alpha, out double beta)
        {
            alpha = _alpha[_alpha.Length == 1 ? 0 : row];
            beta = _beta[_beta.Length == 1 ? 0 : row];
            return alpha > 0 && beta > 0 && double.IsFinite(alpha + beta);
        }
    }
}
