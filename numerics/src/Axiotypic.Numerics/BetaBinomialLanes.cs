// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>
/// The log probability of a beta-binomial count and its derivatives for several rows at once, one per vector lane. The
/// formulas are those of <see cref="BetaDensity"/>, which derives them. They need <see cref="IsOrdinary"/> shapes, and
/// then no product or ratio leaves the range of a <see cref="double"/>.
/// </summary>
internal static class BetaBinomialLanes
{
    private const double SmallestShape = 1e-100;
    private const double LargestShape = 1e100;

    /// <summary>Gets where both shapes are in the range of the other methods. NaN is not.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<long> IsOrdinary(Vector<double> alpha, Vector<double> beta)
    {
        var smallest = new Vector<double>(SmallestShape);
        var largest = new Vector<double>(LargestShape);
        return Vector.GreaterThanOrEqual(alpha, smallest) & Vector.LessThanOrEqual(alpha, largest)
            & Vector.GreaterThanOrEqual(beta, smallest) & Vector.LessThanOrEqual(beta, largest);
    }

    /// <summary>Gets the part of each log probability that depends on the shapes alone.</summary>
    /// <remarks>
    /// This has the corrections of <see cref="BetaDensity.ShapeTerm"/> without its logarithms. <see cref="LogCount"/>
    /// joins those with the logarithms of the other cells.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector<double> ShapeTerm(Vector<double> alpha, Vector<double> beta) =>
        GammaLanes.StirlingError(alpha + beta) - GammaLanes.StirlingError(alpha) - GammaLanes.StirlingError(beta);

    /// <summary>Gets <see cref="BetaDensity.LogCount"/>, or zero for a row without trials.</summary>
    /// <param name="successes">The number of successes.</param>
    /// <param name="failures">The number of failures.</param>
    /// <param name="alpha">The first shape.</param>
    /// <param name="beta">The second shape.</param>
    /// <param name="countTerm">The <see cref="BetaDensity.CountTerm"/>.</param>
    /// <param name="shapeTerm">The <see cref="ShapeTerm"/>.</param>
    public static Vector<double> LogCount(Vector<double> successes, Vector<double> failures, Vector<double> alpha,
        Vector<double> beta, Vector<double> countTerm, Vector<double> shapeTerm)
    {
        var table = new Table(successes, failures, alpha, beta);
        var columnShare = table.Shapes / table.Total;
        var misfit = Misfit(alpha, table.Excess, table.Successes * columnShare, out var logAlpha)
            + Misfit(beta, -table.Excess, table.Failures * columnShare, out var logBeta);
        var countShare = table.Trials / table.Total;
        misfit += CountMisfit(successes, -table.Excess, table.Successes * countShare)
            + CountMisfit(failures, table.Excess, table.Failures * countShare);

        // Each log gamma remainder has half the logarithm of its argument. Together the six are half the logarithm of
        // (α + β) (α + successes) (β + failures) / (α β total), which the ratios of the first two cells contain.
        var logs = logAlpha + logBeta - GammaLanes.Log(columnShare);
        var corrections = GammaLanes.StirlingError(table.Successes) + GammaLanes.StirlingError(table.Failures)
            - GammaLanes.StirlingError(table.Total);
        var remainders = Vector.FusedMultiplyAdd(new Vector<double>(-0.5), logs, corrections);
        var result = countTerm + shapeTerm + remainders - misfit;

        // Without trials the terms cancel, but only up to rounding. For a count that is almost certain, rounding can
        // leave a value just above zero, which no log probability has.
        return Vector.ConditionalSelect(Vector.Equals(table.Trials, Vector<double>.Zero), Vector<double>.Zero,
            Vector.Min(Vector<double>.Zero, result));
    }

    /// <summary>Gets <see cref="GammaLanes.DigammaRemainder"/> for each shape and for their sum.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static (Vector<double> Alpha, Vector<double> Beta, Vector<double> Total) DigammaRemainders(
        Vector<double> alpha, Vector<double> beta) =>
        (GammaLanes.DigammaRemainder(alpha), GammaLanes.DigammaRemainder(beta),
            GammaLanes.DigammaRemainder(alpha + beta));

    /// <summary>Gets <see cref="BetaDensity.CountGradient"/>, which is exactly zero for a row without trials.</summary>
    /// <param name="successes">The number of successes.</param>
    /// <param name="failures">The number of failures.</param>
    /// <param name="alpha">The first shape.</param>
    /// <param name="beta">The second shape.</param>
    /// <param name="remainders">The <see cref="DigammaRemainders"/> of the shapes.</param>
    public static (Vector<double> Alpha, Vector<double> Beta) CountGradient(Vector<double> successes,
        Vector<double> failures, Vector<double> alpha, Vector<double> beta,
        (Vector<double> Alpha, Vector<double> Beta, Vector<double> Total) remainders)
    {
        var table = new Table(successes, failures, alpha, beta);
        var columnShare = table.Shapes / table.Total;
        _ = Misfit(alpha, table.Excess, table.Successes * columnShare, out var logAlpha);
        _ = Misfit(beta, -table.Excess, table.Failures * columnShare, out var logBeta);
        var common = remainders.Total - GammaLanes.DigammaRemainder(table.Total);
        return (
            logAlpha + (remainders.Alpha - GammaLanes.DigammaRemainder(table.Successes)) - common
                + Reciprocals(table, successes, alpha, beta, table.Successes, table.Failures),
            logBeta + (remainders.Beta - GammaLanes.DigammaRemainder(table.Failures)) - common
                + Reciprocals(table, failures, beta, alpha, table.Failures, table.Successes));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Reciprocals(in Table table, Vector<double> count, Vector<double> shape,
        Vector<double> otherShape, Vector<double> row, Vector<double> otherRow) =>
        Vector.ConditionalSelect(Vector.Equals(count, Vector<double>.Zero),
            -(table.Trials / table.Total / table.Shapes),
            (otherShape / table.Shapes / shape) - (otherRow / table.Total / row));

    // Gets O ln(O / E) - O + E and ln(E / O) from O, E - O and E.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> Misfit(
        Vector<double> observed, Vector<double> excess, Vector<double> expected, out Vector<double> logRatio)
    {
        var mu = excess / observed;
        var near = Vector.LessThanOrEqual(Vector.Abs(mu), new Vector<double>(0.5));
        logRatio = GammaLanes.LogOnePlus(mu, expected / observed, near, out var deviance);
        return Vector.ConditionalSelect(near, observed * deviance, excess - (observed * logRatio));
    }

    // A count can be zero, and then the misfit is its expected value.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<double> CountMisfit(
        Vector<double> observed, Vector<double> excess, Vector<double> expected) =>
        Vector.ConditionalSelect(Vector.Equals(observed, Vector<double>.Zero), expected,
            Misfit(observed, excess, expected, out _));

    private readonly struct Table
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Table(Vector<double> successes, Vector<double> failures, Vector<double> alpha, Vector<double> beta)
        {
            Shapes = alpha + beta;
            Trials = successes + failures;
            Successes = alpha + successes;
            Failures = beta + failures;
            Total = Shapes + Trials;

            // Kahan's difference of products, as in BetaDensity.
            var product = failures * alpha;
            var error = Vector.FusedMultiplyAdd(-failures, alpha, product);
            Excess = (Vector.FusedMultiplyAdd(successes, beta, -product) + error) / Total;
        }

        public Vector<double> Successes { get; }

        public Vector<double> Failures { get; }

        public Vector<double> Total { get; }

        public Vector<double> Shapes { get; }

        public Vector<double> Trials { get; }

        public Vector<double> Excess { get; }
    }
}
