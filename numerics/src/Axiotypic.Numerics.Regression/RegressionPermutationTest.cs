// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.


using System.Numerics.Tensors;
using Axiotypic.Modelling;

namespace Axiotypic.Numerics.Regression;

/// <summary>What moves between rows in a regression permutation test.</summary>
public enum PermutationScheme
{
    /// <summary>Shuffle outcomes within sets of identical null predictors, offsets and trial counts.</summary>
    ExchangeableResponses,
    /// <summary>Shuffle Gaussian residuals from the reduced fit and restore the reduced means.</summary>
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
        Statistics = Array.AsReadOnly(statistics);
        var cutoff = double.IsPositiveInfinity(observed) ? observed : observed - 1e-12 * Math.Max(1, observed);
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
    public static RegressionPermutationTest Compare(RegressionFit reduced, RegressionSpec full, int permutations,
        ulong seed, ReadOnlySpan<int> blocks = default, PermutationScheme scheme = PermutationScheme.ExchangeableResponses,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
        => Run(reduced, full, null, permutations, seed, blocks, scheme, maxDegreeOfParallelism, cancellationToken);

    private static RegressionPermutationTest Run(RegressionFit reduced, RegressionSpec full, GaussianFit? fitted,
        int permutations, ulong seed, ReadOnlySpan<int> blocks, PermutationScheme scheme,
        int maxDegreeOfParallelism, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(permutations);
        if (!Enum.IsDefined(scheme))
        {
            throw new ArgumentOutOfRangeException(nameof(scheme));
        }

        if (reduced.Status != FitStatus.Success || full.Missing.Count != 0)
        {
            throw new ArgumentException("Supply a successful reduced fit and a complete full specification.");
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
            var large = fitted ?? GeneralizedLinearModel.FitGaussian(full);
            if (!large.HasResidualVariance)
            {
                throw new ArgumentException("The full design needs independent columns and residual degrees of freedom.", nameof(full));
            }

            large.CheckNested(small);
            observed = GaussianStatistic(small.Solution, large.Solution);
            evaluate = new GaussianPermutations(small, full, residuals).Evaluate;
        }

        if (double.IsNaN(observed) || (reduced is CountFit && !double.IsFinite(observed)))
        {
            throw new InvalidOperationException("The observed test statistic is undefined.");
        }

        var total = EnumerationSize(groups, permutations);
        var statistics = new double[total ?? permutations];
        Parallel.For(0, statistics.Length, options, index =>
        {
            // Every index has its own stream or mixed-radix permutation, independent of scheduling.
            var rng = total.HasValue ? null : new Philox(((UInt128)0x5045524D << 96) | seed, (uint)index);
            var rank = index;
            var order = Enumerable.Range(0, n).ToArray();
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
        });

        return new RegressionPermutationTest(observed, scheme, seed, total.HasValue, statistics);
    }

    /// <summary>Tests the terms added in a full fit. Count tests use only its specification.</summary>
    public static RegressionPermutationTest Compare(RegressionFit reduced, RegressionFit full, int permutations,
        ulong seed, ReadOnlySpan<int> blocks = default, PermutationScheme scheme = PermutationScheme.ExchangeableResponses,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(full);
        return Run(reduced, full.Specification, full as GaussianFit, permutations, seed, blocks, scheme,
            maxDegreeOfParallelism, cancellationToken);
    }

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
        private readonly FixedDesign _reduced;
        private readonly FixedDesign _full;

        internal GaussianPermutations(GaussianFit small, RegressionSpec full, bool residuals)
        {
            _small = small;
            _original = (GaussianResponse)full.Response;
            _offset = full.Offset;
            _residuals = residuals;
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

            return GaussianStatistic(_reduced.Solve(_reduced.Shifts ? shifted : values),
                _full.Solve(_full.Shifts ? shifted : values));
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
