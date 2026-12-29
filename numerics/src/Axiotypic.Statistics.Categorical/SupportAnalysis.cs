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

    /// <summary>Searches with the default limits when only the margins can exclude cells.</summary>
    /// <param name="axes">The axes of the full table.</param>
    /// <param name="margins">The totals over some of the axes.</param>
    public static SupportResult FindFromMargins(TableAxis[] axes, CountTable[] margins) =>
        FindFromMargins(axes, margins, null, new SupportOptions());

    /// <summary>Finds which cells of a table can be positive when only some of its margins are known.</summary>
    /// <param name="axes">The axes of the full table.</param>
    /// <param name="margins">
    /// The totals over some of the axes, such as those from <see cref="CountTable.Project"/>. The model has one term for
    /// each of them. If the support of a margin excludes a total, every cell that the total counts is impossible.
    /// </param>
    /// <param name="support">The possible cells of the full table, or null if only the margins exclude cells.</param>
    /// <param name="options">The limits on the search.</param>
    /// <param name="cancellationToken">A token that can stop the search.</param>
    /// <returns>A proof for every cell, a proof that the margins contradict each other, or the reason why there is neither.
    /// </returns>
    /// <remarks>
    /// The search allows fractions. It can find a table for margins that no table of whole counts has, so finding one does
    /// not prove that the margins came from real counts.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// There are no axes or no margins, an axis occurs twice, a margin has an axis with another name or other keys than the
    /// table, or the support has the wrong length.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was canceled. No partial result is returned.</exception>
    public static SupportResult FindFromMargins(TableAxis[] axes, CountTable[] margins, CellMask? support, SupportOptions options,
        CancellationToken cancellationToken = default) =>
        FindFromMargins(axes, margins, support, options, new IntegerSimplex(), cancellationToken);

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

    internal static SupportResult FindFromMargins(TableAxis[] axes, CountTable[] margins, CellMask? support,
        SupportOptions options, IFeasibilitySolver solver, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(axes);
        ArgumentNullException.ThrowIfNull(margins);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();
        axes = (TableAxis[])axes.Clone();
        margins = (CountTable[])margins.Clone();
        var places = Locate(axes, margins, cancellationToken);

        // Find the size before allocating anything for it.
        long size = 1;
        foreach (var axis in axes)
            size = size > long.MaxValue / axis.LevelCount ? long.MaxValue : size * axis.LevelCount;
        if (support is not null && support.Length != size)
            throw new ArgumentException($"Expected {size} cells, one for each cell of the full table.", nameof(support));

        // The result has an entry for every cell, so an array must be able to hold the full table.
        var limit = Math.Min(options.MaxCells, Array.MaxLength);
        if (size > Array.MaxLength)
            return NotStarted(SupportError.CellLimit, limit, size);
        var masks = Masks(axes, margins, places);
        var possible = support is null && masks.Length == 0 ? size : CountPossible((int)size, IsPossible, cancellationToken);
        if (possible > limit)
            return NotStarted(SupportError.CellLimit, limit, possible);

        var bits = MarginEquations.AxisBits(axes);
        var sets = Array.ConvertAll(margins, margin => margin.Axes.Aggregate(0u, (set, axis) => set | bits[places[axis.Name]]));
        var bytes = SupportWorkspace.Estimate(size, possible,
            sets.Zip(margins).DistinctBy(pair => pair.First).Select(pair => (long)pair.Second.Counts.Length), options.MaxConstraints);
        if (bytes > options.MaxWorkspaceBytes)
            return NotStarted(SupportError.WorkspaceLimit, options.MaxWorkspaceBytes, bytes);

        var cells = new int[possible];
        for (int cell = 0, next = 0; cell < size; cell++)
        {
            if (IsPossible(cell))
                cells[next++] = cell;
        }

        var equations = MarginEquations.FromMargins(axes, cells, margins, places, sets, cancellationToken);
        return Classify(equations, (int)size, cells, null, options, solver, cancellationToken);

        // A lambda over the masks would allocate for each cell.
        bool IsPossible(int cell)
        {
            if (support?[cell] == false)
                return false;
            foreach (var (mask, layout) in masks)
            {
                if (!mask[MarginProblem.Locate(layout, cell)])
                    return false;
            }

            return true;
        }
    }

    // Get the support of each margin that excludes a total, with the layout that finds the total of a cell.
    private static (CellMask Support, (int Stride, int Levels)[] Layout)[] Masks(TableAxis[] axes, CountTable[] margins,
        Dictionary<string, int> places)
    {
        var strides = new int[axes.Length];
        var stride = 1;
        for (var i = strides.Length - 1; i >= 0; i--)
        {
            strides[i] = stride;
            stride *= axes[i].LevelCount;
        }

        return
        [
            .. margins.Where(margin => HasExclusion(margin.Support))
                .Select(margin => (margin.Support, margin.Axes.Where(axis => axis.LevelCount > 1)
                    .Select(axis => (strides[places[axis.Name]], axis.LevelCount)).ToArray())),
        ];

        static bool HasExclusion(CellMask support)
        {
            for (var total = 0; total < support.Length; total++)
            {
                if (!support[total])
                    return true;
            }

            return false;
        }
    }

    // Get the position of each axis by name, after checking that each margin has only axes of the table.
    private static Dictionary<string, int> Locate(TableAxis[] axes, CountTable[] margins, CancellationToken cancellationToken)
    {
        if (axes.Length == 0)
            throw new ArgumentException("Expected at least one axis.", nameof(axes));
        if (margins.Length == 0)
            throw new ArgumentException("Expected at least one margin.", nameof(margins));

        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < axes.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(axes[i], nameof(axes));
            if (!places.TryAdd(axes[i].Name, i))
                throw new ArgumentException("Expected axes with distinct names.", nameof(axes));
        }

        for (var i = 0; i < margins.Length; i++)
        {
            if (margins[i] is null)
                throw new ArgumentException($"Margin {i} is missing.", nameof(margins));
            foreach (var axis in margins[i].Axes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!places.TryGetValue(axis.Name, out var place))
                    throw new ArgumentException($"Margin {i} has an axis that the table does not have.", nameof(margins));
                RequireSameKeys(axes[place], axis, i, nameof(margins));
            }
        }

        // Comparing keys runs the caller's code, which can take long.
        cancellationToken.ThrowIfCancellationRequested();
        return places;
    }

    // Generator combines two axes that have the same name and keys, and refuses the same name with other keys.
    private static void RequireSameKeys(TableAxis axis, TableAxis other, int margin, string parameter)
    {
        if (axis == other)
            return;

        try
        {
            _ = Generator.Of(axis, other);
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException($"Margin {margin} has an axis with other keys than the table.", parameter, exception);
        }
    }

    private static long CountPossible(int size, Predicate<int> isPossible, CancellationToken cancellationToken)
    {
        var possible = 0L;
        for (var cell = 0; cell < size; cell++)
        {
            if (cell % 65_536 == 0)
                cancellationToken.ThrowIfCancellationRequested();
            possible += isPossible(cell) ? 1 : 0;
        }

        return possible;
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
