// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Runs the functions of Numerics over the rows of the log gamma and beta operations.</summary>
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
        if (!GammaLanes.IsHardwareAccelerated)
        {
            LogProbabilityByRow(successes, failures, countTerms, alpha, beta, output);
            return;
        }

        var shapes = new ShapeReader(alpha, beta);
        Vector<double> a = default, b = default, term = default;
        Vector<long> ordinary = default;
        for (var i = 0; i < output.Length; i += Vector<double>.Count)
        {
            var count = Math.Min(Vector<double>.Count, output.Length - i);
            if (i == 0 || shapes.Vary)
            {
                ordinary = shapes.Read(i, count, out a, out b);
                term = BetaBinomialLanes.ShapeTerm(a, b);
            }

            var results = BetaBinomialLanes.LogCount(Lanes.Load(successes, i, count), Lanes.Load(failures, i, count),
                a, b, Lanes.Load(countTerms, i, count), term);
            Lanes.Store(results, output, i, count);
            if (Vector.AllWhereAllBitsSet(ordinary))
            {
                continue;
            }

            for (var row = i; row < i + count; row++)
            {
                if (ordinary[row - i] == 0)
                {
                    LogProbabilityByRow(successes.Slice(row, 1), failures.Slice(row, 1), countTerms.Slice(row, 1),
                        alpha.Length == 1 ? alpha : alpha.Slice(row, 1), beta.Length == 1 ? beta : beta.Slice(row, 1),
                        output.Slice(row, 1));
                }
            }
        }
    }

    // Takes every shape, including one that rejects the position.
    private static void LogProbabilityByRow(ReadOnlySpan<double> successes, ReadOnlySpan<double> failures,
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
        if (!GammaLanes.IsHardwareAccelerated)
        {
            AccumulateProbabilityByRow(upstream, successes, failures, alpha, beta, alphaTarget, betaTarget);
            return;
        }

        var shapes = new ShapeReader(alpha, beta);
        Vector<double> a = default, b = default;
        (Vector<double>, Vector<double>, Vector<double>) remainders = default;
        Vector<long> ordinary = default;
        for (var i = 0; i < upstream.Length; i += Vector<double>.Count)
        {
            var count = Math.Min(Vector<double>.Count, upstream.Length - i);
            if (i == 0 || shapes.Vary)
            {
                ordinary = shapes.Read(i, count, out a, out b);
                remainders = BetaBinomialLanes.DigammaRemainders(a, b);
            }

            var (s, f) = (Lanes.Load(successes, i, count), Lanes.Load(failures, i, count));
            var (first, second) = BetaBinomialLanes.CountGradient(s, f, a, b, remainders);

            // A row without trials adds nothing, even if its upstream derivative is infinite.
            var empty = Vector.Equals(s, Vector<double>.Zero) & Vector.Equals(f, Vector<double>.Zero);
            var weights = Vector.ConditionalSelect(empty, Vector<double>.Zero, Lanes.Load(upstream, i, count));
            first *= weights;
            second *= weights;

            // Replace the rows that need the scalar functions before the sums below, which take the rows in order.
            if (!Vector.AllWhereAllBitsSet(ordinary))
            {
                (first, second) = ReplaceByRow(first, second, ordinary, upstream.Slice(i, count),
                    successes.Slice(i, count), failures.Slice(i, count),
                    alpha.Length == 1 ? alpha : alpha.Slice(i, count), beta.Length == 1 ? beta : beta.Slice(i, count));
            }

            AccumulateShapes(i, count, first, second, alphaTarget, betaTarget);
        }
    }

    // Extreme shapes are rare. Kept out of the loop above, this does not slow the other rows.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (Vector<double> First, Vector<double> Second) ReplaceByRow(Vector<double> first,
        Vector<double> second, Vector<long> ordinary, ReadOnlySpan<double> upstream, ReadOnlySpan<double> successes,
        ReadOnlySpan<double> failures, ReadOnlySpan<double> alpha, ReadOnlySpan<double> beta)
    {
        for (var row = 0; row < upstream.Length; row++)
        {
            if (ordinary[row] == 0)
            {
                var (x, y) = (0.0, 0.0);
                AccumulateProbabilityByRow(upstream.Slice(row, 1), successes.Slice(row, 1), failures.Slice(row, 1),
                    alpha.Length == 1 ? alpha : alpha.Slice(row, 1), beta.Length == 1 ? beta : beta.Slice(row, 1),
                    new(ref x), new(ref y));
                first = first.WithElement(row, x);
                second = second.WithElement(row, y);
            }
        }

        return (first, second);
    }

    private static void AccumulateProbabilityByRow(ReadOnlySpan<double> upstream, ReadOnlySpan<double> successes,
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AccumulateShapes(int row, int count, Vector<double> first, Vector<double> second,
        Span<double> alphaTarget, Span<double> betaTarget)
    {
        // If one value supplies both shapes of every row, add both derivatives of a row before those of the next one. They
        // can cancel, and then the sum of one of them over several rows would leave its rounding error.
        if (alphaTarget.Length == 1 && betaTarget.Length == 1)
        {
            for (var lane = 0; lane < count; lane++)
            {
                alphaTarget[0] += first[lane];
                betaTarget[0] += second[lane];
            }

            return;
        }

        if (!alphaTarget.IsEmpty)
        {
            Lanes.Accumulate(alphaTarget, row, count, first);
        }

        if (!betaTarget.IsEmpty)
        {
            Lanes.Accumulate(betaTarget, row, count, second);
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

        // Reads several rows and returns where the vector kernels can take both shapes. The other lanes read 1, and their
        // rows need the scalar functions.
        internal Vector<long> Read(int first, int count, out Vector<double> alpha, out Vector<double> beta)
        {
            alpha = Lanes.LoadShared(_alpha, first, count);
            beta = Lanes.LoadShared(_beta, first, count);
            var ordinary = BetaBinomialLanes.IsOrdinary(alpha, beta);
            alpha = Vector.ConditionalSelect(ordinary, alpha, Vector<double>.One);
            beta = Vector.ConditionalSelect(ordinary, beta, Vector<double>.One);

            // A lane without a row needs nothing else.
            return ordinary | Vector.GreaterThanOrEqual(Vector<long>.Indices, new Vector<long>(count));
        }
    }
}
