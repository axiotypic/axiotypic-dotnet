// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Categorical;

public static partial class Selection
{
    /// <summary>Computes the common upper deviance for deleting terms of one order (Christensen, §6.4).</summary>
    /// <remarks>Supply consecutive all-order fits. With family size one the given upper probability applies
    /// directly. A family of size k uses 1 − (1 − probability)ᵏ. The result applies only if the search has removed every
    /// optional term of each higher order. Otherwise use <see cref="AitkinThresholds"/>.
    /// Callers can instead specify their own absolute cutoffs in <see cref="Aitkin"/>.</remarks>
    /// <exception cref="ArgumentException">The fits are not nested, the probability is outside (0, 1),
    /// or the family size is nonpositive.</exception>
    public static double AitkinCutoff(TableFit lower, TableFit upper, double probability, int familySize = 1)
    {
        if (probability is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(probability));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(familySize);
        var test = TableComparison.Nested(lower, upper, NestedStatistic.LikelihoodRatio);
        return upper.Deviance + Increment(test.DegreesOfFreedom, familySize * GammaFunctions.LogOnePlus(-probability));
    }

    // Evaluate the smaller tail directly. The other tail can round to one.
    private static double Increment(double degreesOfFreedom, double logLower)
    {
        var distribution = new ChiSquaredDistribution(degreesOfFreedom);
        return logLower < Math.Log(0.5)
            ? distribution.Quantile(Math.Exp(logLower))
            : distribution.UpperQuantile(GammaFunctions.OneMinusExpNegative(-logLower));
    }

    /// <summary>Computes the deviance ceiling for every optional order from one probability.</summary>
    /// <param name="candidates">The family to search. Terms of its required model do not count toward an order.</param>
    /// <param name="probability">The upper chi-squared probability for one term, or for each order without a correction.</param>
    /// <param name="correction">Whether to allow for the number of optional terms at each order.</param>
    /// <param name="options">Controls for the all-order fits. The default checks for forced zeros.</param>
    /// <param name="cancellationToken">Cancels the fits.</param>
    /// <returns>One threshold for each order with an optional term, from the highest order to the lowest.</returns>
    /// <remarks>
    /// <para>An order's ceiling is the deviance with every term up to that order, plus the chi-squared quantile on the
    /// degrees of freedom of all its optional terms. If the joint test rejects removing them all, every adequate model keeps
    /// at least one. The ceilings for lower orders then start from the same fit and cover the terms of all the orders since.
    /// If those orders have probabilities γ, the joint probability is 1 − ∏(1 − γ) (Aitkin 1979, §4.1,
    /// https://doi.org/10.2307/2347193).</para>
    /// <para>The thresholds do not count toward the limits of a later search.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">The probability is outside (0, 1), a control is invalid, or the optional terms of
    /// an order add no degrees of freedom. In the last case choose the ceilings yourself.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static IReadOnlyList<AitkinThreshold> AitkinThresholds(CandidateSet candidates, double probability,
        AitkinCorrection correction, LogLinearOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (probability is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(probability));
        if (!Enum.IsDefined(correction))
            throw new ArgumentOutOfRangeException(nameof(correction));
        var logLower = GammaFunctions.LogOnePlus(-probability);
        var correct = correction == AitkinCorrection.TermCount;
        return Thresholds(candidates, (_, count) => correct ? count * logLower : logLower, options, cancellationToken);
    }

    /// <summary>Computes the deviance ceiling for every optional order from a probability chosen for each.</summary>
    /// <param name="candidates">The family to search.</param>
    /// <param name="probabilities">The upper chi-squared probability for the optional terms of each order alone. Apply any
    /// correction for their number first. The method combines orders where it must. Other orders are ignored.</param>
    /// <param name="options">Controls for the all-order fits. The default checks for forced zeros.</param>
    /// <param name="cancellationToken">Cancels the fits.</param>
    /// <returns>One threshold for each order with an optional term, from the highest order to the lowest.</returns>
    /// <remarks>See <see cref="AitkinThresholds"/> for the calculation. Do not pass back <see cref="AitkinThreshold.Probability"/>,
    /// which may already combine orders and can round to one. To repeat a search, keep each
    /// <see cref="AitkinThreshold.Cutoff"/>.</remarks>
    /// <exception cref="ArgumentException">A probability is missing or outside (0, 1), a control is invalid, or the optional
    /// terms of an order add no degrees of freedom.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static IReadOnlyList<AitkinThreshold> AitkinThresholdsByOrder(CandidateSet candidates,
        IReadOnlyDictionary<int, double> probabilities, LogLinearOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(probabilities);
        foreach (var order in candidates.OptionalOrders())
        {
            if (!probabilities.TryGetValue(order.Key, out var value) || value is not (> 0 and < 1))
                throw new ArgumentException($"Expected a probability between 0 and 1 for order {order.Key}.", nameof(probabilities));
        }

        return Thresholds(candidates, (order, _) => GammaFunctions.LogOnePlus(-probabilities[order]), options, cancellationToken);
    }

    private static ImmutableArray<AitkinThreshold> Thresholds(CandidateSet candidates, Func<int, int, double> logLowerProbability,
        LogLinearOptions? options, CancellationToken token)
    {
        options ??= DefaultTestOptions;
        options.Validate();
        var orders = candidates.OptionalOrders();
        var rows = ImmutableArray.CreateBuilder<AitkinThreshold>(orders.Length);
        if (orders.Length == 0)
            return rows.MoveToImmutable();

        var upper = FitRegular(candidates.Largest, options, token);
        var baseline = orders[0].Key;
        var logLower = 0.0;
        var retained = false;
        foreach (var order in orders)
        {
            var lower = FitRegular(candidates.AllOfOrder(order.Key - 1), options, token);
            var count = order.Count();
            logLower += logLowerProbability(order.Key, count);
            var test = TableComparison.Nested(lower, upper, NestedStatistic.LikelihoodRatio);
            var cutoff = upper.Deviance + Increment(test.DegreesOfFreedom, logLower);
            rows.Add(new AitkinThreshold(order.Key, count, baseline, logLower, lower, upper, test, cutoff));

            // If not every optional term of an order can go, each branch keeps one. The fit without them is then no longer
            // a fair start for lower orders, because it would credit each branch with the whole effect of what it kept.
            retained |= lower.Deviance > cutoff;
            if (!retained)
            {
                // No optional term lies between two listed orders, so this lower model is the next order's upper model.
                (upper, baseline, logLower) = (lower, order.Key - 1, 0);
            }
        }

        return rows.MoveToImmutable();
    }

    /// <summary>Finds the minimal adequate hierarchies by branching on each removable interaction of one order at a time.</summary>
    /// <param name="candidates">The largest starting model and terms that cannot be removed.</param>
    /// <param name="cutoffs">An absolute deviance ceiling for each optional order, such as the <see cref="AitkinThreshold.Cutoff"/>
    /// of each threshold from <see cref="AitkinThresholds"/>. Search proceeds from highest to lowest. Other orders are ignored.</param>
    /// <param name="options">Fit controls, comparison statistic for the trace and budgets. Only deviance determines adequacy.</param>
    /// <param name="cancellationToken">Cancellation stops the search without returning a partial result.</param>
    /// <remarks>The models do not depend on the order in which branches are visited. The ceiling for an order applies to
    /// removing its terms. A model kept at a higher order stays adequate even if its deviance exceeds the next ceiling, which
    /// can be lower. It then loses no further terms.</remarks>
    /// <exception cref="ArgumentException">A ceiling is missing, negative or nonfinite, or a control is invalid.</exception>
    public static SearchTrace Aitkin(CandidateSet candidates, IReadOnlyDictionary<int, double> cutoffs,
        SelectionOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(cutoffs);
        options ??= new();
        options.Validate();
        var terms = candidates.Largest.Terms;
        var orders = candidates.OptionalOrders();
        var thresholds = new double[orders.Length];
        for (var i = 0; i < orders.Length; i++)
        {
            if (!cutoffs.TryGetValue(orders[i].Key, out var value) || !double.IsFinite(value) || value < 0)
                throw new ArgumentException($"Expected a finite nonnegative ceiling for order {orders[i].Key}.", nameof(cutoffs));
            thresholds[i] = value;
        }

        var search = new ModelSearch(candidates, options, SearchMethod.Aitkin, cancellationToken)
        {
            Cutoffs = orders.Index().ToFrozenDictionary(pair => pair.Item.Key, pair => thresholds[pair.Index])
        };
        var start = search.Begin(candidates.Full);
        if (start is null)
            return search.Finish([]);

        if (thresholds.Length > 0 && start.Deviance > thresholds[0])
        {
            search.Stop = "The starting model exceeds the highest-order deviance ceiling.";
            return search.Finish([]);
        }

        // Every path to a subset removes the same number of terms. Process each subset only once,
        // but charge and record every attempt, including paths that reach a known subset.
        var frontier = new List<(BigInteger Mask, TableFit Fit, int Parent)> { (candidates.Full, start, -1) };
        for (var order = 0; order < orders.Length; order++)
        {
            var queue = new Queue<(BigInteger Mask, TableFit Fit, int Parent)>(frontier);
            var visited = frontier.Select(branch => branch.Mask).ToHashSet();
            // Only a leaf checked through the last order can be reported if a budget runs out.
            frontier.Clear();
            var lastOrder = order == orders.Length - 1;
            var cutoff = thresholds[order];
            while (queue.TryDequeue(out var branch))
            {
                var (mask, current, parent) = branch;
                var minimal = true;
                foreach (var i in orders[order])
                {
                    var bit = CandidateSet.Bit(i);
                    if ((mask & bit).IsZero)
                        continue;
                    if (!search.Charge())
                        return lastOrder ? Finish() : search.Finish([]);
                    var move = new SearchMove(parent, terms[i], false, "") { Cutoff = cutoff };
                    if (!candidates.CanChange(mask, i, false))
                    {
                        search.Moves.Add(move with { Reason = "Required by a retained interaction." });
                        continue;
                    }

                    var next = mask ^ bit;
                    var fit = search.Fit(next, out var reason);
                    if (search.Stop is not null)
                    {
                        search.Moves.Add(move with { Reason = reason });
                        return lastOrder ? Finish() : search.Finish([]);
                    }

                    var test = fit is null ? null : search.Compare(fit, current, out reason);
                    move = move with { Criterion = fit?.Deviance, Test = test };
                    if (fit is null)
                    {
                        // A failed fit leaves the deletion undecided. Only verified leaves
                        // can pass to the next order or appear in the result.
                        minimal = false;
                        move = move with { Reason = reason };
                    }
                    else if (fit.Deviance > cutoff)
                        move = move with { Reason = "Deviance exceeds the order cutoff." };
                    else
                    {
                        minimal = false;
                        if (visited.Add(next))
                        {
                            queue.Enqueue((next, fit, search.Moves.Count));
                            move = move with { Accepted = true, Reason = "Adequate branch." };
                        }
                        else
                            move = move with { Reason = "This adequate branch was already visited." };
                    }

                    // An aliased deletion has no test, but its regular fit still has a deviance.
                    if (fit is not null && test is null)
                        move = move with { Reason = $"{move.Reason} {reason}" };
                    search.Moves.Add(move);
                }

                if (minimal)
                    frontier.Add(branch);
            }
        }

        return Finish();

        SearchTrace Finish()
        {
            var minimal = frontier.Where(branch => !frontier.Any(other =>
                other.Mask != branch.Mask && (other.Mask & branch.Mask) == other.Mask));
            return search.Finish(minimal.OrderBy(branch => branch.Mask).Select(branch => branch.Fit));
        }
    }
}
