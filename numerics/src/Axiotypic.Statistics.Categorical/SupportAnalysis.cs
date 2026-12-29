// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Finds the cells whose fitted count is zero because the margins of the model leave no other choice.</summary>
/// <remarks>
/// <para>
/// A fitted table has the same margins as the data, and no negative numbers. If every such table has a zero in some cell,
/// the fitted count there is zero, its log is minus infinity and the parameters have no finite estimate. Otherwise the
/// fitted count is positive, even if the observed count is zero. Fienberg and Rinaldo (2012) give the theory.
/// https://doi.org/10.1214/12-AOS986
/// </para>
/// <para>
/// The calculation uses whole numbers of any length. It has no tolerance, and a separate check of each proof comes before
/// any result.
/// </para>
/// </remarks>
public static class SupportAnalysis
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // Here the type of the first argument separates the overloads.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Searches with the default limits.</summary>
    /// <param name="spec">The table and the model. An offset has no effect on the answer.</param>
    public static SupportResult Find(LogLinearSpec spec) => Find(spec, new SupportOptions());

    /// <summary>Finds which possible cells of a table have a fitted count of zero.</summary>
    /// <param name="spec">The table and the model. An offset has no effect on the answer.</param>
    /// <param name="options">The limits on the search.</param>
    /// <param name="cancellationToken">A token that can stop the search.</param>
    /// <returns>A proof for every cell, or the reason why there is none. The table itself shows that its margins agree, so
    /// the result is never <see cref="SupportResult.Infeasible"/>.</returns>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    public static SupportResult Find(LogLinearSpec spec, SupportOptions options, CancellationToken cancellationToken = default) =>
        Find(spec, options, new IntegerSimplex(), cancellationToken);

    /// <summary>Searches with the default limits when only the margins of a table are known.</summary>
    /// <param name="problem">The margins and the support of the full table. An offset has no effect on the answer.</param>
    public static SupportResult Find(MarginProblem problem) => Find(problem, new SupportOptions());

    /// <summary>Finds which cells of a table can be positive when only some of its margins are known.</summary>
    /// <param name="problem">
    /// The margins and the support of the full table. The model has one term for each margin. An offset has no effect on
    /// the answer.
    /// </param>
    /// <param name="options">The limits on the search.</param>
    /// <param name="cancellationToken">A token that can stop the search.</param>
    /// <returns>A proof for every cell, a proof that the margins contradict each other, or the reason why there is neither.
    /// </returns>
    /// <remarks>
    /// <para>
    /// This can explain why <see cref="Ipf"/> returned <see cref="MarginFitError.NotConverged"/>. If the result is
    /// <see cref="SupportResult.Found"/>, a finite fit exists exactly when there is no forced zero. If it is
    /// <see cref="SupportResult.Infeasible"/>, no table has these margins.
    /// </para>
    /// <para>
    /// The search allows fractions. It can find a table for margins that no table of whole counts has, so finding one does
    /// not prove that the margins came from real counts.
    /// </para>
    /// </remarks>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    public static SupportResult Find(MarginProblem problem, SupportOptions options, CancellationToken cancellationToken = default) =>
        Find(problem, options, new IntegerSimplex(), cancellationToken);
#pragma warning restore RS0026

    internal static SupportResult Find(LogLinearSpec spec, SupportOptions options, IFeasibilitySolver solver,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();

        var cells = spec.Sample.ActiveCells;
        if (cells.Length > options.MaxCells)
            return NotStarted(SupportError.CellLimit, options.MaxCells, cells.Length);
        var terms = MarginEquations.LargestTerms(spec);
        var bytes = SupportWorkspace.Estimate(spec.Table.Counts.Length, cells.Length,
            terms.Select(term => term.Axes.Aggregate(1L, (size, axis) => size * axis.LevelCount)), options.MaxConstraints);
        if (bytes > options.MaxWorkspaceBytes)
            return NotStarted(SupportError.WorkspaceLimit, options.MaxWorkspaceBytes, bytes);

        var counts = new long[cells.Length];
        for (var i = 0; i < counts.Length; i++)
            counts[i] = spec.Table.Counts[cells[i]];
        var equations = MarginEquations.FromModel(spec, terms, cancellationToken);
        return Classify(equations, spec.Table.Counts.Length, cells, counts, options, solver, cancellationToken);
    }

    internal static SupportResult Find(MarginProblem problem, SupportOptions options, IFeasibilitySolver solver,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(problem);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();

        if (problem.PossibleCells > options.MaxCells)
            return NotStarted(SupportError.CellLimit, options.MaxCells, problem.PossibleCells);
        var sets = MarginEquations.AxisSets(problem);
        var bytes = SupportWorkspace.Estimate(problem.Support.Length, problem.PossibleCells,
            sets.Zip(problem.Margins).DistinctBy(pair => pair.First).Select(pair => (long)pair.Second.Counts.Length),
            options.MaxConstraints);
        if (bytes > options.MaxWorkspaceBytes)
            return NotStarted(SupportError.WorkspaceLimit, options.MaxWorkspaceBytes, bytes);

        var cells = new int[problem.PossibleCells];
        for (int cell = 0, next = 0; next < cells.Length; cell++)
        {
            if (problem.Support[cell])
                cells[next++] = cell;
        }

        var equations = MarginEquations.FromMargins(problem, cells, sets, cancellationToken);
        return Classify(equations, problem.Support.Length, cells, null, options, solver, cancellationToken);
    }

    private static SupportResult.Indeterminate NotStarted(SupportError error, long limit, long requested) =>
        new(error, [], 0, limit, requested);

    private static SupportResult Classify(MarginEquations equations, int size, ReadOnlySpan<int> cells, long[]? counts,
        SupportOptions options, IFeasibilitySolver solver, CancellationToken cancellationToken)
    {
        var problem = equations.Problem;
        var screen = ScreenZeros(problem);
        var screened = FeasibilityProof.CellSums(problem, screen);
        int[] open = [.. Enumerable.Range(0, cells.Length).Where(cell => screened[cell].IsZero)];

        // The counts are a solution themselves. They leave a question only if a cell with a zero has no zero margin.
        FeasibilityAnswer? answer = null;
        if (counts is null || Array.Exists(open, cell => counts[cell] == 0))
        {
            var targets = counts is null ? problem.Targets.ToArray() : PatternTargets(problem, counts);
            answer = solver.Solve(problem.Restrict(open, targets), options, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var pivots = answer?.Pivots ?? 0;
        var weights = Lift(problem, screen, screened, open, answer);
        if (answer is { Witness: null, Weights: not null, Stopped: null } && FeasibilityProof.Sign(problem, weights) < 0)
            return new SupportResult.Infeasible(equations.Describe(weights), pivots);
        // Without a sound proof from the solver, the zero margins and the counts still settle some cells.
        if (FeasibilityProof.Sign(problem, weights) != 0)
            weights = screen;
        var (witness, scale) = Combine(problem.CellCount, open, counts, answer);
        if (!FeasibilityProof.IsWitness(problem, witness, scale))
            (witness, scale) = Combine(problem.CellCount, open, counts, null);

        var isFeasible = FeasibilityProof.IsWitness(problem, witness, scale);
        var excluded = FeasibilityProof.CellSums(problem, weights);
        var found = new CellSupport[size];
        var table = new BigInteger[size];
        var isComplete = isFeasible;
        for (var i = 0; i < cells.Length; i++)
        {
            var isPositive = isFeasible && !witness[i].IsZero;
            found[cells[i]] = isPositive ? CellSupport.Supported
                : excluded[i].IsZero ? CellSupport.Unresolved
                : CellSupport.ForcedZero;
            table[cells[i]] = isPositive ? witness[i] : 0;
            isComplete &= found[cells[i]] != CellSupport.Unresolved;
        }

        if (isComplete)
        {
            var divisor = table.Aggregate(scale, BigInteger.GreatestCommonDivisor);
            return new SupportResult.Found(found, Array.ConvertAll(table, value => value / divisor), scale / divisor,
                equations.Describe(weights), pivots);
        }

        return answer?.Stopped switch
        {
            SupportError.ConstraintLimit => new SupportResult.Indeterminate(SupportError.ConstraintLimit, found, pivots,
                options.MaxConstraints, options.MaxConstraints + 1L),
            SupportError.PivotLimit => new SupportResult.Indeterminate(SupportError.PivotLimit, found, pivots,
                options.MaxPivots, options.MaxPivots + 1L),
            _ => new SupportResult.Indeterminate(SupportError.UnverifiedCertificate, found, pivots),
        };
    }

    // A total of zero makes each cell that it counts zero. Give each such total a weight of one.
    private static BigInteger[] ScreenZeros(FeasibilityProblem problem)
    {
        var weights = new BigInteger[problem.Targets.Length];
        for (var i = 0; i < weights.Length; i++)
            weights[i] = problem.Targets[i] == 0 ? 1 : 0;
        return weights;
    }

    // Which cells can be positive depends only on which counts are positive. Replace each by one, so that the size of the
    // counts cannot make the calculation longer.
    private static long[] PatternTargets(FeasibilityProblem problem, long[] counts)
    {
        var targets = new long[problem.Targets.Length];
        for (var cell = 0; cell < counts.Length; cell++)
        {
            if (counts[cell] == 0)
                continue;
            foreach (var (equation, coefficient) in problem.Cell(cell))
                targets[equation] = checked(targets[equation] + coefficient);
        }

        return targets;
    }

    // The solver did not see the cells with a zero margin, so its weights can give them a negative sum. The zero totals can
    // have any weight without changing the weighted sum of the totals. Give them enough to raise those cells.
    private static BigInteger[] Lift(FeasibilityProblem problem, BigInteger[] screen, BigInteger[] screened, int[] open,
        FeasibilityAnswer? answer)
    {
        if (answer?.Weights is not { } weights || weights.Length != screen.Length)
            return screen;

        var sums = FeasibilityProof.CellSums(problem, weights);
        // A contradiction needs no cell with a negative sum. A forced zero needs a positive one.
        BigInteger least = answer.Witness is null ? 0 : 1, extra = 0;
        for (var cell = 0; cell < sums.Length; cell++)
        {
            if (!screened[cell].IsZero)
                extra = BigInteger.Max(extra, least - sums[cell]);
        }

        var lifted = new BigInteger[weights.Length];
        for (var i = 0; i < lifted.Length; i++)
            lifted[i] = weights[i] + (extra * screen[i]);
        return lifted;
    }

    // Put the cells back that the solver did not see. With counts, also undo the change of PatternTargets. If w/s and the
    // pattern of ones solve the same equations, half of their difference changes no margin. It lowers a count by at most a
    // half, so counts of one or more stay positive.
    private static (BigInteger[] Witness, BigInteger Scale) Combine(int cellCount, int[] open, long[]? counts,
        FeasibilityAnswer? answer)
    {
        if (answer?.Witness is not { } partial || partial.Length != open.Length)
            return (counts is null ? [] : Array.ConvertAll(counts, count => (BigInteger)count), 1);

        var witness = new BigInteger[cellCount];
        for (var i = 0; i < open.Length; i++)
            witness[open[i]] = partial[i];
        if (counts is null)
            return (witness, answer.Scale);

        for (var cell = 0; cell < cellCount; cell++)
        {
            if (counts[cell] > 0)
                witness[cell] += answer.Scale * ((2 * (BigInteger)counts[cell]) - 1);
        }

        return (witness, 2 * answer.Scale);
    }
}
