// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>How ability is spread during a fit, with one curve for each group of people.</summary>
/// <remarks>
/// A curve that the fit can change is called <b>free</b> and has two values. Near those values, the logarithm of its density
/// changes by <c>x · first(ability) + y · second(ability)</c>, minus what keeps its area at 1. The two functions have a mean
/// of zero under the curve. A step of a fit gives an <c>x</c> and a <c>y</c> for each free curve.
/// </remarks>
internal abstract class AbilityCurves
{
    /// <summary>The number of curves.</summary>
    internal abstract int Count { get; }

    /// <summary>The number of free curves.</summary>
    internal abstract int FreeCount { get; }

    /// <summary>The largest ability that a sum over the curves needs, on either side of 0.</summary>
    internal abstract double Range { get; }

    /// <summary>The error of a fit in which the answers do not settle a curve.</summary>
    internal abstract ItemFitError Unresolved { get; }

    /// <summary>Whether the values of every curve are within the limits of a fit.</summary>
    internal abstract bool AreWithinLimits();

    /// <summary>Finds the curve that the answers would settle the least if the values of the items were known.</summary>
    /// <param name="data">The answers.</param>
    /// <param name="likelihood">The weights of the people under these curves.</param>
    /// <returns>
    /// The curve, and what the answers say about it as a share of what known abilities would say, in the direction where that
    /// share is the smallest.
    /// </returns>
    internal abstract (int Curve, double Share) FindLeastSettled(FitData data, MarginalLikelihood likelihood);

    /// <summary>Gets the place of a curve among the free ones, or −1 if it is fixed.</summary>
    internal abstract int GetFreePlace(int curve);

    /// <summary>Gets the curve at a place among the free ones.</summary>
    internal abstract int GetFreeCurve(int place);

    /// <summary>Writes the logarithm of the density of a curve.</summary>
    internal abstract void WriteLogDensity(int curve, ReadOnlySpan<double> abilities, Span<double> log);

    /// <summary>Writes the two functions that say how the logarithm of a density changes with the values of its curve.</summary>
    internal abstract void WriteDerivatives(int curve, ReadOnlySpan<double> abilities, Span<double> first, Span<double> second);

    /// <summary>Gets the information that each person of a curve would add if their ability were known.</summary>
    internal abstract (double First, double Cross, double Second) GetInformation(int curve);

    /// <summary>Updates the curves from the weights of the people.</summary>
    /// <param name="data">The answers.</param>
    /// <param name="likelihood">The weights.</param>
    /// <param name="items">The updated values of the items.</param>
    /// <returns>The curves, the items on the same scale, and the largest change in a value of a curve.</returns>
    internal abstract (AbilityCurves Curves, ItemValues Items, double Change) Improve(FitData data, MarginalLikelihood likelihood,
        ItemValues items);

    /// <summary>Takes part of a step.</summary>
    /// <param name="data">The answers.</param>
    /// <param name="move">The two changes for each free curve.</param>
    /// <param name="share">The part to take.</param>
    /// <param name="items">The values of the items after the same step.</param>
    /// <returns>The curves, and the items on the same scale.</returns>
    internal abstract (AbilityCurves Curves, ItemValues Items) Move(FitData data, ReadOnlySpan<double> move, double share,
        ItemValues items);

    /// <summary>Joins the sets of linked items that cannot turn around without each other.</summary>
    internal abstract void LinkDirections(FitData data, LinkedSets sets);

    /// <summary>Turns parts of the scale of ability around, without a change in the likelihood.</summary>
    /// <param name="data">The answers.</param>
    /// <param name="items">The values of the items.</param>
    /// <param name="sets">The sets of items after <see cref="LinkDirections"/>.</param>
    /// <param name="isReversed">Whether to turn a set around, at the place that <see cref="LinkedSets.Find"/> gives.</param>
    internal abstract (AbilityCurves Curves, ItemValues Items) Turn(FitData data, ItemValues items, LinkedSets sets,
        bool[] isReversed);

    /// <summary>Puts the items on a scale where ability has a mean of 0 and a standard deviation of 1 over everyone.</summary>
    internal abstract ItemValues Standardize(ItemValues items);

    /// <summary>Makes the prior of a bank whose items are on that scale.</summary>
    internal abstract AbilityPrior CreatePrior(FitData data);

    /// <summary>Adds up the derivatives of each free curve.</summary>
    internal CurveSums[] AddAll(FitData data, MarginalLikelihood likelihood)
    {
        var sums = new CurveSums[FreeCount];
        for (var place = 0; place < sums.Length; place++)
        {
            var curve = GetFreeCurve(place);
            var people = (double)data.GroupCounts[curve];
            var (first, cross, second) = GetInformation(curve);
            var counts = likelihood.GetCurveCounts(curve);
            var firstValues = likelihood.GetCurveDerivative(2 * place);
            var secondValues = likelihood.GetCurveDerivative(2 * place + 1);
            var (firstSum, secondSum) = (0.0, 0.0);
            for (var node = 0; node < counts.Length; node++)
            {
                firstSum += counts[node] * firstValues[node];
                secondSum += counts[node] * secondValues[node];
            }

            sums[place] = new CurveSums(firstSum, secondSum, people * first, people * cross, people * second);
        }

        return sums;
    }
}
