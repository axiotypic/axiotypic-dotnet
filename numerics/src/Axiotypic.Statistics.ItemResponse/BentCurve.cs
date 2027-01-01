// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>One curve of ability for everyone, whose shape the fit estimates.</summary>
/// <remarks>
/// <see cref="BentNormal"/> does not keep a mean of 0 and a standard deviation of 1. Its two numbers have no equal at another
/// zero or unit of ability, so the curve itself fixes the scale of the fit. <see cref="Standardize"/> moves the items to the
/// scale of a bank at the end.
/// </remarks>
internal sealed class BentCurve(BentNormal shape) : AbilityCurves
{
    // Outside these limits the curve hardly changes any more with its numbers, or it falls apart into two.
    private const double LargestTilt = 10;
    private const double SmallestSplit = -10;
    private const double LargestSplit = 6;

    private const int MostSteps = 10;
    private const int MostHalvings = 30;
    private const double Settled = 1e-9;

    internal BentNormal Shape { get; } = shape;

    internal override int Count => 1;

    internal override int FreeCount => 1;

    internal override double Range => Shape.Range;

    internal override ItemFitError Unresolved => ItemFitError.UnresolvedShape;

    internal override bool AreWithinLimits() => IsWithinLimits(Shape.Tilt, Shape.Split);

    // There is only one curve. A normal curve has settled every item before a fit that must settle the shape, so whatever is not
    // settled then is the shape.
    internal override (int Curve, double Share) FindLeastSettled(FitData data, MarginalLikelihood likelihood) => (0, 0);

    internal static bool IsWithinLimits(double tilt, double split) =>
        Math.Abs(tilt) <= LargestTilt && split is >= SmallestSplit and <= LargestSplit;

    internal override int GetFreePlace(int curve) => 0;

    internal override int GetFreeCurve(int place) => 0;

    internal override void WriteLogDensity(int curve, ReadOnlySpan<double> abilities, Span<double> log)
    {
        for (var node = 0; node < log.Length; node++)
        {
            log[node] = Shape.GetLogDensity(abilities[node]);
        }
    }

    internal override void WriteDerivatives(int curve, ReadOnlySpan<double> abilities, Span<double> first, Span<double> second)
    {
        for (var node = 0; node < abilities.Length; node++)
        {
            first[node] = Math.Tanh(abilities[node]) - Shape.TanhMean;
            second[node] = BentNormal.LogCosh(abilities[node]) - Shape.LogCoshMean;
        }
    }

    internal override (double First, double Cross, double Second) GetInformation(int curve) => Shape.Information;

    internal override (AbilityCurves Curves, ItemValues Items, double Change) Improve(FitData data, MarginalLikelihood likelihood,
        ItemValues items)
    {
        // Find the shape that makes the expected abilities most likely. That needs only the means of the two functions over
        // everyone, and the shape that has the same means is the best one. The logarithm of the likelihood is concave.
        var counts = likelihood.GetCurveCounts(0);
        var (tanh, logCosh) = (0.0, 0.0);
        for (var node = 0; node < counts.Length; node++)
        {
            tanh += counts[node] * Math.Tanh(likelihood.Abilities[node]);
            logCosh += counts[node] * BentNormal.LogCosh(likelihood.Abilities[node]);
        }

        tanh /= data.PersonCount;
        logCosh /= data.PersonCount;
        var shape = Shape;
        for (var step = 0; step < MostSteps; step++)
        {
            var (first, cross, second) = shape.Information;
            var (firstGradient, secondGradient) = (tanh - shape.TanhMean, logCosh - shape.LogCoshMean);
            var determinant = first * second - cross * cross;
            var firstStep = (second * firstGradient - cross * secondGradient) / determinant;
            var secondStep = (first * secondGradient - cross * firstGradient) / determinant;
            var gain = firstStep * firstGradient + secondStep * secondGradient;
            if (!(gain > Settled))
            {
                break;
            }

            var share = Math.Min(1, 1 / Math.Max(Math.Abs(firstStep), Math.Abs(secondStep)));
            var next = Take(share);
            for (var halving = 0; GetValue(next) < GetValue(shape) && halving < MostHalvings; halving++)
            {
                share /= 2;
                next = Take(share);
            }

            shape = next;

            BentNormal Take(double part) => new(shape.Tilt + part * firstStep, shape.Split + part * secondStep);
        }

        return (new BentCurve(shape), items,
            Math.Max(Math.Abs(shape.Tilt - Shape.Tilt), Math.Abs(shape.Split - Shape.Split)));

        // The logarithm of the likelihood for each person, without the part that does not depend on the shape.
        double GetValue(BentNormal at) => at.Tilt * tanh + at.Split * logCosh + at.GetLogDensity(0);
    }

    internal override (AbilityCurves Curves, ItemValues Items) Move(FitData data, ReadOnlySpan<double> move, double share,
        ItemValues items) => (new BentCurve(new(Shape.Tilt + share * move[0], Shape.Split + share * move[1])), items);

    // The curve is not its own mirror image, so everything has to turn with it.
    internal override void LinkDirections(FitData data, LinkedSets sets) => sets.LinkAll();

    internal override (AbilityCurves Curves, ItemValues Items) Turn(FitData data, ItemValues items, LinkedSets sets,
        bool[] isReversed) => isReversed[sets.Find(0)]
            ? (new BentCurve(new(-Shape.Tilt, Shape.Split)), new ItemValues([.. items.Slopes.Select(slope => -slope)], items.Intercepts))
            : (this, items);

    internal override ItemValues Standardize(ItemValues items) => new(
        [.. items.Slopes.Select(slope => slope * Shape.Deviation)],
        [.. items.Intercepts.Select((intercept, item) => intercept + Shape.Mean * items.Slopes[item])]);

    /// <summary>
    /// Gets how many people of known ability would say as much about the shape as the answers do, while the items also adjust.
    /// </summary>
    /// <remarks>
    /// The two numbers can move together in any direction. This is the value for the direction that the answers say least
    /// about.
    /// </remarks>
    /// <param name="factor">The factor of the second derivatives, with the rows of the shape after those of the items.</param>
    /// <param name="itemRows">The number of rows for the items.</param>
    internal double CountPeopleBehind(CholeskyFactorization factor, int itemRows)
    {
        // The variances of the two numbers, which already allow for the items.
        var row = new double[itemRows + 2];
        row[itemRows] = 1;
        var column = factor.Solve(row);
        var (firstVariance, covariance) = (column[itemRows], column[itemRows + 1]);
        row[itemRows] = 0;
        row[itemRows + 1] = 1;
        var secondVariance = factor.Solve(row)[itemRows + 1];

        // One person of known ability gives the information of the curve. The largest eigenvalue of the product of the two
        // matrices is the largest variance, in units of what one person leaves.
        var (first, cross, second) = Shape.Information;
        var trace = firstVariance * first + 2 * covariance * cross + secondVariance * second;
        var determinant = (firstVariance * secondVariance - covariance * covariance) * (first * second - cross * cross);
        return 2 / (trace + Math.Sqrt(Math.Max(trace * trace - 4 * determinant, 0)));
    }

    internal override AbilityPrior CreatePrior(FitData data) => AbilityPrior.Bent(Shape);
}
