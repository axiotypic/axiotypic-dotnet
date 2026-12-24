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

        return LogOdds(probability) is { } logit
            ? FromLogit(logit)
            : new BinomialLikelihood(probability, logProbability: Logarithm(probability));
    }

    /// <summary>Returns the log probability of each count as an expression, with every constant.</summary>
    /// <remarks>
    /// Use this to build a density of your own, for example of counts that can come from one of two distributions. These
    /// are the terms that <c>Observe</c> adds up. This method adds nothing to a model. Pass a scalar result to
    /// <see cref="Model.AddLogDensity"/>. A single count can also have a probability with many values. The result then has
    /// the log probability of that count for each of them.
    /// </remarks>
    /// <param name="counts">
    /// One or more counts. Their number must match the probabilities, unless one of the two is single.
    /// </param>
    /// <returns>One log probability for each count, or for each value of the probability if there is one count.</returns>
    /// <exception cref="ArgumentException">A count is missing, or the number of counts does not match.</exception>
    public Expr LogProbability(BinomialResponse counts) => LogTerms(CountsFor(counts, Probability));

    internal override string Name => "Binomial";
    internal Expr Probability { get; }

    internal void Validate(object owner, int count, string parameter) =>
        DistributionInputs.Validate(owner, count, null, parameter, Probability);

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
            var groups = DistributionInputs.GroupsOf(rows, Probability);
            return _logProbability is null
                ? new Expr(Operation.Binomial, rows, Probability, data: data, dimension: groups)
                : new Expr(Operation.BinomialOfLog, rows, _logProbability, data: data, dimension: groups);
        }

        return Expr.Constant(constants) + Expr.Constant(hits) * Functions.LogLogistic(_logit)
            + Expr.Constant(failures) * Functions.Log1mLogistic(_logit);
    }

    // Finds the log odds behind an inverse logit, its complement or a lookup of either.
    private static Expr? LogOdds(Expr probability) => probability.Operation switch
    {
        Operation.Logistic => probability.Left,
        Operation.Subtract when probability.Left is { Operation: Operation.Constant, Data: [1.0] }
            && LogOdds(probability.Right!) is { } logit => -logit,
        Operation.Gather when LogOdds(probability.Left!) is { } logit => Functions.Gather(logit, probability.Indices),
        _ => null,
    };

    // Finds the argument of an exponential or of a lookup of one.
    private static Expr? Logarithm(Expr probability) => probability.Operation switch
    {
        Operation.Exp => probability.Left,
        Operation.Gather when Logarithm(probability.Left!) is { } log => Functions.Gather(log, probability.Indices),
        _ => null,
    };
}

/// <summary>
/// Evaluates binomial counts from a probability or its logarithm. The data hold successes, failures and count terms.
/// </summary>
/// <remarks>A probability outside the range 0 to 1 gives NaN and so rejects the position.</remarks>
internal static class BinomialKernels
{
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

    private static (double Success, double Failure) FromProbability(double p) => p switch
    {
        // The correction in LogOnePlus divides by 1 − p.
        1 => (0, double.NegativeInfinity),
        >= 0 and < 1 => (Math.Log(p), CompiledModel.LogOnePlus(-p)),
        _ => (double.NaN, double.NaN),
    };

    private static (double Success, double Failure) FromLog(double log)
    {
        // The limits are those of the rounded probability, which a prediction uses.
        var p = Math.Exp(log);
        return !IsProbability(p) ? (double.NaN, double.NaN)
            : log >= 0 ? (log, double.NegativeInfinity)
            : (log, p < 0.5 ? CompiledModel.LogOnePlus(-p) : Math.Log(-ExpMinusOne(log)));
    }

    // Neither double.ExpM1 nor a plain subtraction keeps the digits of a small x. Here the error of the rounded exponential
    // is in both the difference and its logarithm, and it cancels.
    private static double ExpMinusOne(double x)
    {
        var exp = Math.Exp(x);
        return Math.Abs(x) > 1 ? exp - 1 : exp == 1 ? x : (exp - 1) * x / Math.Log(exp);
    }
}
