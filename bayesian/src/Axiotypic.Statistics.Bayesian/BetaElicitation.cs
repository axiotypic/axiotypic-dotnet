// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A beta distribution fitted to what someone believes about a probability.</summary>
/// <remarks>
/// A quantile describes a belief about an unknown probability p. For example, a median of 0.3 means that
/// p is as likely to be above 0.3 as below it. Supply the level first and the value second, here (0.5, 0.3).
/// Two quantiles determine the two shape parameters. With three, compare each entry of
/// <see cref="Quantiles"/> with what was stated to see where the fitted distribution falls short.
/// </remarks>
/// <example>
/// Suppose there is a 25% chance that p is at most 0.5 and a 64% chance that p is at most 0.8.
/// The result is Beta(2, 1). Its probability below x is x², which gives both stated levels.
/// <code language="csharp">
/// using Axiotypic.Statistics.Bayesian;
///
/// var prior = BetaElicitation.FromQuantiles((0.25, 0.5), (0.64, 0.8));
/// var alpha = prior.Distribution.Alpha; // About 2
/// var beta = prior.Distribution.Beta;   // About 1
/// </code>
/// <code language="fsharp">
/// open Axiotypic.Statistics.Bayesian
///
/// let prior = BetaElicitation.FromQuantiles(struct (0.25, 0.5), struct (0.64, 0.8))
/// let alpha = prior.Distribution.Alpha  // About 2
/// let beta = prior.Distribution.Beta    // About 1
/// </code>
/// </example>
public sealed class BetaElicitation
{
    private readonly ElicitedQuantile[] _quantiles;

    private BetaElicitation(BetaDistribution distribution, ReadOnlySpan<(double Level, double Value)> stated)
    {
        Distribution = distribution;
        _quantiles = new ElicitedQuantile[stated.Length];
        for (var i = 0; i < stated.Length; i++)
        {
            var (level, value) = stated[i];
            _quantiles[i] = new(level, value, distribution.CumulativeProbability(value), distribution.Quantile(level));
        }

        Quantiles = Array.AsReadOnly(_quantiles);
    }

    /// <summary>Gets the fitted distribution.</summary>
    public BetaDistribution Distribution { get; }

    /// <summary>Gets the stated quantiles in increasing order, each with its fitted level and value.</summary>
    public IReadOnlyList<ElicitedQuantile> Quantiles { get; }

    /// <summary>Finds the one beta distribution that has two stated quantiles.</summary>
    /// <remarks>
    /// <see cref="BetaDistribution.FromInterval"/> does the same for a range that leaves out equal probabilities on each
    /// side.
    /// </remarks>
    /// <param name="first">A level and the value there, such as (0.5, 0.3) for a median of 0.3.</param>
    /// <param name="second">A higher level and the higher value there.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A level or value is outside the open interval (0, 1), the second is not above the first, or no shapes from 0.005 to 5e14 fit.
    /// </exception>
    public static BetaElicitation FromQuantiles((double Level, double Value) first, (double Level, double Value) second)
    {
        Check(first, nameof(first));
        Check(second, nameof(second), first);
        return FitPair(first, second) is { } fitted
            ? new BetaElicitation(fitted, [first, second])
            : throw new ArgumentOutOfRangeException(nameof(second), second,
                "No shapes from 0.005 to 5e14 give both quantiles. The values are too close together or too far apart.");
    }

    /// <summary>Fits a beta distribution to three stated quantiles by minimizing the chosen loss locally.</summary>
    /// <remarks>
    /// The two losses usually give different shapes, because a level that is wrong by 0.01 moves a value by more where the
    /// density is low. Each pair of quantiles gives a starting point, using an approximation if an exact fit fails.
    /// The method keeps the best successful result. A better fit may exist elsewhere.
    /// </remarks>
    /// <param name="first">A level and the value there, such as (0.1, 0.2).</param>
    /// <param name="second">A higher level and the higher value there.</param>
    /// <param name="third">The highest level and value.</param>
    /// <param name="loss">What to make small.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A level or value is outside the open interval (0, 1), the quantiles do not increase, or the loss is not defined.
    /// </exception>
    /// <exception cref="ArithmeticException">
    /// The search did not converge to shapes from 0.005 to 5e14. The stated values may be too close together, too far
    /// apart or too far from any beta distribution.
    /// </exception>
    public static BetaElicitation FromQuantiles((double Level, double Value) first, (double Level, double Value) second,
        (double Level, double Value) third, BetaElicitationLoss loss)
    {
        Check(first, nameof(first));
        Check(second, nameof(second), first);
        Check(third, nameof(third), second);
        Check(loss);
        (double Level, double Value)[] stated = [first, second, third];
        BetaDistribution? best = null;
        var smallest = double.PositiveInfinity;
        foreach (var (low, high) in new[] { (first, second), (first, third), (second, third) })
        {
            if (Improve(FitPair(low, high) ?? Approximate(low, high), stated, loss) is var (fitted, cost) && cost < smallest)
            {
                (best, smallest) = (fitted, cost);
            }
        }

        return best is null
            ? throw new ArithmeticException("The search for shapes from 0.005 to 5e14 did not converge.")
            : new BetaElicitation(best, stated);
    }

    /// <summary>Gets the sum of the squared differences between the fitted and the stated levels or values.</summary>
    /// <remarks>For a fit to two quantiles this is zero apart from rounding.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The loss is not defined.</exception>
    public double GetLoss(BetaElicitationLoss loss)
    {
        Check(loss);
        var sum = 0.0;
        foreach (var quantile in _quantiles)
        {
            var difference = loss == BetaElicitationLoss.Levels
                ? quantile.FittedLevel - quantile.Level
                : quantile.FittedValue - quantile.Value;
            sum += difference * difference;
        }

        return sum;
    }

    /// <summary>Gives the shapes, then each fitted value beside the stated one.</summary>
    public override string ToString() => FormattableString.Invariant(
        $"Beta({Distribution.Alpha:G6}, {Distribution.Beta:G6}): ") + string.Join(", ", _quantiles.Select(quantile =>
            $"{Show(quantile.FittedValue)} for {Show(quantile.Value)} at level {Show(quantile.Level)}"));

    // Four significant digits, or as many more as it takes to keep a number below 1 from reading as 1. Seventeen always do.
    // Significant digits never turn a number above 0 into 0. A fitted value can itself round to 1, and then reads as 1.
    private static string Show(double value)
    {
        string text;
        var digits = 4;
        do
        {
            text = value.ToString(string.Create(CultureInfo.InvariantCulture, $"G{digits++}"), CultureInfo.InvariantCulture);
        }
        while (text == "1" && value < 1);
        return text;
    }

    private static void Check(BetaElicitationLoss loss)
    {
        if (loss is not (BetaElicitationLoss.Levels or BetaElicitationLoss.Values))
        {
            throw new ArgumentOutOfRangeException(nameof(loss), loss, "Choose the levels or the values.");
        }
    }

    private static void Check((double Level, double Value) quantile, string name,
        (double Level, double Value) previous = default)
    {
        if (quantile is not { Level: > 0 and < 1, Value: > 0 and < 1 })
        {
            throw new ArgumentOutOfRangeException(name, quantile, "The level and the value must be between 0 and 1.");
        }

        if (quantile.Level <= previous.Level || quantile.Value <= previous.Value)
        {
            throw new ArgumentOutOfRangeException(name, quantile, "Each level and value must be above the one before it.");
        }
    }

    // Returns null if a shape would be outside its range.
    private static BetaDistribution? FitPair((double Level, double Value) low, (double Level, double Value) high)
    {
        var start = Approximate(low, high);
        var (alpha, previous) = (start.Alpha, start.Beta);

        // For each β, the probability below the lower value falls as α rises, so one α makes it right. Among those pairs
        // the probability above the higher value falls as β rises. BetaDistribution.FromInterval explains why only one
        // pair matches both, and the argument does not depend on the two levels.
        var beta = IntervalFit.SolveShape(
            value =>
            {
                alpha = SolveAlpha(value, alpha * (value / previous));
                previous = value;
                return -LogOddsError(new BetaDistribution(alpha, value), high);
            },
            previous);
        alpha = SolveAlpha(beta, alpha * (beta / previous));
        return IntervalFit.IsInside(alpha) && IntervalFit.IsInside(beta) ? new BetaDistribution(alpha, beta) : null;

        double SolveAlpha(double beta, double start) =>
            IntervalFit.SolveShape(value => LogOddsError(new BetaDistribution(value, beta), low), start);
    }

    // The log odds of the fitted level less those of the stated one. Unlike the level, they separate values near 0 and 1.
    private static double LogOddsError(BetaDistribution distribution, (double Level, double Value) stated) =>
        IntervalFit.LogRatioOfTails(distribution.CumulativeProbability(stated.Value), stated.Level)
        - IntervalFit.LogRatioOfTails(distribution.UpperProbability(stated.Value), 1 - stated.Level);

    // For large shapes the log odds of a beta value are nearly normal, with mean ln(α / β) and variance 1 / α + 1 / β.
    private static BetaDistribution Approximate((double Level, double Value) low, (double Level, double Value) high)
    {
        var (lowScore, highScore) = (NormalDistribution.Standard.Quantile(low.Level),
            NormalDistribution.Standard.Quantile(high.Level));
        var (lowOdds, highOdds) = (VariableDraws.LogOdds(low.Value), VariableDraws.LogOdds(high.Value));
        var spread = (highOdds - lowOdds) / (highScore - lowScore);
        return FromLogOdds(lowOdds - (spread * lowScore), spread);
    }

    private static BetaDistribution FromLogOdds(double center, double spread) => new(
        IntervalFit.ClampShape((1 + Math.Exp(center)) / spread / spread),
        IntervalFit.ClampShape((1 + Math.Exp(-center)) / spread / spread));

    // Returns null if the search does not converge, or stops at the limit of a shape.
    private static (BetaDistribution Distribution, double Cost)? Improve(BetaDistribution start,
        (double Level, double Value)[] stated, BetaElicitationLoss loss)
    {
        // Move the center and the spread of the log odds, in units of the starting spread. Both then change by about one
        // whatever the shapes are. The center starts at one and not at zero because the solver takes its difference step
        // in proportion to each variable.
        var center = Math.Log(start.Alpha) - Math.Log(start.Beta);
        var spread = Math.Sqrt((1 / start.Alpha) + (1 / start.Beta));
        var scale = loss == BetaElicitationLoss.Levels ? 1 : stated[^1].Value - stated[0].Value;
        var fit = LevenbergMarquardt.Minimize(Residuals, [1, 1], stated.Length);
        return fit.Converged && Shapes(fit.Point.Span) is { } best ? (best, fit.Cost) : null;

        void Residuals(ReadOnlySpan<double> point, Span<double> residuals)
        {
            var distribution = Shapes(point);
            for (var i = 0; i < residuals.Length; i++)
            {
                residuals[i] = distribution is null ? double.NaN
                    : loss == BetaElicitationLoss.Levels
                    ? distribution.CumulativeProbability(stated[i].Value) - stated[i].Level
                    : (distribution.Quantile(stated[i].Level) - stated[i].Value) / scale;
            }
        }

        BetaDistribution? Shapes(ReadOnlySpan<double> point)
        {
            var distribution = FromLogOdds(center + (spread * (point[0] - 1)), spread * point[1]);
            return point[1] > 0 && IntervalFit.IsInside(distribution.Alpha) && IntervalFit.IsInside(distribution.Beta)
                ? distribution
                : null;
        }
    }
}
