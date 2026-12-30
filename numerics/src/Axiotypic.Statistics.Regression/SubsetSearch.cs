// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Ranks logistic regression models formed by retaining whole terms.</summary>
/// <remarks>
/// <para>
/// The intercept, if present, and any forced terms stay in every model. Keeping an interaction keeps its
/// main effects. Every model uses the same observations, encoding and offsets. There must be at least one
/// column in each model. At most 20 terms may be optional, since enumeration can visit 2ⁿ models for n terms.
/// </para>
/// <para>
/// See chapters 4 and 11 of <see href="https://doi.org/10.1007/978-3-031-69038-9">Christensen (2025)</see>.
/// Selection on the same observations can bias estimates and invalidate ordinary tests of the selected terms.
/// </para>
/// </remarks>
public sealed class SubsetSearch
{
    private SubsetSearch(SubsetCriterion criterion, ImmutableArray<BinarySubset> ranked,
        ImmutableArray<BinarySubset> failures, int evaluated, int prunedBranches, double? dispersion)
    {
        Criterion = criterion;
        Ranked = ranked;
        Failures = failures;
        Evaluated = evaluated;
        PrunedBranches = prunedBranches;
        Dispersion = dispersion;
    }

    /// <summary>Gets the ranking criterion.</summary>
    public SubsetCriterion Criterion { get; }

    /// <summary>Gets the requested number of successful models, best first, or all if fewer succeeded.
    /// Exact ties favor fewer columns and then earlier terms in the original schema.</summary>
    public ImmutableArray<BinarySubset> Ranked { get; }

    /// <summary>Gets every unsuccessful evaluation in search order, outside the limit on successful models.</summary>
    public ImmutableArray<BinarySubset> Failures { get; }

    /// <summary>Gets the number of models evaluated, including failures and successes outside the requested list.</summary>
    public int Evaluated { get; }

    /// <summary>Gets the number of branches skipped by the bound. A branch may contain several models.</summary>
    public int PrunedBranches { get; }

    /// <summary>Gets the common scale for Cₚ, or null for other criteria.</summary>
    public double? Dispersion { get; }

    /// <summary>Fits each model by maximum likelihood and ranks by −2 log likelihood + 2k for k columns.</summary>
    /// <param name="full">Complete fixed-effects binomial specification. It need not have a finite fit.</param>
    /// <param name="forced">Distinct terms of the full schema to keep in addition to any intercept.</param>
    /// <param name="keep">Maximum number of successes to return across all sizes.</param>
    /// <param name="options">Solver controls for each refit, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops enumeration or a fit.</param>
    /// <exception cref="ArgumentException">The specification or forced terms are invalid, or more than 20 terms are optional.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is not positive or a solver option is invalid.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public static SubsetSearch Exact(RegressionSpec full, IReadOnlyList<Term>? forced = null, int keep = int.MaxValue,
        CountFitOptions? options = null, CancellationToken cancellationToken = default) =>
        Run(full, forced, keep, SubsetCriterion.Aic, options, null, null, cancellationToken);

    /// <summary>Ranks by the efficient score statistic for adding each subset to the forced model.</summary>
    /// <remarks>
    /// Only the forced model needs a finite fit. It must have at least one term, which can be the intercept.
    /// Its own score is zero. Compare models of equal size since the statistic tends to increase with size.
    /// If the forced model fails, all candidates report its failure.
    /// </remarks>
    /// <param name="full">Complete fixed-effects binomial specification.</param>
    /// <param name="forced">Distinct terms of the full schema to keep in addition to any intercept.</param>
    /// <param name="keep">Maximum number of successes to return across all sizes.</param>
    /// <param name="options">Solver controls for the forced model, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops enumeration or the fit.</param>
    /// <exception cref="ArgumentException">The specification or forced terms are invalid, the forced model is empty,
    /// or more than 20 terms are optional.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is not positive or a solver option is invalid.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public static SubsetSearch Score(RegressionSpec full, IReadOnlyList<Term>? forced = null, int keep = int.MaxValue,
        CountFitOptions? options = null, CancellationToken cancellationToken = default) =>
        Run(full, forced, keep, SubsetCriterion.Score, options, null, null, cancellationToken);

    /// <summary>Ranks one-step fits by Cₚ = weighted residual sum of squares / dispersion − n + 2k.</summary>
    /// <remarks>
    /// All candidates use the same working response and weights at the full fit. Here n counts design rows
    /// and k counts columns. Regrouping the trials can change the criterion.
    /// See <see href="https://doi.org/10.1080/00401706.1973.10489103">Mallows (1973)</see> and
    /// <see href="https://doi.org/10.1080/00401706.1974.10489231">Furnival and Wilson (1974)</see>.
    /// </remarks>
    /// <param name="full">Full logistic fit with training rows and positive working variances.</param>
    /// <param name="forced">Distinct terms of the full schema to keep in addition to any intercept.</param>
    /// <param name="keep">Maximum number of successes to return across all sizes.</param>
    /// <param name="dispersion">Common scale, by default the known binomial dispersion of one. To estimate it,
    /// supply the full Pearson sum of squares divided by the full residual degrees of freedom.</param>
    /// <param name="useBounds">Use Leaps and Bounds to skip branches that cannot enter the requested list.
    /// False enumerates all candidates.</param>
    /// <param name="cancellationToken">Stops enumeration or a fit.</param>
    /// <exception cref="ArgumentException">The forced terms are invalid, more than 20 terms are optional,
    /// or a row has no finite working response or positive working variance.</exception>
    /// <exception cref="InvalidOperationException">The full fit has no training data.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit or dispersion is not positive, or the dispersion is infinite.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public static SubsetSearch WorkingResponse(BinomialFit full, IReadOnlyList<Term>? forced = null, int keep = int.MaxValue,
        double dispersion = 1, bool useBounds = true, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(full);
        if (!(dispersion > 0 && double.IsFinite(dispersion)))
        {
            throw new ArgumentOutOfRangeException(nameof(dispersion));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Run(full.Specification, forced, keep, SubsetCriterion.Cp, null, new WorkingModel(full, dispersion),
            useBounds ? dispersion : null, cancellationToken);
    }

    private static SubsetSearch Run(RegressionSpec full, IReadOnlyList<Term>? forced, int keep,
        SubsetCriterion criterion, CountFitOptions? options, WorkingModel? working, double? boundScale,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(full);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(keep);
        cancellationToken.ThrowIfCancellationRequested();
        options ??= new();
        options.Validate();
        if (full.Response is not BinomialResponse counts || full.Varying.Count != 0 || full.Missing.Count != 0
            || counts.Trials.Contains(0))
        {
            throw new ArgumentException("Use complete binomial data with positive trials and fixed effects.", nameof(full));
        }

        var terms = full.Design.Schema.Terms.ToImmutableArray();
        var optional = Optional(full.Design.Schema, forced);
        if (criterion == SubsetCriterion.Score && optional.Length == terms.Length)
        {
            throw new ArgumentException("The score test needs an intercept or another forced term.", nameof(forced));
        }

        var reference = criterion == SubsetCriterion.Score
            ? FitReference(full, terms, optional, options, cancellationToken) : default;
        var failures = ImmutableArray.CreateBuilder<BinarySubset>();
        var order = Comparer<BinarySubset>.Create((a, b) => Compare(a, b, criterion));
        var best = new PriorityQueue<BinarySubset, BinarySubset>(Comparer<BinarySubset>.Create((a, b) => order.Compare(b, a)));
        var evaluated = 0;
        var pruned = 0;
        Visit(full, terms, 0);
        return new SubsetSearch(criterion, [.. best.UnorderedItems.Select(item => item.Element).Order(order)],
            failures.ToImmutable(), evaluated, pruned, working?.Dispersion);

        void Visit(RegressionSpec spec, ImmutableArray<Term> retained, int start)
        {
            cancellationToken.ThrowIfCancellationRequested();
            evaluated++;
            var candidate = Evaluate(spec, retained);
            if (candidate.Status != FitStatus.Success)
            {
                failures.Add(candidate);
            }
            else if (best.Count < keep)
            {
                best.Enqueue(candidate, candidate);
            }
            else
            {
                best.EnqueueDequeue(candidate, candidate);
            }

            if (retained.Length == 1)
            {
                return;
            }

            // Each descendant deletes columns from this fixed least-squares problem. Its residual sum of
            // squares can only increase. Charge only for the columns it can no longer delete.
            var minimum = spec.Design.ColumnCount;
            for (var i = start; i < optional.Length; i++)
            {
                minimum -= optional[i].ColumnIndices.Count;
            }

            for (var i = start; i < optional.Length; i++)
            {
                var term = optional[i];
                if (boundScale is double scale && best.Count == keep && candidate.Statistic is double squares)
                {
                    var lower = squares / scale - full.Design.RowCount + 2.0 * Math.Max(1, minimum);
                    var cutoff = best.Peek().Value!.Value;
                    // Keep ties and allow for rounding in the sum and the subtraction of n.
                    if (lower > cutoff + 1e-10 * (full.Design.RowCount + Math.Abs(cutoff)))
                    {
                        pruned++;
                        break;
                    }
                }

                minimum += term.ColumnIndices.Count;
                if (Required(term, retained))
                {
                    continue;
                }

                var index = retained.IndexOf(term);
                Visit(spec.Without(spec.Design.Schema.Terms[index]), retained.RemoveAt(index), i + 1);
            }
        }

        BinarySubset Evaluate(RegressionSpec spec, ImmutableArray<Term> retained)
        {
            try
            {
                if (working is not null)
                {
                    return working.Fit(spec, retained, cancellationToken);
                }

                if (criterion == SubsetCriterion.Score)
                {
                    if (reference.Value is not BinomialFit fit)
                    {
                        return new(retained, reference.Status);
                    }

                    var score = fit.Rank == spec.Design.ColumnCount ? 0 : ScoreTest.Compare(fit, spec).Statistic;
                    return double.IsFinite(score) ? new(retained, FitStatus.Success, score, score)
                        : new(retained, FitStatus.NotConverged);
                }

                var result = GeneralizedLinearModel.FitBinomial(spec, options, cancellationToken).Result;
                return result.Value is BinomialFit exact
                    ? new(retained, FitStatus.Success, 2 * (exact.Rank - exact.LogLikelihood), exact.Deviance, exact.Coefficients)
                    : new(retained, result.Status);
            }
            catch (ArgumentException error) when (criterion == SubsetCriterion.Score && error.ParamName == "full")
            {
                // The models are nested by construction. CountScore refuses a dependent weighted design.
                return new(retained, FitStatus.RankDeficient);
            }
            catch (OverflowException)
            {
                return new(retained, FitStatus.NotConverged);
            }
        }
    }

    private static Term[] Optional(DesignSchema schema, IReadOnlyList<Term>? forced)
    {
        var required = new HashSet<Term>();
        foreach (var term in forced ?? [])
        {
            if (term is null || term.Owner != schema || !required.Add(term))
            {
                throw new ArgumentException("Supply distinct terms from the full model.", nameof(forced));
            }
        }

        // Remove products first, even in a formula that lists them before their main effects.
        var optional = schema.Terms.Where(term => term.Kind != TermKind.Intercept && !required.Contains(term)
            && !Required(term, required)).OrderByDescending(term => term.Kind == TermKind.Interaction).ToArray();
        if (optional.Length > 20)
        {
            throw new ArgumentException("Choose at most 20 optional terms.", nameof(forced));
        }

        return optional;
    }

    private static bool Required(Term term, IEnumerable<Term> retained) => term.Inputs.Count == 1
        && retained.Any(other => other.Kind == TermKind.Interaction && other.Inputs.Contains(term.Inputs[0]));

    private static FitResult<BinomialFit> FitReference(RegressionSpec full, ImmutableArray<Term> retained,
        Term[] optional, CountFitOptions options, CancellationToken cancellationToken)
    {
        var spec = full;
        foreach (var term in optional)
        {
            var index = retained.IndexOf(term);
            spec = spec.Without(spec.Design.Schema.Terms[index]);
            retained = retained.RemoveAt(index);
        }

        return GeneralizedLinearModel.FitBinomial(spec, options, cancellationToken).Result;
    }

    private static int Compare(BinarySubset a, BinarySubset b, SubsetCriterion criterion)
    {
        var comparison = Nullable.Compare(a.Value, b.Value);
        if (comparison != 0)
        {
            return criterion == SubsetCriterion.Score ? -comparison : comparison;
        }

        comparison = a.ParameterCount.CompareTo(b.ParameterCount);
        for (var i = 0; comparison == 0 && i < Math.Min(a.Terms.Length, b.Terms.Length); i++)
        {
            comparison = a.Terms[i].Id.CompareTo(b.Terms[i].Id);
        }

        return comparison != 0 ? comparison : a.Terms.Length.CompareTo(b.Terms.Length);
    }

    private sealed class WorkingModel
    {
        private readonly GaussianResponse _response;
        private readonly ObservationWeights _weights;

        internal WorkingModel(BinomialFit full, double dispersion)
        {
            Dispersion = dispersion;
            var spec = full.Specification;
            var values = new double[full.ObservationCount];
            var weights = new double[values.Length];
            for (var i = 0; i < values.Length; i++)
            {
                var row = full.Rows[i];
                weights[i] = row.RootWeight * row.RootWeight;
                // The score includes the offset. Use the solver's offset-free Xβ to avoid cancellation
                // between the rounded intercept and the contribution of a predictor far from zero.
                values[i] = full.Predictors[i] + row.Score / weights[i];
                if (!double.IsFinite(values[i]) || weights[i] == 0)
                {
                    throw new ArgumentException($"Row {i} has no finite working response with positive weight.", nameof(full));
                }
            }

            _response = new GaussianResponse(spec.Response.Name, values, nameof(full));
            _weights = ObservationWeights.Precision(weights);
        }

        internal double Dispersion { get; }

        internal BinarySubset Fit(RegressionSpec spec, ImmutableArray<Term> terms, CancellationToken cancellationToken)
        {
            // A distant origin can make a slope look like a copy of the intercept in the rank
            // check. Shift before both the check and the fit, then undo the shift in the intercept.
            var design = spec.Design;
            var origins = design.Schema.Terms[0].Kind == TermKind.Intercept ? new double[design.ColumnCount] : [];
            var moved = origins.Length > 1 ? PredictorOrigins.Move(design, origins) : null;
            var model = GlmSpec.Create(moved ?? design, _response, MeanLink.Identity, VarianceLaw.Constant, weights: _weights);
            var result = WeightedGlm.Fit(model, _weights, new(), new(cancellationToken));
            if (result.Value is not WeightedSolution solution)
            {
                return new(terms, result.Status);
            }

            if (moved is not null)
            {
                var coefficients = solution.Coefficients;
                coefficients[0] = SpectralProduct.Difference(coefficients[0], origins, coefficients, out _);
            }

            var cp = solution.Deviance / Dispersion - design.RowCount + 2.0 * design.ColumnCount;
            return double.IsFinite(cp)
                ? new(terms, FitStatus.Success, cp, solution.Deviance, spec.Design.Schema.BindCoefficients(solution.Coefficients))
                : new(terms, FitStatus.NotConverged);
        }
    }
}
