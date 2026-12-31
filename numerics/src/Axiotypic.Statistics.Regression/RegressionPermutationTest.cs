// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Content;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

internal enum PermutationStep { Swapped, Evaluating }

internal enum BlockStep { ReadingLabel, Copying, Comparing, Prepared }

/// <summary>Upper-tail permutation test of the terms omitted from a nested model.</summary>
/// <remarks>
/// <para>
/// Exchangeability means that under the reduced model, rearranging the outcomes in an allowed way
/// leaves their joint distribution unchanged. For example, in a randomized paired study the two outcomes
/// might be interchangeable within each pair, even though different pairs have different means.
/// </para>
/// Uses the partial F for Gaussian responses and Rao's score for counts. Blocking restricts
/// permutations to rows with the same label. The caller must justify exchangeability under the null.
/// See <see href="https://doi.org/10.1016/j.neuroimage.2014.01.060">Winkler et al. (2014)</see>, who cover Gaussian responses.
/// </remarks>
public sealed class RegressionPermutationTest : IContentSource
{
    /// <summary>Shows the test statistic, repeat counts and p-value or its bounds if any repeat failed.</summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ResamplingContent.Describe(this, options);
    }

    /// <summary>Writes the results in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    private RegressionPermutationTest(double observed, PermutationScheme scheme, ulong seed, bool exact, double[] statistics)
    {
        Statistic = observed;
        Scheme = scheme;
        Seed = seed;
        IsExact = exact;
        Statistics = ImmutableCollectionsMarshal.AsImmutableArray(statistics);
        var cutoff = StatisticTies.GetCutoff(observed, StatisticTies.PermutationTolerance);
        Failed = statistics.Count(double.IsNaN);
        Extreme = statistics.Count(x => x >= cutoff);
    }

    /// <summary>Gets the observed partial F or score statistic.</summary>
    public double Statistic { get; }
    /// <summary>Gets the type of permutation used.</summary>
    public PermutationScheme Scheme { get; }
    /// <summary>Gets the replay seed. Enumeration consumes no random numbers.</summary>
    public ulong Seed { get; }
    /// <summary>Whether every allowed row permutation was evaluated, including the identity.</summary>
    /// <remarks>
    /// This describes the enumeration. It does not establish exchangeability or guarantee an exact test
    /// when shuffling fitted residuals.
    /// </remarks>
    public bool IsExact { get; }
    /// <summary>Gets the Monte Carlo streams, or null for exact enumeration.</summary>
    public PhiloxStreamRange? Streams => IsExact ? null : new(Seed, RandomStreamOperation.RegressionPermutation, Permutations);
    /// <summary>Gets the original budget, even if enumeration needed fewer permutations.</summary>
    public int RequestedPermutations { get; private init; }
    /// <summary>Gets all statistics in permutation order, including NaN for failed comparisons.</summary>
    public IReadOnlyList<double> Statistics { get; }
    /// <summary>Gets the number of permutations evaluated.</summary>
    public int Permutations => Statistics.Count;
    /// <summary>Gets the number of failed comparisons.</summary>
    /// <remarks>
    /// A comparison fails if its statistic is undefined, or if rounding could decide whether it is at least as large as the original.
    /// </remarks>
    public int Failed { get; }
    /// <summary>Gets the number at least as large as the original, including numerical ties.</summary>
    public int Extreme { get; }
    /// <summary>Gets the upper-tail probability, or NaN if any comparison failed.</summary>
    /// <remarks>
    /// If the test evaluates every permutation, this is the share of statistics that are at least as large as the original. If it
    /// draws permutations at random, it adds one to both counts. The estimate can be above or below the exact value.
    /// See <see href="https://doi.org/10.2202/1544-6115.1585">Phipson and Smyth (2010)</see>.
    /// </remarks>
    /// <example>
    /// In F#, give the random seed the <c>UL</c> suffix. Here the budget covers all 720 orders of
    /// the six rows, so the seed is unused. Under exchangeability, 72 of those orders separate the
    /// groups as completely as the observed data do, counting either direction.
    /// <code language="fsharp">
    /// open Axiotypic.DataFrames
    /// open Axiotypic.Statistics.Modeling
    /// open Axiotypic.Statistics.Regression
    /// open type Axiotypic.Statistics.Modeling.Formulas.SeriesFormula
    ///
    /// let treated = Series.Create([| 0.; 0.; 0.; 1.; 1.; 1. |], name = "treated")
    /// let hit = Series.Create([| 0; 0; 0; 1; 1; 1 |], name = "hit")
    /// let full = Binomial(hit, 1).On(Intercept + Effect treated)
    /// let nullSpec = full.Without(full.Design.Schema.Term "treated")
    /// let reduced = GeneralizedLinearModel.Fit(nullSpec).GetFitOrThrow()
    /// let test = RegressionPermutationTest.Compare(reduced, full, permutations = 999, seed = 17UL)
    /// let p = test.PValue // 72/720 = 0.1
    /// </code>
    /// </example>
    public double PValue => Failed == 0 ? LowerBound : double.NaN;
    /// <summary>Gets the probability if no failed comparisons were extreme.</summary>
    public double LowerBound => Probability(Extreme);
    /// <summary>Gets the probability if every failed comparison was extreme.</summary>
    public double UpperBound => Probability(Extreme + Failed);

    // Phipson and Smyth (2010), https://doi.org/10.2202/1544-6115.1585.
    private double Probability(int count) => IsExact ? (double)count / Permutations : (count + 1.0) / (Permutations + 1.0);

    /// <summary>Tests a reduced fit against a larger specification, even when a full count fit would separate.</summary>
    /// <remarks>
    /// <para>
    /// If all permitted orders fit within the budget, the test visits each order once. Otherwise it samples
    /// orders at random. Repeated response values retain their multiplicity. For the default scheme the reduced
    /// predictors, offsets and trial counts must agree within each block.
    /// </para>
    /// Supply one block label per row or omit blocks for a single exchangeable sample.
    /// Freedman-Lane is generally approximate with nuisance predictors, even after complete enumeration.
    /// Before computing the observed statistic, the method checks for cancellation every 256 rows while grouping
    /// and validating, before examining each group and at the end of preparation. A copy of the labels or of
    /// one group's row indices already in progress can finish.
    /// Each permutation checks for cancellation every 256 swaps across blocks and before computing its statistic.
    /// A Gaussian solve or count score calculation in progress can finish before the worker observes cancellation.
    /// The method waits for all workers to stop before it throws.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The reduced fit has no training rows, the observed statistic is undefined, or the residuals of the reduced fit could be only rounding.
    /// </exception>
    /// <param name="reduced">Fitted null model with its training data.</param>
    /// <param name="full">Original specification before removing the terms under test.</param>
    /// <param name="permutations">Positive budget for the number of orders to evaluate.</param>
    /// <param name="seed">Seed for random orders. Enumeration does not use it.</param>
    /// <param name="blocks">One label per observation in training order, or empty for a single block.</param>
    /// <param name="scheme">Shuffle whole responses or, for Gaussian fits, reduced-model residuals.</param>
    /// <param name="maxDegreeOfParallelism">Worker limit, or −1 for the default.</param>
    /// <param name="cancellationToken">Cancels the test without returning a partial result.</param>
    /// <exception cref="ArgumentException">The models, scheme or blocks are incompatible.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the test.</exception>
    /// <example>
    /// Suppose six independent observations are exchangeable under the null. The groups perfectly separate
    /// the two outcomes. The score test still works because it only needs the reduced fit.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var design = new DesignMatrixBuilder().Intercept()
    ///     .Continuous("group", [0d, 0, 0, 1, 1, 1]).Build();
    /// var y = Response.Bernoulli([0, 0, 0, 1, 1, 1]);
    /// var full = new RegressionSpec(design, y, Link.Logit);
    /// var reduced = full.Without(design.Schema.Term("group"));
    /// var fit = GeneralizedLinearModel.Fit(reduced).GetFitOrThrow();
    /// var test = RegressionPermutationTest.Compare(fit, full, permutations: 999, seed: 17);
    /// double p = test.PValue; // 72 extreme orders out of 720, so 0.1
    /// </code>
    /// </example>
    public static RegressionPermutationTest Compare(RegressionFit reduced, RegressionSpec full, int permutations,
        ulong seed, ReadOnlySpan<int> blocks = default, PermutationScheme scheme = PermutationScheme.ExchangeableResponses,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default) =>
        CompareCore(reduced, full, permutations, seed, blocks, scheme, maxDegreeOfParallelism, cancellationToken);

    internal static RegressionPermutationTest CompareCore(RegressionFit reduced, RegressionSpec full, int permutations,
        ulong seed, ReadOnlySpan<int> blocks, PermutationScheme scheme, int maxDegreeOfParallelism,
        CancellationToken cancellationToken, Action? solveStarted = null, Action<int, PermutationStep>? observe = null,
        Action<BlockStep>? preparing = null)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(permutations);
        if (!Enum.IsDefined(scheme))
        {
            throw new ArgumentOutOfRangeException(nameof(scheme));
        }

        if (full.Missing.Count != 0)
        {
            throw new ArgumentException("Supply a complete full specification.", nameof(full));
        }

        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        var cancellation = new FitCancellation(cancellationToken);
        cancellation.Check();
        var residuals = scheme == PermutationScheme.FreedmanLane;
        if (residuals && reduced is not GaussianFit)
        {
            throw new ArgumentException("Freedman-Lane requires a Gaussian response.", nameof(scheme));
        }

        var n = reduced.ObservationCount;
        var groups = Partition(reduced.Specification, blocks, residuals, cancellation, preparing);
        preparing?.Invoke(BlockStep.Prepared);
        Func<int[], double[], double> evaluate;
        int workspaceLength;
        double observed;
        if (reduced is CountFit count)
        {
            var score = new CountScore(count, full);
            observed = score.Evaluate();
            workspaceLength = score.WorkspaceLength;
            evaluate = score.Evaluate;
        }
        else
        {
            var small = (GaussianFit)reduced;
            if (full.Response is not GaussianResponse ||
                GeneralizedLinearModel.Fit(full, cancellationToken).Value is not GaussianFit { HasResidualVariance: true } large)
            {
                throw new ArgumentException("The full design needs independent columns and residual degrees of freedom.", nameof(full));
            }

            large.CheckNested(small);
            var rows = new Lazy<IdenticalRows>(() => new IdenticalRows(reduced.Specification, full));
            // The permutations keep one number for each weight. The original order must tie with itself, so the observed fits do
            // the same.
            (small, large) = (small.IsCorrected ? Uncorrected(small.Specification) : small,
                large.IsCorrected ? Uncorrected(large.Specification) : large);
            if (PredictorOrigins.Subtract(small.Specification, large.Specification) is { } moved)
            {
                (small, large) = (Uncorrected(moved.Small), Uncorrected(moved.Large));
            }

            observed = GaussianStatistic(small.Solution, large.Solution);
            var means = residuals || full.Offset is not null ? small.GetMeanRounding(large.Sigma) : 0;
            var movement = small.GetNestedMovement(small.Rounding, large.Sigma);
            if (!double.IsNaN(observed) && !(Math.Max(means, movement) <= StatisticTies.LargestPermutationError))
            {
                // A sum of these means and a residual loses digits of the means, and a response less its offset can lose digits of
                // the offset. The rounding of large coefficients also moves the residuals. All of this can break ties between
                // orders, or look like the tested term. Both models contain the means, so the residuals alone give the same
                // statistics. If the test permutes responses, the means and the offsets are the same in each block. The original
                // order must tie with itself, so the observed fits also use the residuals. They have much smaller coefficients
                // too, so this also helps if the original fits lost too many digits.
                var original = small.Specification;
                var response = RegressionFit.SubtractMeans(original, small.Coefficients);
                (small, large) = (Uncorrected(small.Specification.WithResponse(response, offset: null)),
                    Uncorrected(large.Specification.WithResponse(response, offset: null)));
                observed = GaussianStatistic(small.Solution, large.Solution);
                if (!double.IsNaN(observed) && small.HasOnlyRounding(original))
                {
                    // The smaller model fits the data exactly apart from their rounding, which makes F 0/0.
                    throw new InvalidOperationException(GaussianFit.LostGaussianDigits);
                }
            }

            workspaceLength = n;
            evaluate = new GaussianPermutations(small, large, residuals, rows, cancellation, solveStarted).Evaluate;
        }

        if (double.IsNaN(observed) || (reduced is CountFit && !double.IsFinite(observed)))
        {
            throw new InvalidOperationException("The observed test statistic is undefined.");
        }

        cancellation.Check();
        var total = EnumerationSize(groups, permutations);
        var statistics = new double[total ?? permutations];
        var identity = Enumerable.Range(0, n).ToArray();
        ReplicateLoop.Run(statistics.Length, maxDegreeOfParallelism,
            () => new { Order = new int[n], Workspace = new double[workspaceLength] }, (index, worker) =>
        {
            // Every index has its own stream or mixed-radix permutation, independent of scheduling.
            var order = worker.Order;
            var rng = total.HasValue ? null : PhiloxStreams.Create(seed, RandomStreamOperation.RegressionPermutation, job: index);
            var rank = index;
            identity.CopyTo(order, 0);
            // The index within a small block never reaches the next cancellation check.
            var swaps = 0;
            foreach (var group in groups)
            {
                for (var j = 1; j < group.Length; j++)
                {
                    cancellation.CheckRow(++swaps);
                    var digit = rng?.NextInt32(j + 1) ?? rank % (j + 1);
                    rank /= j + 1;
                    var a = group[j];
                    var b = group[j - digit];
                    (order[a], order[b]) = (order[b], order[a]);
                    observe?.Invoke(index, PermutationStep.Swapped);
                }
            }

            try
            {
                cancellation.Check();
                observe?.Invoke(index, PermutationStep.Evaluating);
                var value = evaluate(order, worker.Workspace);
                statistics[index] = reduced is CountFit && !double.IsFinite(value) ? double.NaN : value;
            }
            catch (ArithmeticException)
            {
                statistics[index] = double.NaN;
            }
        }, finish: null, progress: null, cancellationToken);

        return new RegressionPermutationTest(observed, scheme, seed, total.HasValue, statistics)
        {
            RequestedPermutations = permutations,
        };

        GaussianFit Uncorrected(RegressionSpec spec) =>
            (GaussianFit)GeneralizedLinearModel.FitCore(spec, correct: false, checkColumns: false,
                cancellation: cancellation).GetFitOrThrow();
    }

    private static int[][] Partition(RegressionSpec spec, ReadOnlySpan<int> blocks, bool residuals,
        FitCancellation cancellation, Action<BlockStep>? preparing)
    {
        var n = spec.Design.RowCount;
        if (!blocks.IsEmpty && blocks.Length != n)
        {
            throw new ArgumentException("Supply one exchangeability block per observation.", nameof(blocks));
        }

        var labels = blocks.IsEmpty ? new int[n] : blocks.ToArray();
        var groups = CopyGroups().ToArray();
        if (groups.Length == 0)
        {
            throw new ArgumentException("At least one block must contain multiple observations.", nameof(blocks));
        }

        if (!residuals)
        {
            // Interleaved labels put rows in a different order during validation.
            var visited = 0;
            foreach (var group in groups)
            {
                var first = group[0];
                foreach (var i in group)
                {
                    cancellation.CheckRow(visited++);
                    preparing?.Invoke(BlockStep.Comparing);
                    if (!spec.Design.RowSpan(i).SequenceEqual(spec.Design.RowSpan(first)) ||
                        spec.Offset is { } offset && offset.Values[i] != offset.Values[first] ||
                        spec.Response is BinomialResponse y && y.Trials[i] != y.Trials[first])
                    {
                        throw new ArgumentException("Each block must have identical reduced predictors, offsets and trial counts.", nameof(blocks));
                    }
                }
            }
        }

        cancellation.Check();
        return groups;

        int Label(int i)
        {
            cancellation.CheckRow(i);
            preparing?.Invoke(BlockStep.ReadingLabel);
            return labels[i];
        }

        IEnumerable<int[]> CopyGroups()
        {
            // Both seeded swaps and exact enumeration depend on the order of first appearance.
            foreach (var group in Enumerable.Range(0, n).GroupBy(Label))
            {
                cancellation.Check();
                if (group.Count() > 1)
                {
                    preparing?.Invoke(BlockStep.Copying);
                    yield return group.ToArray();
                }
            }
        }
    }

    private static int? EnumerationSize(int[][] groups, int budget)
    {
        var total = 1;
        foreach (var group in groups)
        {
            for (var j = 2; j <= group.Length; j++)
            {
                if (total > budget / j)
                {
                    return null;
                }

                total *= j;
            }
        }

        return total;
    }

    // The partial F of GaussianFit.CompareNested, which needs only the two solutions.
    private static double GaussianStatistic(LeastSquaresResult small, LeastSquaresResult large)
    {
        if (double.IsNegativeInfinity(small.LogResidualNorm))
        {
            return double.NaN;
        }

        // Perfect decimal lines can leave a few ulps of residual error. Compare norms
        // before squaring so that rounding noise cannot order two such fits by F.
        var roundoff = 8 * DoubleConstants.MachineEpsilon;
        if (large.LogResidualNorm - small.LogResidualNorm <= Math.Log(roundoff))
        {
            return double.PositiveInfinity;
        }

        var scaled = large.RelativeResidualDifference(small) *
            Math.Sqrt((double)large.DegreesOfFreedom / (large.Rank - small.Rank));
        return scaled * scaled;
    }

    // Both schemes permute only the response, so the reduced and full designs stay fixed.
    // Factor each design once and solve for every permuted response.
    private sealed class GaussianPermutations
    {
        private readonly GaussianFit _small;
        private readonly GaussianResponse _original;
        private readonly Offset? _offset;
        private readonly bool _residuals;
        private readonly Lazy<IdenticalRows> _rows;
        private readonly double _observed;
        private readonly double _scale;
        private readonly double _length;
        private readonly double _square;
        private readonly double _error;
        private readonly (double Lowest, double Highest)? _bounds;
        private readonly FixedDesign _reduced;
        private readonly FixedDesign _full;
        private readonly FitCancellation _cancellation;
        private readonly Action? _solveStarted;

        internal GaussianPermutations(GaussianFit small, GaussianFit large, bool residuals, Lazy<IdenticalRows> rows,
            FitCancellation cancellation, Action? solveStarted)
        {
            _cancellation = cancellation;
            _solveStarted = solveStarted;
            var full = large.Specification;
            _small = small;
            _original = (GaussianResponse)full.Response;
            _offset = full.Offset;
            _residuals = residuals;
            _rows = rows;
            cancellation.Check();
            _reduced = new(small.Specification.Design);
            cancellation.Check();
            _full = new(full.Design);
            cancellation.Check();
            _observed = GaussianStatistic(small.Solution, large.Solution);
            _scale = Math.Sqrt((double)large.DegreesOfFreedom / (large.Rank - small.Rank));

            // The unit of all lengths here is the length of the observed residuals of the smaller model. An order permutes these, so
            // they have the same length in each order. The fit of an order moves by up to about the factor times that length, along
            // the columns of the smaller model. That is at right angles to the residuals and to the tested term, so the squares
            // add up. Rounding of the responses can go in any direction. Each 10 is a margin. In random designs of 4 to 6 rows,
            // the bounds were first wrong at about 1.7 times the factor and at 0.1 times the rounding of the responses.
            _length = small.LogResidualNorm;
            var factor = Math.Max(small.GetDesignFactor(), large.GetDesignFactor());
            _square = 10 * factor * (10 * factor);
            var means = residuals || _offset is not null ? small.GetMeanRounding(small.Sigma) : 0;
            _error = 10 * GaussianFit.UnitRoundoff +
                (means + small.GetNestedMovement(small.Rounding, small.Sigma)) / Math.Sqrt(small.DegreesOfFreedom);
            _bounds = GetBounds(small.Solution, large.Solution, _observed);
        }

        internal double Evaluate(int[] order, double[] values)
        {
            for (var i = 0; i < values.Length; i++)
            {
                _cancellation.CheckRow(i);
                var j = order[i];
                // y + (P - I)e avoids rounding the restored null fit again on fixed rows.
                values[i] = !_residuals ? _original.Values[j]
                    : _original.Values[i] + (_small.Residuals[j] - _small.Residuals[i]);
                if (_offset is not null)
                {
                    values[i] -= _offset.Values[i];
                }

                if (!double.IsFinite(values[i]))
                {
                    return double.NaN;
                }
            }

            // A solve reads the response without keeping it. Solve any unshifted design first so both can use the same buffer.
            var reduced = _reduced.Shifts ? null : Solve(_reduced);
            var larger = _full.Shifts ? null : Solve(_full);
            if (reduced is null || larger is null)
            {
                PredictorOrigins.Shift(values);
                reduced ??= Solve(_reduced);
                larger ??= Solve(_full);
            }

            _cancellation.Check();
            var statistic = GaussianStatistic(reduced, larger);
            return IsDecided(statistic, GetBounds(reduced, larger, statistic)) ? statistic
                : _rows.Value.KeepsStatistic(order) ? _observed : double.NaN;

            LeastSquaresResult Solve(FixedDesign design)
            {
                _cancellation.Check();
                _solveStarted?.Invoke();
                return design.Solve(values);
            }
        }

        // Gets the lowest and the highest F that rounding could hide, or null if the smaller model could fit the order exactly, which
        // makes F 0/0.
        private (double Lowest, double Highest)? GetBounds(LeastSquaresResult small, LeastSquaresResult large, double statistic)
        {
            var reduced = Math.Exp(small.LogResidualNorm - _length);
            if (Shorten(reduced) == 0)
            {
                return null;
            }

            // The root of F is the length of the difference between the residuals over the length of those of the larger model.
            var length = Math.Exp(large.LogResidualNorm - _length);
            var difference = double.IsFinite(statistic) ? Math.Sqrt(statistic) / _scale * length : reduced;
            var lowest = _scale * Shorten(difference) / (length + _error);
            var highest = _scale * (difference + _error) / Shorten(length);
            return (lowest * lowest, highest * highest);
        }

        // Gets the shortest length that rounding could turn into this one.
        private double Shorten(double length) => Math.Max(0, Math.Sqrt(Math.Max(0, length * length - _square)) - _error);

        // Whether rounding cannot change how a statistic compares with the observed one. The larger model fits both orders exactly if
        // both are infinite.
        private bool IsDecided(double statistic, (double Lowest, double Highest)? bounds)
        {
            return bounds is { } order && _bounds is { } observed && (statistic >= GetCutoff(_observed)
                ? order.Lowest >= GetCutoff(observed.Highest) || double.IsPositiveInfinity(_observed)
                : order.Highest < GetCutoff(observed.Lowest));

            static double GetCutoff(double value) => StatisticTies.GetCutoff(value, StatisticTies.PermutationTolerance);
        }
    }

    // Factors a design as GeneralizedLinearModel.FitGaussian does, so that each solution has the same
    // residuals as a refit. With an intercept and slopes, the solver supplies a column of ones and measures
    // each predictor and the response from the origin chosen by Shift. Other designs are used as they are.
    private sealed class FixedDesign
    {
        private readonly LeastSquares _solver;

        internal FixedDesign(DesignMatrix design)
        {
            Shifts = design.Schema.Terms[0].Kind == TermKind.Intercept && design.ColumnCount > 1;
            if (!Shifts)
            {
                _solver = LeastSquares.Create(design.AsTensorSpan());
                return;
            }

            var n = design.RowCount;
            var p = design.ColumnCount;
            var matrix = new double[checked(n * p)];
            var column = new double[n];
            for (var j = 0; j < p; j++)
            {
                for (var i = 0; i < n; i++)
                {
                    column[i] = j == 0 ? 1 : design[i, j];
                }

                if (j > 0)
                {
                    PredictorOrigins.Shift(column);
                }

                for (var i = 0; i < n; i++)
                {
                    matrix[i * p + j] = column[i];
                }
            }

            _solver = LeastSquares.Create(new ReadOnlyTensorSpan<double>(matrix, [n, p]));
        }

        // Whether the response must also be measured from its own origin.
        internal bool Shifts { get; }

        internal LeastSquaresResult Solve(ReadOnlySpan<double> response) => _solver.Solve(response);
    }
}
