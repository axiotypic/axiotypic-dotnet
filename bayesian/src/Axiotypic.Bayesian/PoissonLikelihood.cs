// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Independent counts of events whose rate is any expression.</summary>
/// <remarks>
/// The rate is the expected count of a row, and also its variance. If the rows cover different lengths of time, multiply
/// a rate per unit of time by the time of each row, or add the logarithm of that time to the log rate. Prefer
/// <see cref="FromLogRate"/> where you have the logarithm. It has no limits, and it still tells rates apart where they
/// are so small that a double rounds them to 0.
/// </remarks>
public sealed class PoissonLikelihood : CountDistribution
{
    // Near its peak, the formula of a regression subtracts numbers of about y ln y. Three roundings of 2⁻⁵³ each give an
    // error of 3e-11 for this count y. A larger count would lose more, so it uses the other formula. The largest count of
    // the response decides for all its rows, so that the choice does not depend on how rows are divided into blocks.
    private const int LargestDirectCount = 10_000;

    private readonly Expr? _logRate;

    private PoissonLikelihood(Expr rate, Expr? logRate = null) => (Rate, _logRate) = (rate, logRate);

    /// <summary>Specifies the natural logarithm of the rate, common to all rows or with one value per row.</summary>
    /// <remarks>
    /// Above about 709.78 the rate is too large for a double. A fit then rejects the position, and an update gives the draw
    /// a weight of zero. A prediction throws <see cref="ArithmeticException"/>.
    /// </remarks>
    /// <param name="logRate">Any finite value.</param>
    public static PoissonLikelihood FromLogRate(Expr logRate)
    {
        ArgumentNullException.ThrowIfNull(logRate);
        return new PoissonLikelihood(Functions.Exp(logRate), logRate);
    }

    /// <summary>Specifies the rate, common to all rows or with one value per row.</summary>
    /// <remarks>
    /// The log probability of a count is minus infinity where the rate is exactly 0 and the count is not. If the
    /// expression gives a negative value, a fit rejects the position. An update or a prediction throws
    /// <see cref="ArithmeticException"/>. If the expression is <see cref="Functions.Exp"/>, this uses its argument and is
    /// the same as <see cref="FromLogRate"/>.
    /// </remarks>
    /// <param name="rate">A rate of 0 or more. A negative constant is an error here.</param>
    public static PoissonLikelihood FromRate(Expr rate)
    {
        ArgumentNullException.ThrowIfNull(rate);
        if (rate.Operation == Operation.Constant && Array.Exists(rate.Data!, r => !PoissonKernels.IsRate(r)))
        {
            throw new ArgumentOutOfRangeException(nameof(rate), "The rate must be 0 or more.");
        }

        return Logarithm(rate) is { } logRate ? FromLogRate(logRate) : new PoissonLikelihood(rate);
    }

    internal override string Name => "Poisson";
    internal Expr Rate { get; }

    internal void Validate(object owner, int count, string parameter) =>
        DistributionInputs.Validate(owner, count, null, parameter, Rate);

    internal Expr LogTerms(PoissonResponse counts)
    {
        if (_logRate is not null && !counts.Counts.ContainsAnyExceptInRange(0, LargestDirectCount))
        {
            return RegressionTerms(_logRate, counts);
        }

        // The counts, then the log probability of each count at a rate equal to it.
        var rows = counts.Count;
        var data = new double[checked(2 * rows)];
        for (var i = 0; i < rows; i++)
        {
            data[i] = counts.Counts[i];
            data[rows + i] = counts.SaturatedLogLikelihood(i);
        }

        return _logRate is null
            ? new Expr(Operation.Poisson, rows, Rate, data: data)
            : new Expr(Operation.PoissonOfLog, rows, _logRate, data: data);
    }

    /// <summary>Returns the log probabilities as a regression computes them.</summary>
    /// <remarks>
    /// The terms for a count y near the rate have a size of about y ln y and nearly cancel. The error can be up to about 1e-5 for
    /// the largest counts. A regression keeps this formula for every count, so that its results do not change.
    /// </remarks>
    internal static Expr RegressionTerms(Expr logRate, PoissonResponse counts)
    {
        var y = new double[counts.Count];
        var factorials = new double[counts.Count];
        for (var i = 0; i < y.Length; i++)
        {
            y[i] = counts.Counts[i];
            factorials[i] = counts.LogFactorial(i);
        }

        return Expr.Constant(y) * logRate - Functions.Exp(logRate) - Expr.Constant(factorials);
    }
}

/// <summary>Evaluates Poisson counts from a rate or its logarithm.</summary>
/// <remarks>A negative rate gives NaN and so rejects the position. A row reads only its own data.</remarks>
internal static class PoissonKernels
{
    internal static bool IsRate(double rate) => rate >= 0;

    /// <summary>Writes the log probabilities. The peaks are the log probabilities at a rate equal to the count.</summary>
    internal static void LogProbability(ReadOnlySpan<double> counts, ReadOnlySpan<double> peaks,
        ReadOnlySpan<double> input, bool isLog, Span<double> output)
    {
        for (var i = 0; i < output.Length; i++)
        {
            var x = input[input.Length == 1 ? 0 : i];
            output[i] = LogProbability(counts[i], peaks[i], x, isLog);
        }
    }

    /// <summary>Adds the derivatives of the log probabilities. At a rate of 0 they are one-sided.</summary>
    internal static void AccumulateDerivatives(ReadOnlySpan<double> upstream, ReadOnlySpan<double> counts,
        ReadOnlySpan<double> input, bool isLog, Span<double> target)
    {
        for (var i = 0; i < upstream.Length; i++)
        {
            var row = input.Length == 1 ? 0 : i;
            var (x, y) = (input[row], counts[i]);
            // The difference comes first, because y / x − 1 loses digits where the rate is close to the count.
            target[row] += upstream[i] * (isLog ? y - Math.Exp(x) : y == 0 ? -1 : (y - x) / x);
        }
    }

    private static double LogProbability(double count, double peak, double input, bool isLog)
    {
        var rate = isLog ? Math.Exp(input) : input;
        if (!IsRate(rate))
        {
            return double.NaN;
        }

        // A count of zero adds nothing to the logarithm, even if the rate is 0. An infinite rate cannot give any count.
        if (count == 0 || double.IsPositiveInfinity(rate))
        {
            return -rate;
        }

        // y ln(r / y) − (r − y) is zero at the peak. Its two terms are small near there, unlike y ln r and ln y!.
        var excess = rate - count;
        var ratio = excess / count;
        var log = ratio >= -0.5 ? CompiledModel.LogOnePlus(ratio) : (isLog ? input : Math.Log(rate)) - Math.Log(count);
        return peak + ((count * log) - excess);
    }
}
