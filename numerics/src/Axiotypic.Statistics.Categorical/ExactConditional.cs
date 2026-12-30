// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Exact inference from every table that shares some totals with the data.</summary>
/// <remarks>
/// <para>
/// Large-sample tests compare a statistic with a chi-squared distribution, which can be a poor match for small counts. These
/// tests instead visit each table with the same totals and add up exact probabilities. <see cref="ConditionalProblem"/> says
/// which totals are fixed and how likely each table is. Agresti (1992) reviews the method.
/// https://doi.org/10.1214/ss/1177011454
/// </para>
/// <para>
/// The number of tables grows fast with the counts and the number of cells. A search that would exceed its
/// <see cref="EnumerationBudget"/> stops, and there is then no p-value.
/// </para>
/// <para>
/// Without an offset the calculation uses whole numbers, so it finds every tie, and each probability is correct to the last
/// digit. With an offset, or if those numbers would have more than about 80,000 digits, it rounds. It then adds any outcome
/// that might tie to the p-value, and <see cref="ConditionalTest.UnresolvedProbability"/> tells how much that added.
/// </para>
/// </remarks>
public static class ExactConditional
{
    /// <summary>Lists every table with the fixed totals, and its probability.</summary>
    /// <param name="problem">The totals, with or without an observed table.</param>
    /// <param name="budget">The limits on the search, or null for the defaults.</param>
    /// <param name="cancellationToken">A token that can stop the search.</param>
    /// <remarks>This keeps every table. <see cref="Test"/> keeps none, so it can use a table count that does not fit here.
    /// </remarks>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    /// <exception cref="OverflowException">A fixed sum is too large to follow with 64-bit integers, or the offsets or counts
    /// are too large to weigh the tables accurately.</exception>
    public static EnumerationResult Enumerate(ConditionalProblem problem, EnumerationBudget? budget = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(problem);
        var (search, weights) = Start(problem, budget, cancellationToken);
        if (weights is null)
            return new EnumerationResult.Failure(search);

        var observed = problem.Observed;
        var tables = new List<long[]>();
        var masses = new List<Mass>();
        int? position = null;
        // Two references and an object header, and as much again for the spare room in the lists.
        var bytes = weights.WeightBytes + (sizeof(long) * (long)problem.Size) + 80;
        while (search.MoveNext())
        {
            if (!search.Reserve(bytes))
                break;
            var table = new long[problem.Size];
            for (var i = 0; i < problem.Cells.Length; i++)
                table[problem.Cells[i]] = search.Table[i];
            if (observed is not null && observed.Counts.SequenceEqual(table))
                position = tables.Count;
            tables.Add(table);
            masses.Add(weights.Weigh(search.Table));
        }

        return search.Error is not null ? new EnumerationResult.Failure(search)
            : new EnumerationResult.Complete(search, new ConditionalDistribution([.. tables], [.. masses], position));
    }

    /// <summary>Tests whether the observed table is unusual among the tables with the same totals.</summary>
    /// <param name="problem">The totals and the observed table.</param>
    /// <param name="ordering">What makes a table more extreme.</param>
    /// <param name="budget">The limits on the search, or null for the defaults.</param>
    /// <param name="cancellationToken">A token that can stop the search.</param>
    /// <returns>The p-value, or the reason why the search was not complete.</returns>
    /// <remarks>
    /// <see cref="TableOrdering.Pearson"/> and <see cref="TableOrdering.Deviance"/> need fitted counts that are fractions of
    /// the totals, so that ties can be found. This takes a decomposable model with no offset, in which every cell is possible.
    /// <see cref="ModelGraph.IsDecomposable"/> tells whether a model is decomposable. Independence in a two-way table is.
    /// </remarks>
    /// <exception cref="ArgumentException">There is no observed table, or the ordering needs fitted counts that the problem
    /// does not give.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The ordering is unknown.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    /// <exception cref="OverflowException">A fixed sum is too large to follow with 64-bit integers, or the offsets or counts
    /// are too large to weigh the tables accurately.</exception>
    public static ExactResult Test(ConditionalProblem problem, TableOrdering ordering, EnumerationBudget? budget = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(problem);
        if (ordering is < TableOrdering.Probability or > TableOrdering.Deviance)
            throw new ArgumentOutOfRangeException(nameof(ordering), ordering, "The ordering is unknown.");
        var counts = problem.ObservedCounts(nameof(problem));
        var graph = ordering == TableOrdering.Probability ? null : CheckFittedCounts(problem, nameof(problem));
        var (search, weights) = Start(problem, budget, cancellationToken);
        if (weights is null)
            return new ExactResult.Failure(search);

        var statistic = graph is null ? null : new TableStatistic(problem.Spec!, graph, ordering == TableOrdering.Pearson);
        var observed = weights.Weigh(counts);
        Mass total = default, tail = default, unresolved = default;
        while (search.MoveNext())
        {
            var mass = weights.Weigh(search.Table);
            total += mass;
            // A less likely table is more extreme, and so is one with a larger statistic.
            int? order = search.Table.SequenceEqual(counts) ? 0
                : statistic is null ? -Mass.Compare(mass, observed, weights.RelativeError)
                : statistic.Compare(search.Table);
            if (order is null)
                unresolved += mass;
            if (order is null or >= 0)
                tail += mass;
        }

        return search.Error is not null ? new ExactResult.Failure(search)
            : new ExactResult.Complete(search, new ConditionalTest(tail.Over(total), observed.Over(total),
                unresolved.Over(total), search.TableCount, statistic?.Observed()));
    }

    // The weights are null if the search has stopped already.
    private static (TableSearch Search, TableWeights? Weights) Start(ConditionalProblem problem, EnumerationBudget? budget,
        CancellationToken cancellationToken)
    {
        budget ??= new EnumerationBudget();
        budget.Validate();
        var search = new TableSearch(problem, budget, cancellationToken);
        return (search, search.Start() ? TableWeights.Create(problem, search) : null);
    }

    // Refuse a model whose fitted counts are not known to be products and quotients of its totals.
    private static ModelGraph CheckFittedCounts(ConditionalProblem problem, string parameter)
    {
        if (problem.Spec is not { } spec)
            throw Refuse("a log-linear model");
        if (problem.CellOffset() is not null)
            throw Refuse("a model without an offset");
        for (var cell = 0; cell < problem.Size; cell++)
        {
            if (!spec.Table.Support[cell])
                throw Refuse("a table without impossible cells");
        }

        var graph = ModelGraph.Analyze(spec);
        return graph.IsDecomposable ? graph : throw Refuse("a decomposable model");

        ArgumentException Refuse(string need) => new($"The Pearson and deviance orders need {need}.", parameter);
    }
}
