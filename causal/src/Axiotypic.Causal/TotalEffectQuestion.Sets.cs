// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

public sealed partial class TotalEffectQuestion
{
    /// <summary>
    /// Returns whether any observed adjustment set exists. Tests the largest eligible set of ancestors once
    /// in linear time. Returns false for a latent endpoint.
    /// </summary>
    public bool HasAdjustmentSet() => IsSupported && Search().Exists();

    /// <summary>
    /// Finds one inclusion-minimal observed adjustment set in linear time. Returns a failing report when
    /// an endpoint is latent or no such set exists. This choice does not minimize size or variance.
    /// </summary>
    public AdjustmentCheck FindAdjustmentSet()
    {
        if (!IsSupported)
        {
            return new(this, [], Report);
        }

        var set = Search().Enumerate().FirstOrDefault();
        return set is null ? new(this, [], NoSet()) : CheckAdjustment(set);
    }

    /// <summary>
    /// Lists up to <paramref name="maxResults"/> inclusion-minimal observed adjustment sets.
    /// A zero limit tests existence without listing sets. A negative limit is invalid.
    /// </summary>
    /// <remarks>
    /// The number of sets can grow exponentially. The search uses declaration order to break ties and looks
    /// one set beyond the limit to distinguish an exact fit from a truncated result.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The limit is negative.</exception>
    public AdjustmentSets FindMinimalAdjustmentSets(int maxResults) =>
        FindMinimalAdjustmentSets(maxResults, CancellationToken.None);

    /// <inheritdoc cref="FindMinimalAdjustmentSets(int)"/>
    /// <exception cref="OperationCanceledException">
    /// The caller canceled the search, including the check for one more set. No partial list is returned.
    /// </exception>
    public AdjustmentSets FindMinimalAdjustmentSets(int maxResults, CancellationToken cancellationToken) =>
        FindMinimalAdjustmentSets(maxResults, null, cancellationToken);

    internal AdjustmentSets FindMinimalAdjustmentSets(int maxResults, Action<DagVariable>? expanding,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxResults);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsSupported)
        {
            return new([], false, false, Report);
        }

        var search = Search(expanding, cancellationToken);
        if (maxResults == 0)
        {
            var exists = search.Exists();
            cancellationToken.ThrowIfCancellationRequested();
            return new([], exists, !exists, exists ? Report : NoSet());
        }

        List<AdjustmentFormula> results = [];
        foreach (var set in search.Enumerate())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (results.Count == maxResults)
            {
                return new([.. results], true, false, Report);
            }

            var check = CheckAdjustment(set);
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(check.Formula ?? throw new InvalidOperationException("An adjustment separator failed its check."));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return results.Count == 0 ? new([], false, true, NoSet()) : new([.. results], true, true, Report);
    }

    /// <summary>
    /// Checks the parents of the variables on causal paths after the treatment, excluding the treatment
    /// and forbidden variables. Offers no formula without a causal path or when a required parent is latent.
    /// </summary>
    /// <remarks>
    /// Optimality concerns the asymptotic variance of a least-squares estimate in a fully observed linear model.
    /// See Henckel, Perković and Maathuis, https://doi.org/10.1111/rssb.12451.
    /// </remarks>
    public AdjustmentCheck FindOptimalAdjustmentSet()
    {
        if (!IsSupported || !HasCausalPath)
        {
            return new(this, null, Report);
        }

        return CheckAdjustment(Graph.Variables.Where(v => v == Outcome || IsMediator(v))
            .SelectMany(Graph.Parents).Where(v => v != Treatment && !Forbidden(v)));
    }

    private AdjustmentSearch Search(
        Action<DagVariable>? expanding = null, CancellationToken cancellationToken = default) =>
        new(_backDoor, Treatment, Outcome, Forbidden, expanding, cancellationToken);

    private AdjustmentReport NoSet() => new([.. Report.Diagnostics, new(Graph, AdjustmentCode.NoAdjustmentSet,
        [Treatment, Outcome], "No observed adjustment set identifies this effect. Consider other identification rules.")]);
}
