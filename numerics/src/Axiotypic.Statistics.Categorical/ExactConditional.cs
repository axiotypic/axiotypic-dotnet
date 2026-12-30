// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Exact inference from every table that shares some totals with the data.</summary>
/// <remarks>
/// <para>
/// Large-sample tests compare a statistic with a chi-squared distribution, which can be a poor match for small counts. These
/// tests instead visit each table with the same totals and add up exact probabilities. <see cref="ConditionalProblem"/> says
/// which totals are fixed and how likely each table is.
/// <see href="https://doi.org/10.1214/ss/1177011454">Agresti (1992)</see> reviews the method.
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

        if (search.Error is not null)
            return new EnumerationResult.Failure(search);
        var distribution = new ConditionalDistribution([.. tables], [.. masses], weights.RelativeError, position);
        cancellationToken.ThrowIfCancellationRequested();
        return new EnumerationResult.Complete(search, distribution);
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

        var statistic = graph is null ? null
            : TableStatistic.Create(problem.Spec!, graph, ordering == TableOrdering.Pearson, search, cancellationToken);
        if (search.Error is not null)
            return new ExactResult.Failure(search);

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
            if (search.Error is not null)
                break;
            if (order is null)
                unresolved += mass;
            if (order is null or >= 0)
                tail += mass;
        }

        if (search.Error is not null)
            return new ExactResult.Failure(search);
        var test = new ConditionalTest(tail.Over(total), observed.Over(total), unresolved.Over(total), search.TableCount)
        {
            Ordering = ordering,
            Statistic = statistic?.Observed(),
        };
        cancellationToken.ThrowIfCancellationRequested();
        return new ExactResult.Complete(search, test);
    }

    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the first argument separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Tests whether a model needs some additional statistics.</summary>
    /// <param name="reduced">The smaller model, as the totals that it fixes, and the observed table.</param>
    /// <param name="additional">The statistics that the larger model adds.</param>
    /// <param name="tail">
    /// The values to treat as extreme. <see cref="ExactTail.Lower"/>, <see cref="ExactTail.Upper"/> and
    /// <see cref="ExactTail.Doubled"/> need exactly one additional statistic.
    /// </param>
    /// <param name="budget">The limits on the search, or null for the defaults.</param>
    /// <param name="cancellationToken">A token that can stop the search.</param>
    /// <returns>The p-value, or the reason why the search was not complete. <see cref="ConditionalTest.OutcomeCount"/> is the
    /// number of different values, and <see cref="ExactResult.TableCount"/> the number of tables.</returns>
    /// <remarks>
    /// <para>
    /// The larger model depends on the counts only through the totals of the smaller one and the additional statistics. If
    /// the smaller model is true, the totals say nothing about the statistics beyond the tables that they allow. So this
    /// visits those tables, adds up the probabilities of tables with the same statistics, and compares the sums.
    /// </para>
    /// <para>
    /// With one additional statistic, a large value points to a positive coefficient in the larger model, and a small one to a
    /// negative coefficient. <see cref="Enumerate"/> and <see cref="ConditionalDistribution.GroupBy"/> give the distribution
    /// of the statistics itself.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">There is no observed table, the statistics are for another number of cells, the
    /// tail needs one statistic, or every additional statistic follows from the fixed totals.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tail is unknown.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    /// <exception cref="OverflowException">A sum is too large to follow with 64-bit integers, or the offsets or counts are too
    /// large to weigh the tables accurately.</exception>
    public static ExactResult Compare(ConditionalProblem reduced, IntegerStatistics additional, ExactTail tail,
        EnumerationBudget? budget = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(additional);
        ConditionalDistribution.CheckTail(tail, additional.Count, nameof(tail));
        if (reduced.Observed is null)
            throw new ArgumentException("A test needs an observed table, and this problem has only margins.", nameof(reduced));
        if (additional.CellCount != reduced.Size)
        {
            throw new ArgumentException(
                $"The statistics are for {additional.CellCount} cells. The table has {reduced.Size}.", nameof(additional));
        }

        return Compare(reduced, reduced.Replace(additional), tail, budget, (fixedSums, added) =>
        {
            var before = fixedSums.Rank;
            fixedSums.Add(added, cancellationToken);
            if (fixedSums.Rank == before)
                throw new ArgumentException("Every additional statistic follows from the fixed totals.", nameof(additional));
        }, cancellationToken);
    }

    /// <summary>Tests a log-linear model against a larger one that contains it.</summary>
    /// <param name="reduced">The smaller model, which is the null hypothesis.</param>
    /// <param name="full">The larger model of the same table, with the same offset and sampling plan.</param>
    /// <param name="budget">The limits on the search, or null for the defaults.</param>
    /// <param name="cancellationToken">A token that can stop the search.</param>
    /// <returns>The p-value, or the reason why the search was not complete.</returns>
    /// <remarks>
    /// This compares the totals that determine the fit of the larger model, among the tables with the same totals for the
    /// smaller one. The p-value covers every set of totals that is no more likely than the observed one, which is
    /// <see cref="ExactTail.ProbabilityOrder"/>. Two models that differ in one statistic have a direction too. To use it,
    /// give that statistic to the other overload.
    /// </remarks>
    /// <exception cref="ArgumentException">The models are not for the same experiment, the larger one does not contain the
    /// smaller one, or both have the same totals.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    /// <exception cref="OverflowException">A sum is too large to follow with 64-bit integers, or the offsets or counts are too
    /// large to weigh the tables accurately.</exception>
    public static ExactResult Compare(LogLinearSpec reduced, LogLinearSpec full, EnumerationBudget? budget = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        TableComparison.CheckExperiment(reduced, full, nameof(reduced), "models");
        return Compare(ConditionalProblem.Create(reduced), ConditionalProblem.Create(full), ExactTail.ProbabilityOrder, budget,
            (fixedSums, added) =>
            {
                var larger = new IntegerRank();
                larger.Add(added, cancellationToken);
                var before = fixedSums.Rank;
                fixedSums.Add(added, cancellationToken);
                if (fixedSums.Rank != larger.Rank)
                    throw new ArgumentException("The second model does not contain the first.", nameof(reduced));
                if (fixedSums.Rank == before)
                    throw new ArgumentException("The two models have the same totals.", nameof(reduced));
            }, cancellationToken);
    }
#pragma warning restore RS0026

    // The check takes the independent sums of the smaller model, and the sums that the larger one compares.
    private static ExactResult Compare(ConditionalProblem reduced, ConditionalProblem larger, ExactTail tail,
        EnumerationBudget? budget, Action<IntegerRank, FeasibilityProblem> check, CancellationToken cancellationToken)
    {
        budget ??= new EnumerationBudget();
        budget.Validate();
        var search = new TableSearch(reduced, budget, cancellationToken);
        if (!search.Reserve(larger.EstimateBytes()))
            return new ExactResult.Failure(search);
        var added = larger.CreateEquations(cancellationToken);
        // Three sets of independent rows, of which none has more rows than there are equations in all.
        var (equations, cells) = ((long)search.Problem.Targets.Length + added.Targets.Length, reduced.Cells.Length);
        if (!search.Reserve((long)Int128.Min(3 * (Int128)IntegerRank.EstimateBytes(equations, cells), long.MaxValue)))
            return new ExactResult.Failure(search);
        var rank = new IntegerRank();
        rank.Add(search.Problem, cancellationToken);
        check(rank, added);
        if (!search.Start() || TableWeights.Create(reduced, search, cancellationToken) is not { } weights)
            return new ExactResult.Failure(search);

        CheckRange(added, search.Highest);
        var groups = new OutcomeGroups();
        var values = new long[added.Targets.Length];
        // A key with its header, and room in the table for the key, the sum and an empty entry.
        var bytes = weights.WeightBytes + (sizeof(long) * (long)values.Length) + 120;
        while (search.MoveNext())
        {
            Array.Clear(values);
            for (var cell = 0; cell < search.Table.Length; cell++)
            {
                foreach (var (statistic, coefficient) in added.Cell(cell))
                    values[statistic] += coefficient * search.Table[cell];
            }

            var count = groups.Count;
            groups.Add(values, weights.Weigh(search.Table));
            if (groups.Count > count && !search.Reserve(bytes))
                break;
        }

        if (search.Error is not null)
            return new ExactResult.Failure(search);
        var test = groups.ToDistribution(added.Targets.ToArray(), weights.RelativeError).Test(tail);
        cancellationToken.ThrowIfCancellationRequested();
        return new ExactResult.Complete(search, test);
    }

    // Within these limits no statistic, and no part of its sum, can leave the range of Int64.
    private static void CheckRange(FeasibilityProblem statistics, ReadOnlySpan<long> highest)
    {
        var sizes = new Int128[statistics.Targets.Length];
        for (var cell = 0; cell < highest.Length; cell++)
        {
            foreach (var (statistic, coefficient) in statistics.Cell(cell))
                sizes[statistic] += Int128.Abs(coefficient) * highest[cell];
        }

        if (Array.Exists(sizes, size => size > long.MaxValue))
            throw new OverflowException("An additional statistic is too large to follow with 64-bit integers.");
    }

    // The weights are null if the search has stopped already.
    private static (TableSearch Search, TableWeights? Weights) Start(ConditionalProblem problem, EnumerationBudget? budget,
        CancellationToken cancellationToken)
    {
        budget ??= new EnumerationBudget();
        budget.Validate();
        var search = new TableSearch(problem, budget, cancellationToken);
        return (search, search.Start() ? TableWeights.Create(problem, search, cancellationToken) : null);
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
