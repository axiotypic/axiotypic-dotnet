// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Exploratory hierarchical searches and tests for a prespecified term (Christensen, chapter 6).</summary>
/// <remarks>https://doi.org/10.1007/978-3-031-69038-9. Search probabilities do not account for model selection.</remarks>
public static partial class Selection
{
    /// <summary>Tests a prespecified linear hypothesis last, keeping every other free direction in the full fit.</summary>
    public static WaldTestResult TestLast(TableFit fit, LinearHypothesis hypothesis, CancellationToken cancellationToken = default) =>
        SamplingInference.From(fit, cancellationToken).WaldTest(hypothesis);

    /// <summary>Tests a maximal term after adjusting for the other terms of the full model.</summary>
    /// <exception cref="ArgumentException">The term cannot be removed, or the comparison is aliased or ineligible.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static ChiSquaredTestResult Partial(LogLinearSpec full, Generator term, NestedStatistic statistic = NestedStatistic.LikelihoodRatio,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(full);
        return Compare(full.Reduce(term), full, statistic, cancellationToken);
    }

    /// <summary>Tests the highest interaction in a margin against its proper subsets.</summary>
    /// <exception cref="ArgumentException">The margin omits a conditioning axis, the interaction is fixed, an offset
    /// would need to be marginalized, or the comparison is ineligible.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static ChiSquaredTestResult Marginal(LogLinearSpec experiment, Generator term,
        NestedStatistic statistic = NestedStatistic.LikelihoodRatio, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        ArgumentNullException.ThrowIfNull(term);
        if (experiment.Offset is not null || !experiment.Sample.FixedAxes.All(term.Axes.Contains))
            throw new ArgumentException("Supply a margin without offsets that retains all fixed axes.", nameof(experiment));
        var table = experiment.Table.Project([.. term.Axes]);
        var full = LogLinearSpec.Create(table, GeneratorSet.Maximal(term), TableModels.Plan(experiment.Sample),
            maxTerms: experiment.MaxTerms, maxColumns: experiment.MaxColumns);
        return Partial(full, term, statistic, cancellationToken);
    }

    /// <summary>Tests all optional interactions of a given order together after all smaller terms.</summary>
    /// <exception cref="ArgumentException">The order is not positive or does not add estimable terms.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static ChiSquaredTestResult TestOrder(CandidateSet candidates, int order,
        NestedStatistic statistic = NestedStatistic.LikelihoodRatio, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(order);
        return Compare(candidates.AllOfOrder(order - 1), candidates.AllOfOrder(order), statistic, cancellationToken);
    }

    private static ChiSquaredTestResult Compare(LogLinearSpec small, LogLinearSpec large, NestedStatistic statistic, CancellationToken token)
    {
        var options = new LogLinearOptions { Boundary = BoundaryPolicy.Extend };
        TableFit Fit(LogLinearSpec spec) => LogLinear.Fit(spec, options, token) switch
        {
            TableFitResult.Regular result => result.Fit,
            TableFitResult.Extended => throw new InvalidOperationException("A boundary fit has no ordinary test."),
            TableFitResult.Failure failure => throw new InvalidOperationException($"Fit failed ({failure.Error}).")
        };

        return TableComparison.Nested(Fit(small), Fit(large), statistic);
    }

    /// <summary>Starts at a specified hierarchy, by default the required terms for additions or the largest model for removal.</summary>
    /// <remarks>Ranks eligible moves by probability or criterion improvement. Exact ties keep the earlier term
    /// in table order within interaction order. Alternation checks both directions before stopping.</remarks>
    /// <exception cref="ArgumentException">The start is outside the family or a control is invalid.</exception>
    public static SearchTrace Stepwise(CandidateSet candidates, SearchDirection direction, SelectionOptions? options = null,
        LogLinearSpec? start = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (!Enum.IsDefined(direction))
            throw new ArgumentOutOfRangeException(nameof(direction));
        var mask = start is null ? direction == SearchDirection.Backward ? candidates.Full : candidates.Minimum
            : candidates.Mask(start, nameof(start));
        return Path(candidates, mask, direction, options ?? new(), null, cancellationToken);
    }

    internal static SearchTrace Path(CandidateSet candidates, BigInteger mask, SearchDirection direction, SelectionOptions options,
        bool? decomposable, CancellationToken token)
    {
        options.Validate();
        var search = new ModelSearch(candidates, options, token);
        search.Charge();
        var current = search.Start = search.Fit(mask, out var reason);
        if (current is null)
        {
            search.Stop = reason;
            return search.Finish([]);
        }

        double dispersion = 1;
        if (options.Rule == SelectionRule.Cp)
        {
            if (mask != candidates.Full && !search.Charge())
                return search.Finish([current]);
            var largest = search.Fit(candidates.Full, out reason);
            if (largest is not null)
                dispersion = ModelCriteria.From(largest, largest, largest, options.Dispersion).Dispersion;
            if (largest is null || !double.IsFinite(dispersion))
            {
                search.Stop = largest is null ? reason : "Cₚ needs a reference with a positive residual scale.";
                return search.Finish([current]);
            }
        }

        var add = direction != SearchDirection.Backward;
        var missed = false;
        var parent = -1;
        var seen = new HashSet<(BigInteger, bool)>();
        while (search.Stop is null)
        {
            if (!seen.Add((mask, add)))
            {
                search.Stop = "The same model and direction recurred.";
                break;
            }

            var best = double.PositiveInfinity;
            var choice = -1;
            var next = mask;
            var winner = current;
            for (var i = 1; i < candidates.Largest.Terms.Count; i++)
            {
                var term = candidates.Largest.Terms[i];
                var bit = CandidateSet.Bit(i);
                if ((mask & bit).IsZero != add || (decomposable.HasValue && term.Axes.Count != 2))
                    continue;
                if (!search.Charge())
                    break;

                var move = new SearchMove(parent, term, add, "");
                if (!(candidates.Minimum & bit).IsZero)
                {
                    search.Moves.Add(move with { Reason = "Required by the lower model or the sampling plan." });
                    continue;
                }

                if (!decomposable.HasValue && !candidates.CanChange(mask, i, add))
                {
                    search.Moves.Add(move with { Reason = "Changing this term alone would violate hierarchy." });
                    continue;
                }

                var neighbor = decomposable.HasValue ? candidates.WithoutEdge(mask, term) : mask ^ bit;
                if (decomposable == true && !ModelGraph.Analyze(candidates.Spec(neighbor)).IsDecomposable)
                {
                    search.Moves.Add(move with { Reason = "Deleting this edge would break decomposability." });
                    continue;
                }

                var fit = search.Fit(neighbor, out reason);
                var test = fit is null ? null : search.Compare(add ? current : fit, add ? fit : current, out reason);
                if (fit is null || test is null)
                {
                    search.Moves.Add(move with { Reason = reason });
                    if (search.Stop is not null)
                        break;
                    continue;
                }

                var delta = (fit.Deviance - current.Deviance) / dispersion + 2.0 * (fit.Rank - current.Rank);
                var probability = test.Value.PValue;
                var byTest = options.Rule == SelectionRule.Significance;
                var score = byTest ? (add ? probability : -probability) : delta;
                var eligible = byTest ? (add ? probability <= options.Entry : probability > options.Removal) : delta < 0;
                move = move with
                {
                    Test = test,
                    Criterion = byTest ? null : delta,
                    Cutoff = byTest ? (add ? options.Entry : options.Removal) : 0,
                    Reason = eligible ? "Another move ranked higher." : "Did not pass the cutoff."
                };
                if (eligible && score < best)
                {
                    choice = search.Moves.Count;
                    best = score;
                    winner = fit;
                    next = neighbor;
                }
                else if (eligible && score == best)
                    move = move with { Reason = "An earlier term won the tie." };
                search.Moves.Add(move);
            }

            if (search.Stop is not null)
            {
                if (choice >= 0)
                    search.Moves[choice] = search.Moves[choice] with { Reason = "The candidate pass was incomplete." };
                break;
            }

            if (choice >= 0)
            {
                search.Moves[choice] = search.Moves[choice] with { Accepted = true, Reason = "Best eligible move." };
                parent = choice;
                current = winner;
                mask = next;
                missed = false;
            }
            else if (direction != SearchDirection.Alternating || missed)
                break;
            else
                missed = true;

            if (direction == SearchDirection.Alternating)
                add = !add;
        }

        return search.Finish([current]);
    }
}
