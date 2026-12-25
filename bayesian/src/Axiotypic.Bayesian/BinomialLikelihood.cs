// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Independent counts of successes whose probability is any expression.</summary>
/// <remarks>
/// For n trials with probability p the mean is n p and the variance is n p (1 − p). Prefer <see cref="FromLogit"/>. A
/// logit has no limits, and it still tells probabilities apart where they are so close to 1 that a double rounds them to 1.
/// </remarks>
public sealed class BinomialLikelihood : CountDistribution
{
    private readonly Expr? _logit;
    private readonly Expr? _logProbability;

    private BinomialLikelihood(Expr probability, Expr? logit = null, Expr? logProbability = null) =>
        (Probability, _logit, _logProbability) = (probability, logit, logProbability);

    /// <summary>Specifies the log odds ln(p / (1 − p)), common to all rows or with one value per row.</summary>
    /// <param name="logit">Any finite value.</param>
    public static BinomialLikelihood FromLogit(Expr logit)
    {
        ArgumentNullException.ThrowIfNull(logit);
        return new BinomialLikelihood(Functions.Logistic(logit), logit);
    }

    /// <summary>Specifies the probability of success, common to all rows or with one value per row.</summary>
    /// <remarks>
    /// The log probability of a count is minus infinity where the probability is exactly 0 and there are successes, or
    /// exactly 1 and there are failures. If the expression leaves the range 0 to 1, a fit rejects the position. An
    /// update or a prediction throws <see cref="ArithmeticException"/>. If the expression is a beta value or an
    /// inverse logit, this uses its log odds and is as accurate as <see cref="FromLogit"/>. If the expression is
    /// <see cref="Functions.Exp"/>, this uses its argument, so a probability too small for a double keeps its logarithm.
    /// </remarks>
    /// <param name="probability">A probability from 0 to 1. A constant outside that range is an error here.</param>
    public static BinomialLikelihood FromProbability(Expr probability)
    {
        ArgumentNullException.ThrowIfNull(probability);
        if (probability.Operation == Operation.Constant && Array.Exists(probability.Data!, p => p is not (>= 0 and <= 1)))
        {
            throw new ArgumentOutOfRangeException(nameof(probability), "The probability must be between 0 and 1.");
        }

        var (logit, logarithm) = Functions.ProbabilityInputs(probability);
        return logit is null ? new BinomialLikelihood(probability, logProbability: logarithm) : FromLogit(logit);
    }

    internal override string Name => "Binomial";
    internal Expr Probability { get; }

    internal void Validate(object owner, int count, string parameter) =>
        DistributionInputs.Validate(owner, count, null, parameter, ("probability", Probability));

    internal Expr LogTerms(BinomialResponse counts)
    {
        var rows = counts.Count;
        var hits = new double[rows];
        var failures = new double[rows];
        var constants = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            hits[i] = counts.Successes[i];
            failures[i] = counts.Trials[i] - counts.Successes[i];
            constants[i] = counts.LogCombinations(i);
        }

        if (_logit is null)
        {
            double[] data = [.. hits, .. failures, .. constants];
            return _logProbability is null
                ? new Expr(Operation.Binomial, rows, Probability, data: data)
                : new Expr(Operation.BinomialOfLog, rows, _logProbability, data: data);
        }

        return Expr.Constant(constants) + Expr.Constant(hits) * Functions.LogLogistic(_logit)
            + Expr.Constant(failures) * Functions.Log1mLogistic(_logit);
    }
}

/// <summary>
/// Evaluates binomial counts from a probability or its logarithm. The data hold successes, failures and count terms.
/// </summary>
/// <remarks>A probability outside the range 0 to 1 gives NaN and so rejects the position.</remarks>
internal static class BinomialKernels
{
    // Switch before exp(x) becomes subnormal or exp(-x) overflows. If there are any successes,
    // the failure term is much smaller than a rounding error in their contribution.
    private const double SmallLogProbability = -700;

    internal static bool IsProbability(double p) => p is >= 0 and <= 1;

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
        >= 0 and < 1 => (Math.Log(p), CompiledModel.LogOnePlus(-p)),
        _ => (double.NaN, double.NaN),
    };

    private static (double Success, double Failure) FromLog(double log)
    {
        // If a probability just above one rounds down to one, match prediction at the boundary.
        var p = Math.Exp(log);
        return !IsProbability(p) ? (double.NaN, double.NaN)
            : log >= 0 ? (0, double.NegativeInfinity)
            : (log, p < 0.5 ? CompiledModel.LogOnePlus(-p) : Math.Log(-ExpMinusOne(log)));
    }

    // Neither double.ExpM1 nor a plain subtraction keeps the digits of a small x. Here the error of the rounded exponential
    // is in both the difference and its logarithm, and it cancels.
    internal static double ExpMinusOne(double x)
    {
        var exp = Math.Exp(x);
        return Math.Abs(x) > 1 ? exp - 1 : exp == 1 ? x : (exp - 1) * x / Math.Log(exp);
    }
}
