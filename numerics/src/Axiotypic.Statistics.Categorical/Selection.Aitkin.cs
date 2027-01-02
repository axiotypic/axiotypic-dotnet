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
    /// directly. A family of size k uses 1 − (1 − probability)ᵏ.
    /// Callers can instead specify their own absolute cutoffs in <see cref="Aitkin"/>.</remarks>
    /// <exception cref="ArgumentException">The fits are not nested, the probability is outside (0, 1),
    /// or the family size is nonpositive.</exception>
    public static double AitkinCutoff(TableFit lower, TableFit upper, double probability, int familySize = 1)
    {
        if (probability is not (> 0 and < 1))
            throw new ArgumentOutOfRangeException(nameof(probability));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(familySize);
        var test = TableComparison.Nested(lower, upper, NestedStatistic.LikelihoodRatio);
        var distribution = new ChiSquaredDistribution(test.DegreesOfFreedom);
        if (familySize == 1)
            return upper.Deviance + distribution.UpperQuantile(probability);

        // Evaluate the smaller tail directly. The other tail can round to one.
        var logLower = familySize * GammaFunctions.LogOnePlus(-probability);
        var increment = logLower < Math.Log(0.5)
            ? distribution.Quantile(Math.Exp(logLower))
            : distribution.UpperQuantile(GammaFunctions.OneMinusExpNegative(-logLower));
        return upper.Deviance + increment;
    }

    /// <summary>Computes the deviance ceiling for every optional order from one probability.</summary>
    /// <param name="candidates">The family to search. Terms of its required model do not count toward an order.</param>
    /// <param name="probability">The upper chi-squared probability for one term, or for each order without a correction.</param>
    /// <param name="correction">Whether to allow for the number of optional terms at each order.</param>
    /// <param name="options">Controls for the all-order fits. The default checks for forced zeros.</param>
    /// <param name="cancellationToken">Cancels the fits.</param>
    /// <returns>One threshold for each order with an optional term, from the highest order to the lowest.</returns>
    /// <remarks>An order's ceiling is the deviance with every term up to that order, plus the chi-squared quantile on the
    /// degrees of freedom of all its optional terms. The thresholds do not count toward the limits of a later search.</remarks>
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
        var correct = correction == AitkinCorrection.TermCount;
        return Thresholds(candidates, (_, count) => (probability, correct ? count : 1), options, cancellationToken);
    }

    /// <summary>Computes the deviance ceiling for every optional order from a probability chosen for each.</summary>
    /// <param name="candidates">The family to search.</param>
    /// <param name="probabilities">The upper chi-squared probability for each optional order. Apply any correction first.
    /// Other orders are ignored.</param>
    /// <param name="options">Controls for the all-order fits. The default checks for forced zeros.</param>
    /// <param name="cancellationToken">Cancels the fits.</param>
    /// <returns>One threshold for each order with an optional term, from the highest order to the lowest.</returns>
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

        return Thresholds(candidates, (order, _) => (probabilities[order], 1), options, cancellationToken);
    }

    private static ImmutableArray<AitkinThreshold> Thresholds(CandidateSet candidates,
        Func<int, int, (double Probability, int FamilySize)> choose, LogLinearOptions? options, CancellationToken token)
    {
        options ??= DefaultTestOptions;
        options.Validate();
        var orders = candidates.OptionalOrders();
        var rows = ImmutableArray.CreateBuilder<AitkinThreshold>(orders.Length);
        TableFit? upper = null;
        foreach (var order in orders)
        {
            // No optional term lies between two listed orders, so one order's lower model is the next one's upper model.
            upper ??= FitRegular(candidates.AllOfOrder(order.Key), options, token);
            var lower = FitRegular(candidates.AllOfOrder(order.Key - 1), options, token);
            var count = order.Count();
            var (probability, size) = choose(order.Key, count);
            var cutoff = AitkinCutoff(lower, upper, probability, size);
            if (size > 1)
                probability = GammaFunctions.OneMinusExpNegative(-size * GammaFunctions.LogOnePlus(-probability));
            rows.Add(new AitkinThreshold(order.Key, count, probability, lower, upper,
                TableComparison.Nested(lower, upper, NestedStatistic.LikelihoodRatio), cutoff));
            upper = lower;
        }

        return rows.MoveToImmutable();
    }

    /// <summary>Finds the minimal adequate hierarchies by branching on each removable interaction of one order at a time.</summary>
    /// <param name="candidates">The largest starting model and terms that cannot be removed.</param>
    /// <param name="cutoffs">An absolute deviance ceiling for each optional order, such as the <see cref="AitkinThreshold.Cutoff"/>
    /// of each threshold from <see cref="AitkinThresholds"/>. Search proceeds from highest to lowest. Other orders are ignored.</param>
    /// <param name="options">Fit controls, comparison statistic for the trace and budgets. Only deviance determines adequacy.</param>
    /// <param name="cancellationToken">Cancellation stops the search without returning a partial result.</param>
    /// <remarks>The models do not depend on the order in which branches are visited. If a model kept at one order exceeds the
    /// ceiling for the next, the ceilings contradict each other and the search stops without a model. Ceilings from
    /// <see cref="AitkinThresholds"/> with the same fit controls do not.</remarks>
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

        // Every path to a subset removes the same number of terms. Process each subset only once,
        // but charge and record every attempt, including paths that reach a known subset.
        var frontier = new List<(BigInteger Mask, TableFit Fit, int Parent)> { (candidates.Full, start, -1) };
        for (var order = 0; order < orders.Length; order++)
        {
            var cutoff = thresholds[order];
            // A later ceiling can be lower than an earlier one. A model that exceeds it is not adequate at this order,
            // even if no more terms can be removed.
            if (frontier.Exists(branch => branch.Fit.Deviance > cutoff))
            {
                search.Stop = order == 0 ? $"The starting model exceeds the deviance ceiling for order {orders[order].Key}."
                    : $"A model kept at order {orders[order - 1].Key} exceeds the deviance ceiling for order {orders[order].Key}.";
                return search.Finish([]);
            }

            var queue = new Queue<(BigInteger Mask, TableFit Fit, int Parent)>(frontier);
            var visited = frontier.Select(branch => branch.Mask).ToHashSet();
            // Only a leaf checked through the last order can be reported if a budget runs out.
            frontier.Clear();
            var lastOrder = order == orders.Length - 1;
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
