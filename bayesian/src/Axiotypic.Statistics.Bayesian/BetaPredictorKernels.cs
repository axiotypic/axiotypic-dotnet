// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// The log density of a linear predictor x whose probability p has a beta distribution, for the probit and complementary
/// log-log links. It is the log density of the log odds t, plus ln(dt/dx).
/// </summary>
/// <remarks>
/// Far out in a tail t can overflow when the density does not, because a shape multiplies it. From <see cref="FarLogOdds"/>
/// on, the log density of t is a straight line with the slope −b. There these methods apply the shape first.
/// </remarks>
internal static class BetaPredictorKernels
{
    // Here exp(-t) is below 1e-304, so 1 - p has no effect on ln(p).
    private const double FarLogOdds = 700;

    // The predictors where t is a little below that.
    private const double FarCloglog = 6.5;
    private const double FarProbit = 37;

    internal static void LogDensity(Operation operation, ReadOnlySpan<double> x, ReadOnlySpan<double> alpha,
        ReadOnlySpan<double> beta, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            var (a, b) = (alpha[i], beta[i]);
            var term = BetaDensity.ShapeTerm(a, b);
            output[i] = operation == Operation.BetaCloglog ? Cloglog(x[i], a, b, term)
                : x[i] < 0 ? Probit(-x[i], b, a, term) : Probit(x[i], a, b, term);
        }
    }

    internal static void AccumulateDerivatives(Operation operation, ReadOnlySpan<double> upstream, ReadOnlySpan<double> x,
        ReadOnlySpan<double> alpha, ReadOnlySpan<double> beta, Span<double> target)
    {
        for (var i = 0; i < target.Length; i++)
        {
            var (a, b) = (alpha[i], beta[i]);
            target[i] += upstream[i] * (operation == Operation.BetaCloglog ? CloglogSlope(x[i], a, b)
                : x[i] < 0 ? -ProbitSlope(-x[i], b, a) : ProbitSlope(x[i], a, b));
        }
    }

    // With r = exp(x), t = r + ln(p) and dt/dx = r / p. Far out ln(p) is zero.
    private static double Cloglog(double x, double a, double b, double term)
    {
        if (x > FarCloglog)
        {
            return BetaDensity.LogAtLogit(FarLogOdds, a, b, term) + ((b * FarLogOdds) - WeightedRate(x, b)) + x;
        }

        var rate = Math.Exp(x);
        var success = CloglogKernels.LogSuccess(x, rate);
        return BetaDensity.LogAtLogit(success + rate, a, b, term) + (x - success);
    }

    private static double CloglogSlope(double x, double a, double b)
    {
        if (x > FarCloglog)
        {
            return 1 - WeightedRate(x, b);
        }

        var rate = Math.Exp(x);
        var success = CloglogKernels.LogSuccess(x, rate);
        return (LogOddsSlope(success + rate, a, b) * Math.Exp(x - success)) + (1 - CloglogKernels.LogSlope(x, rate));
    }

    // The two tails have the same shape, so x is not negative here. With h = x² / 2, the probability above x is
    // exp(-h) S(x). Then t = ln(p) + h - ln(S) and ln(dt/dx) = -ln(p) - ln(S √(2π)). Far out ln(p) is zero.
    private static double Probit(double x, double a, double b, double term)
    {
        if (x > FarProbit)
        {
            return BetaDensity.LogAtLogit(FarLogOdds, a, b, term) + ((b * FarLogOdds) - (0.5 * b * x * x))
                + ((b - 1) * Math.Log(NormalFunctions.ScaledTail(x))) - NormalFunctions.LogSqrtTwoPi;
        }

        var (below, above) = (NormalKernels.LogProbability(x), NormalKernels.LogProbability(-x));
        return BetaDensity.LogAtLogit(below - above, a, b, term)
            + (-(0.5 * x * x) - NormalFunctions.LogSqrtTwoPi - below - above);
    }

    private static double ProbitSlope(double x, double a, double b)
    {
        // The slope of ln(1 - p) is minus this, which is close to x far out.
        var above = NormalKernels.LogSlope(-x);
        if (x > FarProbit)
        {
            return -(b * x) - ((b - 1) * (above - x));
        }

        var below = NormalKernels.LogSlope(x);
        var (success, failure) = (NormalKernels.LogProbability(x), NormalKernels.LogProbability(-x));
        return (LogOddsSlope(success - failure, a, b) * (below + above)) + (above - x - below);
    }

    private static double LogOddsSlope(double logOdds, double a, double b) =>
        BetaDensity.LogitGradient(logOdds, a, b, default).Logit;

    // Gets b exp(x). The exponential can overflow when the product does not, so multiply by its square root twice.
    private static double WeightedRate(double x, double b)
    {
        var root = Math.Exp(0.5 * x);
        return root * b * root;
    }
}
