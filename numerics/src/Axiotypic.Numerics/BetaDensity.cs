// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The log density of a beta distribution, at the log odds or at the value itself, the log probability of a
/// beta-binomial count, and the derivatives of all three. The caller checks that each shape is positive and that their
/// sum is finite.
/// </summary>
/// <remarks>
/// Differences of log gamma values lose digits when a shape or a count is large. These forms extend Loader (2000),
/// Fast and accurate computation of binomial probabilities. Each one subtracts terms <c>O ln(O / E) - O + E</c>.
/// These are never negative, so none cancel. O is a shape or a count, and E is the value that the other numbers
/// predict for it. What is left of each log gamma value is its <see cref="GammaFunctions.LogGammaRemainder"/>.
/// </remarks>
internal static class BetaDensity
{
    // Beyond this logit a probability is too close to the smallest double to divide by.
    private const double SmallestLogit = -650.0;

    // A product or ratio outside this range may have lost digits, so sum its logarithms instead.
    private const double SmallestSafe = 1e-290;
    private const double LargestSafe = 1e290;

    /// <summary>Gets the part of each log density that depends on the shapes alone.</summary>
    public static double ShapeTerm(double alpha, double beta)
    {
        return GammaFunctions.LogGammaRemainder(alpha + beta)
            - GammaFunctions.LogGammaRemainder(alpha)
            - GammaFunctions.LogGammaRemainder(beta);
    }

    /// <summary>
    /// Gets the log density of <c>u = ln(x / (1 - x))</c>, where x has a beta distribution. It includes the change of
    /// variables <c>dx / du = x (1 - x)</c>.
    /// </summary>
    /// <param name="logit">The finite log odds, which can be far out in either tail.</param>
    /// <param name="alpha">The first shape.</param>
    /// <param name="beta">The second shape.</param>
    /// <param name="shapeTerm">The <see cref="ShapeTerm"/>.</param>
    public static double LogAtLogit(double logit, double alpha, double beta, double shapeTerm)
    {
        var total = alpha + beta;
        var excess = LogitExcess(logit, alpha, beta);
        return shapeTerm
            - Misfit(alpha, excess, LogitRatio(logit, alpha, total, excess))
            - Misfit(beta, -excess, LogitRatio(-logit, beta, total, -excess));
    }

    /// <summary>Gets the derivatives of <see cref="LogAtLogit"/> with respect to the logit and each shape.</summary>
    /// <param name="logit">The finite log odds.</param>
    /// <param name="alpha">The first shape.</param>
    /// <param name="beta">The second shape.</param>
    /// <param name="remainders">The <see cref="DigammaRemainders"/> of the shapes.</param>
    public static (double Logit, double Alpha, double Beta) LogitGradient(
        double logit, double alpha, double beta, (double Alpha, double Beta, double Total) remainders)
    {
        var total = alpha + beta;
        var excess = LogitExcess(logit, alpha, beta);
        return (-excess,
            LogitRatio(logit, alpha, total, excess) + (remainders.Alpha - remainders.Total) + (beta / total / alpha),
            LogitRatio(-logit, beta, total, -excess) + (remainders.Beta - remainders.Total) + (alpha / total / beta));
    }

    /// <summary>Gets the part of the log density of a value that depends on the value alone.</summary>
    public static double ValueTerm(double value)
    {
        return -(Math.Log(value) + Math.Log(1.0 - value));
    }

    /// <summary>Gets the log density of a value that has a beta distribution.</summary>
    /// <remarks>
    /// Near the mean of a distribution with large shapes, the derivatives depend on a difference that is far smaller
    /// than the rounding error of the log odds. This takes that difference from the value itself.
    /// </remarks>
    /// <param name="value">The value, which is more than 0 and less than 1.</param>
    /// <param name="alpha">The first shape.</param>
    /// <param name="beta">The second shape.</param>
    /// <param name="valueTerm">The <see cref="ValueTerm"/>.</param>
    /// <param name="shapeTerm">The <see cref="ShapeTerm"/>.</param>
    public static double LogAtValue(double value, double alpha, double beta, double valueTerm, double shapeTerm)
    {
        var total = alpha + beta;
        var excess = ValueExcess(value, alpha, beta);
        return shapeTerm
            - Misfit(alpha, excess, ValueRatio(value, alpha, total, excess))
            - Misfit(beta, -excess, ValueRatio(1.0 - value, beta, total, -excess))
            + valueTerm;
    }

    /// <summary>Gets the derivatives of <see cref="LogAtValue"/> with respect to each shape.</summary>
    /// <param name="value">The value, which is more than 0 and less than 1.</param>
    /// <param name="alpha">The first shape.</param>
    /// <param name="beta">The second shape.</param>
    /// <param name="remainders">The <see cref="DigammaRemainders"/> of the shapes.</param>
    public static (double Alpha, double Beta) ValueGradient(
        double value, double alpha, double beta, (double Alpha, double Beta, double Total) remainders)
    {
        var total = alpha + beta;
        var excess = ValueExcess(value, alpha, beta);
        return (
            ValueRatio(value, alpha, total, excess) + (remainders.Alpha - remainders.Total) + (beta / total / alpha),
            ValueRatio(1.0 - value, beta, total, -excess) + (remainders.Beta - remainders.Total) + (alpha / total / beta));
    }

    /// <summary>Gets <see cref="GammaFunctions.DigammaRemainder"/> for each shape and for their sum.</summary>
    public static (double Alpha, double Beta, double Total) DigammaRemainders(double alpha, double beta)
    {
        return (GammaFunctions.DigammaRemainder(alpha), GammaFunctions.DigammaRemainder(beta),
            GammaFunctions.DigammaRemainder(alpha + beta));
    }

    /// <summary>Gets the part of the log probability of a count that depends on the counts alone.</summary>
    public static double CountTerm(double successes, double failures)
    {
        return FactorialRemainder(successes + failures) - FactorialRemainder(successes) - FactorialRemainder(failures);
    }

    /// <summary>Gets the log probability of a beta-binomial count, including the binomial coefficient.</summary>
    /// <param name="successes">The number of successes.</param>
    /// <param name="failures">The number of failures.</param>
    /// <param name="alpha">The first shape.</param>
    /// <param name="beta">The second shape.</param>
    /// <param name="countTerm">The <see cref="CountTerm"/>.</param>
    /// <param name="shapeTerm">The <see cref="ShapeTerm"/>.</param>
    public static double LogCount(
        double successes, double failures, double alpha, double beta, double countTerm, double shapeTerm)
    {
        // The numbers form a two by two table. The columns are the shapes and the counts, and the rows are successes
        // and failures. The expected value of a cell is its row total times its column total over the grand total.
        // The expected value less the cell is the same size in all four.
        var table = new Table(successes, failures, alpha, beta);
        return countTerm + shapeTerm
            + (GammaFunctions.LogGammaRemainder(table.Successes)
                + GammaFunctions.LogGammaRemainder(table.Failures)
                - GammaFunctions.LogGammaRemainder(table.Total))
            - (Misfit(alpha, table.Excess, table.LogRatio(alpha, table.Excess, table.Successes, table.Shapes))
                + Misfit(beta, -table.Excess, table.LogRatio(beta, -table.Excess, table.Failures, table.Shapes))
                + CountMisfit(table, successes, -table.Excess, table.Successes)
                + CountMisfit(table, failures, table.Excess, table.Failures));
    }

    /// <summary>Gets the derivatives of <see cref="LogCount"/> with respect to each shape.</summary>
    /// <param name="successes">The number of successes.</param>
    /// <param name="failures">The number of failures.</param>
    /// <param name="alpha">The first shape.</param>
    /// <param name="beta">The second shape.</param>
    /// <param name="remainders">The <see cref="DigammaRemainders"/> of the shapes.</param>
    public static (double Alpha, double Beta) CountGradient(double successes, double failures, double alpha,
        double beta, (double Alpha, double Beta, double Total) remainders)
    {
        var table = new Table(successes, failures, alpha, beta);
        var common = remainders.Total - GammaFunctions.DigammaRemainder(table.Total);
        return (
            table.LogRatio(alpha, table.Excess, table.Successes, table.Shapes)
                + (remainders.Alpha - GammaFunctions.DigammaRemainder(table.Successes)) - common
                + Reciprocals(table, successes, alpha, beta, table.Successes, table.Failures),
            table.LogRatio(beta, -table.Excess, table.Failures, table.Shapes)
                + (remainders.Beta - GammaFunctions.DigammaRemainder(table.Failures)) - common
                + Reciprocals(table, failures, beta, alpha, table.Failures, table.Successes));
    }

    /// <summary>
    /// Gets <c>1 / shape - 1 / row - 1 / (α + β) + 1 / total</c>, where the row is the shape plus its count. The
    /// first terms can be huge and almost equal, so this subtracts them in pairs by algebra.
    /// </summary>
    private static double Reciprocals(
        in Table table, double count, double shape, double otherShape, double row, double otherRow)
    {
        return count == 0.0
            ? -(table.Trials / table.Total / table.Shapes)
            : (otherShape / table.Shapes / shape) - (otherRow / table.Total / row);
    }

    /// <summary>Gets <c>ln(1 / (1 + exp(-x)))</c>, the log probability for a logit.</summary>
    private static double LogProbability(double logit)
    {
        return Math.Min(logit, 0.0) - GammaFunctions.LogOnePlus(Math.Exp(-Math.Abs(logit)));
    }

    /// <summary>Gets the probability for a logit, with full relative accuracy in the lower tail.</summary>
    private static double Probability(double logit)
    {
        var tail = Math.Exp(-Math.Abs(logit));
        return (logit < 0.0 ? tail : 1.0) / (1.0 + tail);
    }

    /// <summary>Gets a shape times the probability for a logit, also when the probability alone underflows.</summary>
    private static double ScaledProbability(double shape, double logit)
    {
        return logit < SmallestLogit
            ? GammaFunctions.ScaledExp(logit, shape, 1.0)
            : shape * Probability(logit);
    }

    /// <summary>Gets <c>β x - α (1 - x)</c>, the expected first shape less the first shape.</summary>
    private static double LogitExcess(double logit, double alpha, double beta)
    {
        // The two products cancel near the logit ln(α / β). There, measure the distance from it. The excess is
        // α (1 - x) (exp(distance) - 1), and exp(d) - 1 is 2 sinh(d / 2) exp(d / 2).
        var distance = logit - LogRatio(beta, alpha - beta, alpha);
        if (Math.Abs(distance) <= 1.0)
        {
            return ScaledProbability(alpha, -logit) * (2.0 * Math.Sinh(0.5 * distance) * Math.Exp(0.5 * distance));
        }

        return Math.Abs(logit) > -SmallestLogit
            ? ScaledProbability(beta, logit) - ScaledProbability(alpha, -logit)
            : DifferenceOfProducts(beta, Probability(logit), alpha, Probability(-logit));
    }

    private static double LogitRatio(double logit, double shape, double total, double excess)
    {
        var expected = total * Probability(logit);
        return (logit < SmallestLogit || expected < SmallestSafe) && Math.Abs(excess / shape) > 0.5
            ? LogProbability(logit) + Math.Log(total) - Math.Log(shape)
            : LogRatio(shape, excess, expected);
    }

    /// <summary>Gets <c>β x - α (1 - x)</c>, the expected first shape less the first shape, for a value x.</summary>
    private static double ValueExcess(double value, double alpha, double beta)
    {
        // This is (α + β) x - α, which needs no 1 - x. The product and the subtraction round once, together. The last term
        // adds back what the sum of the shapes lost, by Knuth's method.
        var total = alpha + beta;
        var added = total - alpha;
        var lost = (alpha - (total - added)) + (beta - added);
        return Math.FusedMultiplyAdd(total, value, -alpha) + (lost * value);
    }

    private static double ValueRatio(double value, double shape, double total, double excess)
    {
        var expected = total * value;
        return expected < SmallestSafe && Math.Abs(excess / shape) > 0.5
            ? Math.Log(value) + Math.Log(total) - Math.Log(shape)
            : LogRatio(shape, excess, expected);
    }

    /// <summary>Gets <c>ln(E / O)</c> from O, <c>E - O</c> and E.</summary>
    public static double LogRatio(double observed, double excess, double expected)
    {
        var mu = excess / observed;
        if (Math.Abs(mu) <= 0.5)
        {
            return GammaFunctions.LogOnePlus(mu);
        }

        var ratio = expected / observed;
        return ratio is > SmallestSafe and < LargestSafe ? Math.Log(ratio) : Math.Log(expected) - Math.Log(observed);
    }

    /// <summary>Gets <c>O ln(O / E) - O + E</c> from O, <c>E - O</c> and <c>ln(E / O)</c>.</summary>
    private static double Misfit(double observed, double excess, double logRatio)
    {
        var mu = excess / observed;
        return Math.Abs(mu) <= 0.5
            ? observed * GammaFunctions.Deviance(mu, 1.0 + mu)
            : excess - (observed * logRatio);
    }

    /// <summary>Gets <see cref="Misfit"/> for a count, which can be zero.</summary>
    private static double CountMisfit(in Table table, double observed, double excess, double row)
    {
        return observed == 0.0
            ? row * (table.Trials / table.Total)
            : Misfit(observed, excess, table.LogRatio(observed, excess, row, table.Trials));
    }

    /// <summary>Gets <c>ln(n!) - n ln(n) + n</c>.</summary>
    private static double FactorialRemainder(double n)
    {
        return n == 0.0 ? 0.0 : GammaFunctions.LogGammaRemainder(n) + Math.Log(n);
    }

    /// <summary>Gets <c>a b - c d</c> with an error of about one unit in the last place of the result.</summary>
    /// <remarks>
    /// Kahan's method. See Jeannerod, Louvet and Muller (2013), https://doi.org/10.1090/S0025-5718-2013-02679-8.
    /// </remarks>
    private static double DifferenceOfProducts(double a, double b, double c, double d)
    {
        var product = c * d;
        var error = Math.FusedMultiplyAdd(-c, d, product);
        return Math.FusedMultiplyAdd(a, b, -product) + error;
    }

    private readonly struct Table
    {
        public Table(double successes, double failures, double alpha, double beta)
        {
            Shapes = alpha + beta;
            Trials = successes + failures;
            Successes = alpha + successes;
            Failures = beta + failures;
            Total = Shapes + Trials;

            // Huge shapes would overflow the products. A power of two scales them without rounding.
            var scale = Total > 1e280 ? 1.0 / (1L << 60) : 1.0;
            Excess = DifferenceOfProducts(successes, scale * beta, failures, scale * alpha) / (scale * Total);
        }

        /// <summary>Gets the first shape plus the successes.</summary>
        public double Successes { get; }

        /// <summary>Gets the second shape plus the failures.</summary>
        public double Failures { get; }

        /// <summary>Gets the sum of both shapes and the trials.</summary>
        public double Total { get; }

        /// <summary>Gets the sum of the shapes.</summary>
        public double Shapes { get; }

        /// <summary>Gets the number of trials.</summary>
        public double Trials { get; }

        /// <summary>Gets the expected value of the first shape less the first shape.</summary>
        public double Excess { get; }

        /// <summary>Gets <c>ln(E / O)</c> for a cell, where E is the row total times the column total over the total.</summary>
        public double LogRatio(double observed, double excess, double row, double column)
        {
            var expected = row * (column / Total);
            return expected < SmallestSafe && Math.Abs(excess / observed) > 0.5
                ? (Math.Log(row) - Math.Log(observed)) + (Math.Log(column) - Math.Log(Total))
                : BetaDensity.LogRatio(observed, excess, expected);
        }
    }
}
