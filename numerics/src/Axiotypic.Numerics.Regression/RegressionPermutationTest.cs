// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

/// <summary>What moves between rows in a regression permutation test.</summary>
public enum PermutationScheme
{
    /// <summary>Shuffle outcomes within sets of identical null predictors, offsets and trial counts.</summary>
    ExchangeableResponses,
    /// <summary>Shuffle Gaussian residuals from the reduced fit and restore the reduced means.</summary>
    /// <remarks>
    /// If the means or the offsets are so large that rounding could change the test, it does not restore them. The F statistic
    /// does not depend on the means of the reduced model.
    /// </remarks>
    FreedmanLane,
}

/// <summary>Upper-tail permutation test of the terms omitted from a nested model.</summary>
/// <remarks>
/// Uses the partial F for Gaussian responses and Rao's score for counts. Blocking restricts
/// permutations to rows with the same label. The caller must justify exchangeability under the null.
/// See Winkler et al. (2014), https://doi.org/10.1016/j.neuroimage.2014.01.060.
/// </remarks>
public sealed class RegressionPermutationTest
{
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
    public bool IsExact { get; }
    /// <summary>Gets all statistics in permutation order, including NaN for failed comparisons.</summary>
    public IReadOnlyList<double> Statistics { get; }
    /// <summary>Gets the number of permutations evaluated.</summary>
    public int Permutations => Statistics.Count;
    /// <summary>Gets the number of undefined statistics.</summary>
    public int Failed { get; }
    /// <summary>Gets the number at least as large as the original, including numerical ties.</summary>
    public int Extreme { get; }
    /// <summary>Gets the upper-tail probability, or NaN if any comparison failed.</summary>
    public double PValue => Failed == 0 ? LowerBound : double.NaN;
    /// <summary>Gets the probability if no failed comparisons were extreme.</summary>
    public double LowerBound => Probability(Extreme);
    /// <summary>Gets the probability if every failed comparison was extreme.</summary>
    public double UpperBound => Probability(Extreme + Failed);

    // Phipson and Smyth (2010), https://doi.org/10.2202/1544-6115.1585.
    private double Probability(int count) => IsExact ? (double)count / Permutations : (count + 1.0) / (Permutations + 1.0);

    /// <summary>Tests a reduced fit against a larger specification, even when a full count fit would separate.</summary>
    /// <remarks>
    /// Supply one block label per row or omit blocks for a single exchangeable sample.
    /// Freedman-Lane is generally approximate with nuisance predictors, even after complete enumeration.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The observed statistic is undefined, or rounding could change it.</exception>
    public static RegressionPermutationTest Compare(RegressionFit reduced, RegressionSpec full, int permutations,
        ulong seed, ReadOnlySpan<int> blocks = default, PermutationScheme scheme = PermutationScheme.ExchangeableResponses,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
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

        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = maxDegreeOfParallelism,
            CancellationToken = cancellationToken,
        };
        cancellationToken.ThrowIfCancellationRequested();
        var residuals = scheme == PermutationScheme.FreedmanLane;
        if (residuals && reduced is not GaussianFit)
        {
            throw new ArgumentException("Freedman-Lane requires a Gaussian response.", nameof(scheme));
        }

        var n = reduced.ObservationCount;
        var groups = Partition(reduced.Specification, blocks, residuals);
        Func<int[], double> evaluate;
        double observed;
        if (reduced is CountFit count)
        {
            var score = new CountScore(count, full);
            observed = score.Evaluate();
            evaluate = score.Evaluate;
        }
        else
        {
            var small = (GaussianFit)reduced;
            if (GeneralizedLinearModel.FitGaussian(full).Value is not GaussianFit { HasResidualVariance: true } large)
            {
                throw new ArgumentException("The full design needs independent columns and residual degrees of freedom.", nameof(full));
            }

            large.CheckNested(small);
            // The permutations keep one number for each weight. The original order must tie with itself, so the observed fits do
            // the same.
            (small, large) = (small.IsCorrected ? Uncorrected(small.Specification) : small,
                large.IsCorrected ? Uncorrected(large.Specification) : large);
            observed = GaussianStatistic(small.Solution, large.Solution);
            // Only the order of the statistics counts, so what matters is the change relative to a large statistic.
            var restrictions = large.Rank - small.Rank;
            var lost = double.IsFinite(observed) && !large.HasDigits(small, Math.Sqrt(observed * restrictions));
            var undefined = double.NegativeInfinity;
            if (!double.IsNaN(observed) && (lost || ((residuals || full.Offset is not null) &&
                !(small.GetMeanRounding(large.Sigma) <= StatisticTies.LargestPermutationError))))
            {
                // A sum of these means and a residual loses digits of the means, and a response less its offset can lose digits of
                // the offset. That can break ties between orders, or look like the tested term. Both models contain the means, so
                // the residuals alone give the same statistics. If the test permutes responses, the means and the offsets are the
                // same in each block. The original order must tie with itself, so the observed fits also use the residuals.
                // They have much smaller coefficients too, so this also helps if the original fits lost too many digits.
                var response = RegressionFit.SubtractMeans(small.Specification, small.Coefficients);
                if (lost)
                {
                    // The rounding of such coefficients can leave a part of the means that is many times as large as the residuals.
                    // The permuted residuals would lose digits to it, so subtract that part too.
                    var rest = Uncorrected(small.Specification.WithResponse(response, offset: null));
                    response = RegressionFit.SubtractMeans(rest.Specification, rest.Coefficients);
                }

                (small, large) = (Uncorrected(small.Specification.WithResponse(response, offset: null)),
                    Uncorrected(large.Specification.WithResponse(response, offset: null)));
                full = large.Specification;
                observed = GaussianStatistic(small.Solution, large.Solution);
                if (lost)
                {
                    // A large statistic gets no allowance here. If the larger model fits some orders exactly, the statistics of
                    // those orders are only rounding, and so is their order.
                    large.RequireDigits(small);
                    // The other orders can have far larger coefficients than this one. Their rounding moves the fitted values by about
                    // the factor of the design times their length. Nearly all of that is in the columns of the smaller model, at
                    // right angles to the tested term, so the error of F grows with the square. The 10 is a margin, because ties
                    // broke in 6 of 26,330 random designs of 5 to 10 rows in which the square of the factor was at most 1e-12. An
                    // infinite F fails this check too.
                    var factor = Math.Max(small.Rounding.Factor, large.Rounding.Factor);
                    var square = factor * factor * Math.Max(1, observed * restrictions);
                    if (!(10 * square <= StatisticTies.LargestPermutationError))
                    {
                        throw new InvalidOperationException(GaussianFit.LostGaussianDigits);
                    }

                    // The smaller model can fit some orders exactly, which makes F 0/0. Rounding then leaves residuals of up to about
                    // the factor times the length of the response, which here is the length of the observed residuals.
                    undefined = small.Solution.LogResidualNorm + Math.Log(10 * factor);
                }
            }

            evaluate = new GaussianPermutations(small, full, residuals, undefined).Evaluate;
        }

        if (double.IsNaN(observed) || (reduced is CountFit && !double.IsFinite(observed)))
        {
            throw new InvalidOperationException("The observed test statistic is undefined.");
        }

        var total = EnumerationSize(groups, permutations);
        var statistics = new double[total ?? permutations];
        var identity = Enumerable.Range(0, n).ToArray();
        Parallel.For(0, statistics.Length, options, () => new int[n], (index, _, order) =>
        {
            // Every index has its own stream or mixed-radix permutation, independent of scheduling.
            var rng = total.HasValue ? null : new Philox(((UInt128)0x5045524D << 96) | seed, (uint)index);
            var rank = index;
            identity.CopyTo(order, 0);
            foreach (var group in groups)
            {
                for (var j = 1; j < group.Length; j++)
                {
                    var digit = rng?.NextInt32(j + 1) ?? rank % (j + 1);
                    rank /= j + 1;
                    var a = group[j];
                    var b = group[j - digit];
                    (order[a], order[b]) = (order[b], order[a]);
                }
            }

            try
            {
                var value = evaluate(order);
                statistics[index] = reduced is CountFit && !double.IsFinite(value) ? double.NaN : value;
            }
            catch (ArithmeticException)
            {
                statistics[index] = double.NaN;
            }

            return order;
        }, static _ => { });

        return new RegressionPermutationTest(observed, scheme, seed, total.HasValue, statistics);
    }

    private static GaussianFit Uncorrected(RegressionSpec spec) =>
        (GaussianFit)GeneralizedLinearModel.FitCore(spec, correct: false).GetFitOrThrow();

    private static int[][] Partition(RegressionSpec spec, ReadOnlySpan<int> blocks, bool residuals)
    {
        var n = spec.Design.RowCount;
        if (!blocks.IsEmpty && blocks.Length != n)
        {
            throw new ArgumentException("Supply one exchangeability block per observation.", nameof(blocks));
        }

        var labels = blocks.IsEmpty ? new int[n] : blocks.ToArray();
        var groups = Enumerable.Range(0, n).GroupBy(i => labels[i]).Where(g => g.Count() > 1)
            .Select(g => g.ToArray()).ToArray();
        if (groups.Length == 0)
        {
            throw new ArgumentException("At least one block must contain multiple observations.", nameof(blocks));
        }

        if (!residuals)
        {
            foreach (var group in groups)
            {
                var first = group[0];
                foreach (var i in group)
                {
                    if (!spec.Design.RowSpan(i).SequenceEqual(spec.Design.RowSpan(first)) ||
                        spec.Offset is { } offset && offset.Values[i] != offset.Values[first] ||
                        spec.Response is BinomialResponse y && y.Trials[i] != y.Trials[first])
                    {
                        throw new ArgumentException("Each block must have identical reduced predictors, offsets and trial counts.", nameof(blocks));
                    }
                }
            }
        }

        return groups;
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
        var roundoff = 8 * (Math.BitIncrement(1) - 1);
        if (large.LogResidualNorm - small.LogResidualNorm <= Math.Log(roundoff))
        {
            return double.PositiveInfinity;
        }

        var scaled = large.RelativeResidualDifference(small) *
            Math.Sqrt((double)large.DegreesOfFreedom / (large.Rank - small.Rank));
        return scaled * scaled;
    }

    // Measures values within a factor of two of each other from the one nearest zero, so that each
    // difference is exact by Sterbenz's lemma. The regression solver chooses the same origin.
    private static void Shift(Span<double> values)
    {
        var smallest = values[0];
        var largest = values[0];
        foreach (var value in values)
        {
            smallest = Math.Min(smallest, value);
            largest = Math.Max(largest, value);
        }

        var magnitude = Math.Max(Math.Abs(smallest), Math.Abs(largest));
        if (!double.IsFinite(magnitude) || !(largest - smallest <= magnitude / 2))
        {
            return;
        }

        var origin = values[0];
        foreach (var value in values)
        {
            origin = double.MinMagnitude(origin, value);
        }

        TensorPrimitives.Subtract(values, origin, values);
    }

    // Both schemes permute only the response, so the reduced and full designs stay fixed.
    // Factor each design once and solve for every permuted response.
    private sealed class GaussianPermutations
    {
        private readonly GaussianFit _small;
        private readonly GaussianResponse _original;
        private readonly Offset? _offset;
        private readonly bool _residuals;
        private readonly double _undefined;
        private readonly FixedDesign _reduced;
        private readonly FixedDesign _full;

        internal GaussianPermutations(GaussianFit small, RegressionSpec full, bool residuals, double undefined)
        {
            _small = small;
            _original = (GaussianResponse)full.Response;
            _offset = full.Offset;
            _residuals = residuals;
            _undefined = undefined;
            _reduced = new(small.Specification.Design);
            _full = new(full.Design);
        }

        internal double Evaluate(int[] order)
        {
            var values = new double[order.Length];
            for (var i = 0; i < values.Length; i++)
            {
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

            var shifted = values;
            if (_reduced.Shifts || _full.Shifts)
            {
                shifted = (double[])values.Clone();
                Shift(shifted);
            }

            var reduced = _reduced.Solve(_reduced.Shifts ? shifted : values);
            return reduced.LogResidualNorm <= _undefined ? double.NaN
                : GaussianStatistic(reduced, _full.Solve(_full.Shifts ? shifted : values));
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
                    Shift(column);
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
