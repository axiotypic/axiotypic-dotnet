// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Counts successes in a fixed number of trials with the same success probability within each row.</summary>
/// <remarks>
/// Given p, the trials are independent. One trial gives a Bernoulli outcome, either zero or one.
/// For n trials with probability p the mean is n p and the variance is n p (1 − p). If you have the log odds, pass
/// <see cref="Functions.Logistic"/> of them. The counts then use the log odds themselves. These have no limits, and they
/// still tell probabilities apart where they are so close to 1 that a double rounds them to 1. The same holds for the
/// argument of <see cref="Functions.Phi"/>, as in a probit model.
/// </remarks>
public sealed class Binomial : SuccessDistribution
{
    private readonly Expr? _logit;
    private readonly Expr? _probit;
    private readonly Expr? _logProbability;

    /// <summary>Specifies the probability of success, common to all rows or with one value per row.</summary>
    /// <remarks>
    /// The log probability of a count is minus infinity where the probability is exactly 0 and there are successes, or
    /// exactly 1 and there are failures. If the expression leaves the range 0 to 1, a fit rejects the position. An
    /// update or a prediction throws <see cref="ArithmeticException"/>. If the expression is a beta value or a
    /// <see cref="Functions.Logistic"/>, this uses its log odds. If the expression is a <see cref="Functions.Phi"/> or
    /// a <see cref="Functions.Exp"/>, this uses its argument, so a probability too small for a double keeps its
    /// logarithm. All of these also work through <see cref="Functions.Gather"/>. The log odds and the argument of
    /// <see cref="Functions.Phi"/> also work through a complement such as <c>1 - p</c>. Any other calculation on the
    /// result, such as a product with a sensitivity, uses the rounded probability.
    /// </remarks>
    /// <param name="probability">A probability from 0 to 1. A constant outside that range throws.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite or a constant is outside 0 to 1.
    /// </exception>
    /// <exception cref="ArgumentNullException">The probability is a null expression.</exception>
    public Binomial(DistributionInput probability)
        : this(Resolve(probability.AsExpression(nameof(probability))))
    {
    }

    private Binomial((Expr Probability, Expr? Logit, Expr? Probit, Expr? LogProbability) inputs)
        : base(("probability", inputs.Probability)) =>
        (_logit, _probit, _logProbability) = (inputs.Logit, inputs.Probit, inputs.LogProbability);

    // Finds the log odds, the probit or the logarithm that the probability was calculated from, before it rounds.
    private static (Expr Probability, Expr? Logit, Expr? Probit, Expr? LogProbability) Resolve(Expr probability)
    {
        if (probability.Operation == Operation.Constant && Array.Exists(probability.Data!, p => p is not (>= 0 and <= 1)))
        {
            throw new ArgumentOutOfRangeException(nameof(probability), "The probability must be between 0 and 1.");
        }

        var (logit, probit, logarithm) = Functions.ProbabilityInputs(probability);
        var resolved = logit is not null ? Functions.Logistic(logit)
            : probit is not null ? Functions.Phi(probit) : Functions.ValueFromLog(probability, logarithm);
        return (resolved, logit, probit, logarithm);
    }

    internal override string Name => "Binomial";
    internal override Expr Probability => Inputs[0];
    internal override string InputName => "probability";

    internal override Expr LogTerms(BinomialResponse counts)
    {
        var rows = counts.Count;
        var data = new double[checked(3 * rows)];
        for (var i = 0; i < rows; i++)
        {
            data[i] = counts.Successes[i];
            data[rows + i] = counts.Trials[i] - counts.Successes[i];
            data[2 * rows + i] = counts.LogCombinations(i);
        }

        return _logit is not null ? new Expr(Operation.BinomialOfLogit, rows, _logit, data: data)
            : _probit is not null ? new Expr(Operation.BinomialOfProbit, rows, _probit, data: data)
            : _logProbability is not null ? new Expr(Operation.BinomialOfLog, rows, _logProbability, data: data)
            : new Expr(Operation.Binomial, rows, Probability, data: data);
    }

    internal override bool Accepts(ReadOnlySpan<double> inputs) => BinomialKernels.IsProbability(inputs[0]);

    internal override int Draw(ReadOnlySpan<double> inputs, int trials, IRandomSource rng) =>
        rng.NextBinomial(trials, inputs[0]);
}

/// <summary>
/// Evaluates binomial counts from a probability, its logarithm or the log odds.
/// The data hold successes, failures and count terms.
/// </summary>
/// <remarks>A probability outside the range 0 to 1 gives NaN and so rejects the position.</remarks>
internal static class BinomialKernels
{
    // Switch before exp(x) becomes subnormal or exp(-x) overflows. If there are any successes,
    // the failure term is much smaller than a rounding error in their contribution.
    internal const double SmallLogProbability = -700;

    internal static bool IsProbability(double p) => p is >= 0 and <= 1;

    // Both log probabilities subtract log(1 + exp(-|x|)). Compute it once, using the
    // output as scratch. A common logit needs just one exponential and logarithm.
    internal static void LogitTerms(ReadOnlySpan<double> logits, ReadOnlySpan<double> hits,
        ReadOnlySpan<double> failures, ReadOnlySpan<double> constants, Span<double> output)
    {
        var terms = output[..logits.Length];
        VectorFunctions.Tail(logits, terms);
        VectorFunctions.LogOnePlus(terms, terms);
        var common = terms[0];
        for (var i = 0; i < output.Length; i++)
        {
            var x = logits[logits.Length == 1 ? 0 : i];
            var sum = logits.Length == 1 ? common : terms[i];
            output[i] = x < SmallLogProbability && hits[i] == 0 ? SmallFailureTerm(x, failures[i], 1)
                : -x < SmallLogProbability && failures[i] == 0 ? SmallFailureTerm(-x, hits[i], 1)
                : constants[i] + hits[i] * (Math.Min(x, 0) - sum) + failures[i] * (Math.Min(-x, 0) - sum);
        }
    }

    internal static void AccumulateLogitDerivatives(ReadOnlySpan<double> logits, ReadOnlySpan<double> hits,
        ReadOnlySpan<double> failures, ReadOnlySpan<double> upstream, Span<double> target)
    {
        if (logits.Length == 1)
        {
            // Add counts before multiplying by a possibly tiny probability.
            double successes = 0, misses = 0;
            for (var i = 0; i < upstream.Length; i++)
            {
                successes += upstream[i] * hits[i];
                misses += upstream[i] * failures[i];
            }

            target[0] += LogitSlope(logits[0], Math.Exp(-Math.Abs(logits[0])), successes, misses);
            return;
        }

        Span<double> tail = stackalloc double[Math.Min(256, logits.Length)];
        for (var start = 0; start < logits.Length; start += tail.Length)
        {
            var length = Math.Min(tail.Length, logits.Length - start);
            VectorFunctions.Tail(logits.Slice(start, length), tail[..length]);
            for (var j = 0; j < length; j++)
            {
                var i = start + j;
                target[i] += upstream[i] * LogitSlope(logits[i], tail[j], hits[i], failures[i]);
            }
        }
    }

    // h (1 - p) - f p. Evaluate each probability directly as in the reverse pass of LogLogistic.
    private static double LogitSlope(double x, double tail, double hits, double failures)
    {
        if (x < SmallLogProbability && hits == 0)
        {
            return SmallFailureTerm(x, failures, 1);
        }

        if (-x < SmallLogProbability && failures == 0)
        {
            return -SmallFailureTerm(-x, hits, 1);
        }

        var smaller = tail / (1 + tail);
        var larger = 1 / (1 + tail);
        return x > 0 ? hits * smaller - failures * larger : hits * larger - failures * smaller;
    }

    internal static void LogProbability(ReadOnlySpan<double> data, ReadOnlySpan<double> input, bool isLog,
        Span<double> output)
    {
        var rows = output.Length;
        double success = 0, failure = 0;
        for (var i = 0; i < rows; i++)
        {
            if (i < input.Length)
            {
                (success, failure) = isLog ? FromLog(input[i]) : FromProbability(input[i]);
            }

            if (data[i] == 0 && data[rows + i] == 0)
            {
                // A row without trials adds nothing, but still needs a probability.
                output[i] = double.IsNaN(success) ? double.NaN : 0;
                continue;
            }

            if (isLog && success < SmallLogProbability && data[i] == 0)
            {
                output[i] = SmallFailureTerm(success, data[rows + i], 1);
                continue;
            }

            // A count of zero adds nothing, even if its log probability is minus infinity.
            output[i] = data[(2 * rows) + i] + (data[i] == 0 ? 0 : data[i] * success)
                + (data[rows + i] == 0 ? 0 : data[rows + i] * failure);
        }
    }

    /// <summary>Adds the derivatives of <see cref="LogProbability"/>. At 0 and 1 they are one-sided.</summary>
    internal static void AccumulateDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> data,
        ReadOnlySpan<double> input, bool isLog, Span<double> target)
    {
        var rows = upstream.Length;
        for (var i = 0; i < rows; i++)
        {
            if (upstream[i] == 0)
            {
                // A log-sum gives no weight to an impossible count, whose own derivative is infinite.
                continue;
            }

            var row = input.Length == 1 ? 0 : i;
            var x = input[row];
            if (isLog && x < SmallLogProbability && data[i] == 0)
            {
                target[row] += SmallFailureTerm(x, data[rows + i], upstream[i]);
                continue;
            }

            // With x = ln p the derivatives of ln p and ln(1 − p) are 1 and −1 / (1 / p − 1).
            var (success, failure) = isLog ? (1, ExpMinusOne(-x)) : (x, 1 - x);
            var change = upstream[i] * ((data[i] == 0 ? 0 : data[i] / success)
                - (data[rows + i] == 0 ? 0 : data[rows + i] / failure));
            if (!double.IsFinite(change))
            {
                // The slope at a tiny probability overflows, but a small weight can bring it back into range.
                change = (data[i] == 0 ? 0 : upstream[i] * data[i] / success)
                    - (data[rows + i] == 0 ? 0 : upstream[i] * data[rows + i] / failure);
            }

            target[row] += change;
        }
    }

    // For p = exp(x) this small, both ln(1 - p) and its derivative -p / (1 - p) round to -p.
    // Bring in the count and weight before the last multiplication, so the product can still fit.
    private static double SmallFailureTerm(double x, double failures, double weight)
    {
        var root = Math.Exp(x / 2);
        return -weight * (failures * root) * root;
    }

    private static (double Success, double Failure) FromProbability(double p) => p switch
    {
        // The correction in LogOnePlus divides by 1 − p.
        1 => (0, double.NegativeInfinity),
        >= 0 and < 1 => (Math.Log(p), VectorFunctions.LogOnePlus(-p)),
        _ => (double.NaN, double.NaN),
    };

    private static (double Success, double Failure) FromLog(double log)
    {
        if (log < 0)
        {
            return (log, LogOneMinusExp(log));
        }

        // If a probability just above one rounds down to one, match prediction at the boundary.
        return IsProbability(Math.Exp(log)) ? (0, double.NegativeInfinity) : (double.NaN, double.NaN);
    }

    // When p is small, keep p in ln(1 - p). When p is near one, form 1 - p before rounding p.
    internal static double LogOneMinusExp(double x) => x < -Math.Log(2)
        ? VectorFunctions.LogOnePlus(-Math.Exp(x)) : Math.Log(-ExpMinusOne(x));

    // Neither double.ExpM1 nor a plain subtraction keeps the digits of a small x. Here the error of the rounded exponential
    // is in both the difference and its logarithm, and it cancels.
    internal static double ExpMinusOne(double x)
    {
        var exp = Math.Exp(x);
        return Math.Abs(x) > 1 ? exp - 1 : exp == 1 ? x : (exp - 1) * x / Math.Log(exp);
    }
}
