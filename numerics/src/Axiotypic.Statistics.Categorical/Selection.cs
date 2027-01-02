// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Exploratory hierarchical searches and tests for a prespecified term (Christensen, chapter 6).</summary>
/// <remarks>https://doi.org/10.1007/978-3-031-69038-9. Search probabilities do not account for model selection.</remarks>
public static partial class Selection
{
    private static readonly LogLinearOptions DefaultTestOptions = new() { BoundaryHandling = BoundaryHandling.Extend };

    /// <summary>Tests a prespecified linear hypothesis last, keeping every other free direction in the full fit.</summary>
    public static WaldTestResult TestLast(TableFit fit, LinearHypothesis hypothesis, CancellationToken cancellationToken = default) =>
        SamplingInference.From(fit, cancellationToken).WaldTest(hypothesis);

    /// <summary>Tests a maximal term after adjusting for the other terms of the full model.</summary>
    /// <exception cref="ArgumentException">The term cannot be removed, or the comparison is aliased or ineligible.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static ChiSquaredTestResult Partial(LogLinearSpec full, Generator term, NestedStatistic statistic,
        CancellationToken cancellationToken) => Partial(full, term, statistic, DefaultTestOptions, cancellationToken);

    /// <summary>Tests a maximal term using the supplied fit and support controls for both models.</summary>
    /// <remarks>Omitting the options requests a support check with <see cref="BoundaryHandling.Extend"/>.</remarks>
    /// <exception cref="ArgumentException">The term cannot be removed, the controls are invalid or the comparison is ineligible.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static ChiSquaredTestResult Partial(LogLinearSpec full, Generator term,
        NestedStatistic statistic = NestedStatistic.LikelihoodRatio, LogLinearOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(full);
        return Compare(full.Reduce(term), full, options ?? DefaultTestOptions, statistic, cancellationToken);
    }

    /// <summary>Tests the highest interaction in a margin against its proper subsets.</summary>
    /// <exception cref="ArgumentException">The margin omits a conditioning axis, the interaction is fixed, an offset
    /// would need to be marginalized, or the comparison is ineligible.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static ChiSquaredTestResult Marginal(LogLinearSpec experiment, Generator term,
        NestedStatistic statistic, CancellationToken cancellationToken) =>
        Marginal(experiment, term, statistic, DefaultTestOptions, cancellationToken);

    /// <summary>Tests an interaction in its margin using the supplied fit and support controls.</summary>
    /// <remarks>Omitting the options requests a support check with <see cref="BoundaryHandling.Extend"/>.
    /// Coding choices refer to the full experiment. Only choices for axes in the margin apply.</remarks>
    /// <exception cref="ArgumentException">The margin omits a conditioning axis, the experiment has an offset,
    /// the controls are invalid or the comparison is ineligible.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static ChiSquaredTestResult Marginal(LogLinearSpec experiment, Generator term,
        NestedStatistic statistic = NestedStatistic.LikelihoodRatio, LogLinearOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        ArgumentNullException.ThrowIfNull(term);
        options ??= DefaultTestOptions;
        if (experiment.Offset is not null)
            throw new ArgumentException("Supply a margin without offsets.", nameof(experiment));
        var table = experiment.Table.Project([.. term.Axes]);
        if (!experiment.Sample.FixedAxes.All(table.Axes.Contains))
            throw new ArgumentException("The margin must retain all fixed axes.", nameof(experiment));
        options.Validate();
        options.Coding.Bind(experiment.Table, nameof(options));
        var full = LogLinearSpec.Create(table, GeneratorSet.Maximal(term), TableModels.Plan(experiment.Sample),
            maxTerms: experiment.MaxTerms, maxColumns: experiment.MaxColumns);
        return Partial(full, term, statistic, options with { Coding = options.Coding.ForMargin(table) }, cancellationToken);
    }

    /// <summary>Tests all optional interactions of a given order together after all smaller terms.</summary>
    /// <exception cref="ArgumentException">The order is not positive or does not add estimable terms.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static ChiSquaredTestResult TestOrder(CandidateSet candidates, int order,
        NestedStatistic statistic, CancellationToken cancellationToken) =>
        TestOrder(candidates, order, statistic, DefaultTestOptions, cancellationToken);

    /// <summary>Tests all optional terms of one order using the supplied fit and support controls.</summary>
    /// <remarks>Omitting the options requests a support check with <see cref="BoundaryHandling.Extend"/>.</remarks>
    /// <exception cref="ArgumentException">The order is not positive, does not add estimable terms or the controls are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit is nonregular or fails.</exception>
    public static ChiSquaredTestResult TestOrder(CandidateSet candidates, int order,
        NestedStatistic statistic = NestedStatistic.LikelihoodRatio, LogLinearOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(order);
        return Compare(candidates.AllOfOrder(order - 1), candidates.AllOfOrder(order), options ?? DefaultTestOptions,
            statistic, cancellationToken);
    }

    private static ChiSquaredTestResult Compare(LogLinearSpec small, LogLinearSpec large, LogLinearOptions options,
        NestedStatistic statistic, CancellationToken token)
    {
        var reduced = FitRegular(small, options, token);
        return TableComparison.Nested(reduced, FitRegular(large, options, token), statistic);
    }

    private static TableFit FitRegular(LogLinearSpec spec, LogLinearOptions options, CancellationToken token) =>
        LogLinear.Fit(spec, options, token) switch
        {
            TableFitResult.Regular result => result.Fit,
            TableFitResult.Extended => throw new InvalidOperationException("A boundary fit has no ordinary test."),
            TableFitResult.Failure failure => throw new InvalidOperationException(FailureMessage(failure))
        };

    internal static string FailureMessage(TableFitResult.Failure failure)
    {
        var message = $"Fit failed ({failure.Error}).";
        if (failure.SupportFailure is not { } support)
            return message;
        var limit = support.Error switch
        {
            SupportError.CellLimit => nameof(SupportOptions.MaxCells),
            SupportError.ConstraintLimit => nameof(SupportOptions.MaxConstraints),
            SupportError.PivotLimit => nameof(SupportOptions.MaxPivots),
            SupportError.WorkspaceLimit => nameof(SupportOptions.MaxWorkspaceBytes),
            _ => null
        };
        return limit is null ? $"{message} {support.Error}."
            : $"{message} The support search needs {support.Requested}, exceeding {limit} of {support.Limit} ({support.Error}).";
    }

    // Compare the probabilities first. Even adjacent subnormal values can have the same logarithm.
    // When both round to one, the smaller lower tail wins. Use logs to separate tails that round alike.
    private static (double Probability, double Tail, double LogTail) ProbabilityRank(double p, ChiSquaredTestResult? test = null)
    {
        if (p == 1)
        {
            if (test is not { Statistic: > 0 } nearOne)
                return (1, 0, double.PositiveInfinity);

            var distribution = new ChiSquaredDistribution(nearOne.DegreesOfFreedom);
            var lower = distribution.CumulativeProbability(nearOne.Statistic);
            return (1, -lower, double.IsNormal(lower) ? 0 : -LogLowerTail(distribution, nearOne.Statistic));
        }

        if (double.IsNormal(p))
            return (p, 0, 0);

        // For a = df/2 and z = x/2, survival / density = x times the upper incomplete gamma fraction.
        if (test is not { } tiny || !double.IsFinite(tiny.Statistic))
            return (p, 0, Math.Log(p));
        var x = tiny.Statistic;
        var logDensity = new ChiSquaredDistribution(tiny.DegreesOfFreedom).LogDensity(x);
        return (p, 0, logDensity + Math.Log(x * GammaFunctions.Fraction(tiny.DegreesOfFreedom / 2.0, x / 2)));
    }

    private static double LogLowerTail(ChiSquaredDistribution distribution, double x)
    {
        // The lower incomplete gamma series gives CDF / density = (x/a) (1 + (x/2)/(a+1) + ...).
        // Keep x and the density separate because their product can round to zero.
        var a = distribution.DegreesOfFreedom / 2;
        var sum = 1.0;
        var term = 1.0;
        for (var n = 1; term > sum * GammaFunctions.Negligible; n++)
        {
            term *= (x / 2) / (a + n);
            sum += term;
        }

        return distribution.LogDensity(x) + Math.Log(x) + Math.Log(sum / a);
    }

    /// <summary>Starts at a specified hierarchy, by default the required terms for additions or the largest model for removal.</summary>
    /// <remarks>Ranks eligible moves by probability or criterion improvement. Exact ties keep the earlier term
    /// in table order within interaction order. Alternation checks both directions before stopping.
    /// The trace keeps the inputs needed to repeat the search, including the initial hierarchy if its fit fails.</remarks>
    /// <exception cref="ArgumentException">The start is outside the family or a control is invalid.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the search. No partial trace is returned.</exception>
    public static SearchTrace Stepwise(CandidateSet candidates, SearchDirection direction, SelectionOptions? options = null,
        LogLinearSpec? start = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (!Enum.IsDefined(direction))
            throw new ArgumentOutOfRangeException(nameof(direction));
        var mask = start is null ? direction == SearchDirection.Backward ? candidates.Full : candidates.Minimum
            : candidates.Mask(start, nameof(start));
        return Path(candidates, mask, direction, options ?? new(), SearchMethod.Stepwise, cancellationToken);
    }

    internal static SearchTrace Path(CandidateSet candidates, BigInteger mask, SearchDirection direction, SelectionOptions options,
        SearchMethod method, CancellationToken token)
    {
        options.Validate();
        var byEdge = method != SearchMethod.Stepwise;
        var search = new ModelSearch(candidates, options, method, token) { StepwiseDirection = byEdge ? null : direction };
        var current = search.Begin(mask);
        if (current is null)
            return search.Finish([]);

        double dispersion = 1;
        if (options.Rule == SelectionRule.Cp)
        {
            if (mask != candidates.Full && !search.Charge())
                return search.Finish([current]);
            var largest = search.Fit(candidates.Full, out var reason);
            if (largest is not null)
                dispersion = ModelCriteria.From(largest, largest, largest, options.Dispersion).Dispersion;
            if (largest is null || !double.IsFinite(dispersion) || dispersion <= 0)
            {
                search.Stop = largest is null ? reason : "Cₚ needs a reference with a positive residual scale.";
                return search.Finish([current]);
            }

            search.Dispersion = dispersion;
        }

        var byTest = options.Rule == SelectionRule.Significance;
        var add = direction != SearchDirection.Backward;
        var missed = false;
        var parent = -1;
        var seen = new HashSet<(BigInteger, bool)>();
        var leaders = new List<int>();
        while (search.Stop is null)
        {
            if (!seen.Add((mask, add)))
            {
                search.Stop = "The same model and direction recurred.";
                break;
            }

            leaders.Clear();
            var best = (double.PositiveInfinity, 0.0, 0.0);
            var cutoff = byTest ? (add ? options.Entry : options.Removal) : 0;
            var threshold = byTest ? ProbabilityRank(cutoff) : default;
            var next = mask;
            var winner = current;
            for (var i = 1; i < candidates.Largest.Terms.Count; i++)
            {
                var term = candidates.Largest.Terms[i];
                var bit = CandidateSet.Bit(i);
                if ((mask & bit).IsZero != add || (byEdge && term.Axes.Count != 2))
                    continue;
                if (!search.Charge())
                    break;

                var move = new SearchMove(parent, term, add, "");
                if (!(candidates.Minimum & bit).IsZero)
                {
                    search.Moves.Add(move with { Reason = "Required by the lower model or the sampling plan." });
                    continue;
                }

                if (!byEdge && !candidates.CanChange(mask, i, add))
                {
                    search.Moves.Add(move with { Reason = "Changing this term alone would violate hierarchy." });
                    continue;
                }

                var neighbor = byEdge ? candidates.WithoutEdge(mask, term) : mask ^ bit;
                if (method == SearchMethod.Wermuth && !ModelGraph.Analyze(candidates.Spec(neighbor)).IsDecomposable)
                {
                    search.Moves.Add(move with { Reason = "Deleting this edge would break decomposability." });
                    continue;
                }

                var fit = search.Fit(neighbor, out var reason);
                var test = fit is null ? null : search.Compare(add ? current : fit, add ? fit : current, out reason);
                if (fit is null || test is null)
                {
                    search.Moves.Add(move with { Reason = reason });
                    if (search.Stop is not null)
                        break;
                    continue;
                }

                (double Value, double Tail, double LogTail) score;
                bool eligible;
                if (byTest)
                {
                    var rank = ProbabilityRank(test.Value.PValue, test);
                    eligible = add ? rank.CompareTo(threshold) <= 0 : rank.CompareTo(threshold) > 0;
                    score = add ? rank : (-rank.Probability, -rank.Tail, -rank.LogTail);
                }
                else
                {
                    var delta = (fit.Deviance - current.Deviance) / dispersion + 2.0 * (fit.Rank - current.Rank);
                    eligible = delta < 0;
                    score = (delta, 0, 0);
                }

                move = move with
                {
                    Test = test,
                    Criterion = byTest ? null : score.Value,
                    Cutoff = cutoff,
                    Reason = eligible ? "Another move ranked higher." : "Did not pass the cutoff."
                };
                if (eligible && score.CompareTo(best) < 0)
                {
                    leaders.Clear();
                    best = score;
                    winner = fit;
                    next = neighbor;
                }
                if (eligible && score == best)
                    leaders.Add(search.Moves.Count);
                search.Moves.Add(move);
            }

            if (search.Stop is not null)
            {
                foreach (var index in leaders)
                    search.Moves[index] = search.Moves[index] with { Reason = "The candidate pass was incomplete." };
                break;
            }

            if (leaders.Count > 0)
            {
                // A later candidate may have outranked an earlier tie. Only the final leaders took part in the tie break.
                var choice = leaders[0];
                foreach (var index in leaders)
                {
                    var reason = index != choice ? "An earlier term won the tie."
                        : leaders.Count > 1 ? "First in term order among tied moves." : "Best eligible move.";
                    search.Moves[index] = search.Moves[index] with { Accepted = index == choice, Reason = reason };
                }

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
