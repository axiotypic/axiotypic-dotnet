// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Independent counts of successes whose probability is any expression.</summary>
/// <remarks>
/// For n trials with probability p the mean is n p and the variance is n p (1 − p). Prefer <see cref="FromLogit"/>. A
/// logit has no limits, and it still tells probabilities apart where they are so close to 1 that a double rounds them to 1.
/// </remarks>
public sealed class BinomialLikelihood
{
    private readonly Expr? _logit;

    private BinomialLikelihood(Expr probability, Expr? logit) => (Probability, _logit) = (probability, logit);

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
    /// inverse logit, this uses its log odds and is as accurate as <see cref="FromLogit"/>.
    /// </remarks>
    /// <param name="probability">A probability from 0 to 1. A constant outside that range is an error here.</param>
    public static BinomialLikelihood FromProbability(Expr probability)
    {
        ArgumentNullException.ThrowIfNull(probability);
        if (probability.Operation == Operation.Constant && Array.Exists(probability.Data!, p => p is not (>= 0 and <= 1)))
        {
            throw new ArgumentOutOfRangeException(nameof(probability), "The probability must be between 0 and 1.");
        }

        return new BinomialLikelihood(probability, LogOdds(probability));
    }

    internal Expr Probability { get; }

    internal void Validate(object owner, int count) => DistributionInputs.Validate(owner, count, null, Probability);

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

        return _logit is null
            ? new Expr(Operation.Binomial, rows, Probability, data: [.. hits, .. failures, .. constants])
            : Expr.Constant(constants) + Expr.Constant(hits) * Functions.LogLogistic(_logit)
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
}

/// <summary>Evaluates binomial counts from a probability. The data hold successes, failures and count terms.</summary>
/// <remarks>A probability outside the range 0 to 1 gives NaN and so rejects the position.</remarks>
internal static class BinomialKernels
{
    internal static bool IsProbability(double p) => p is >= 0 and <= 1;

    internal static void LogProbability(ReadOnlySpan<double> data, ReadOnlySpan<double> probability, Span<double> output)
    {
        var rows = output.Length;
        double success = 0, failure = 0;
        for (var i = 0; i < rows; i++)
        {
            if (i < probability.Length)
            {
                var p = probability[i];
                success = IsProbability(p) ? Math.Log(p) : double.NaN;
                // The correction in LogOnePlus divides by 1 − p.
                failure = p == 1 ? double.NegativeInfinity : IsProbability(p) ? CompiledModel.LogOnePlus(-p) : double.NaN;
            }

            // A count of zero adds nothing, even if its log probability is minus infinity.
            output[i] = data[(2 * rows) + i] + (data[i] == 0 ? 0 : data[i] * success)
                + (data[rows + i] == 0 ? 0 : data[rows + i] * failure);
        }
    }

    /// <summary>Adds the derivatives of <see cref="LogProbability"/>. At 0 and 1 they are one-sided.</summary>
    internal static void AccumulateDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> data,
        ReadOnlySpan<double> probability, Span<double> target)
    {
        var rows = upstream.Length;
        for (var i = 0; i < rows; i++)
        {
            var row = probability.Length == 1 ? 0 : i;
            var p = probability[row];
            target[row] += upstream[i] * ((data[i] == 0 ? 0 : data[i] / p)
                - (data[rows + i] == 0 ? 0 : data[rows + i] / (1 - p)));
        }
    }
}
