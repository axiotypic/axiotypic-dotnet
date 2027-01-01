// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// A = Z L for the group effects. Store only one group's entries per block per row. The group factor L is
// repeated for each level and can have zero pivots at the fitted boundary.
//
// The model of an unstructured block does not change if its columns Z = Q R become Q and its covariance S becomes
// R S R'. In the orthonormal columns Q, a search does not depend on the origins or the units of the predictors. In
// the original ones, a predictor far from zero nearly repeats the intercept, and only a change of both variances
// and their covariance together improves the likelihood.
internal sealed partial class MixedDesign
{
    // A smaller diagonal of L contributes almost nothing to the linear predictor, in units of the residuals.
    internal const double SingularFactor = 1e-4;

    // Standard deviations of group effects that few counts need, on the scale of a log or logit link.
    private static readonly double[] s_largeEffects = [10, 30];

    // Standard deviations of the group effects in a ladder, in units of the residuals.
    private static readonly double[] s_rungs = [0.03, 0.1, 0.3, 1, 3, 10, 30, 100, 300, 1000, 3000, 1e4];

    // Standard deviations of correlated group effects at a starting point, in units of the residuals.
    private static readonly double[] s_correlatedEffects = [10, 100];

    // Standard deviations of the group effects of one term at a starting point where the other terms have a moderate size.
    private static readonly double[] s_unequalEffects = [30, 300];
    private const double ModerateEffect = 3;

    // The effects of one column at a starting point, relative to the largest at a peak. A factor of 1 finds about as many higher peaks,
    // but the likelihood there is more often close to that of the first peak. So it costs more searches.
    private const double AloneFactor = 3;

    // The largest standard deviation at the points that cover all sizes, relative to the smallest one in a ladder.
    private const double SpreadRange = 1e5;

    // The number of these points. If a term has correlations, many of the best points lead to the same peak. So a smaller set finds
    // more peaks for the same number of climbs.
    private const int SpreadPoints = 100;
    private const int CorrelatedSpreadPoints = 20;

    // Two signs of a column are equally good if their values differ by less than this, relative to the values. Another order of the
    // rows changes the rounding, and that must not decide between them.
    private const double TieTolerance = 1e-9;

    private readonly record struct Entry(VaryingBlock Block, int Row, int Column, int Slot)
    {
        // The local column that the row of L multiplies.
        public required double[] Values { get; init; }

        // The sign of the diagonal entry of R for that column. It changes with the sign of an orthonormal column. An original
        // column has a positive one.
        public required double Orientation { get; init; }
    }

    private readonly Entry[] _entries;
    private readonly List<int[]> _activeLevels = [];
    // The factor R of each block whose columns are orthonormal, and null for the others.
    private readonly List<double[]?> _bases = [];
    private readonly int[][] _indices;
    private readonly double[][] _rows;
    private readonly int _localWidth;
    private readonly RegressionSpec _spec;

    private MixedSparsePattern? _groupPattern;

    internal MixedModelFactorization Factorization { get; }
    internal int Dimension { get; }
    internal int ParameterCount => _entries.Length;

    internal MixedDesign(RegressionSpec spec, MixedModelFactorization factorization = MixedModelFactorization.Automatic,
        bool orthonormal = false)
    {
        _spec = spec;
        var entries = new List<Entry>();
        var n = spec.Design.RowCount;
        _localWidth = spec.Varying.Sum(b => b.Design.ColumnCount);
        _indices = new int[n][];
        _rows = new double[n][];
        for (var i = 0; i < n; i++)
        {
            _indices[i] = new int[_localWidth];
            _rows[i] = new double[_localWidth];
        }

        var slot = 0;
        foreach (var block in spec.Varying)
        {
            // An unused level contributes a unit pivot and a zero mode. Eliminate it before
            // allocating a dense system, then scatter back to the full fitted axis on output.
            var levels = block.Groups.Codes.ToArray().Distinct().Order().ToArray();
            if (levels.Length < 2)
            {
                throw new ArgumentException("Each varying block needs at least two observed groups.", nameof(spec));
            }

            if (spec.Response is GaussianResponse && levels.Length == n && block.Design.Schema.Terms[0].Kind == TermKind.Intercept)
            {
                throw new ArgumentException("A Gaussian group intercept needs replication to separate it from residual noise.", nameof(spec));
            }

            _activeLevels.Add(levels);
            var index = new int[block.Groups.Count];
            for (var g = 0; g < levels.Length; g++)
            {
                index[levels[g]] = g;
            }

            var q = block.Design.ColumnCount;
            var basis = orthonormal && q > 1 && block.Covariance == Covariance.Unstructured
                ? PopulationColumns.Orthonormalize(block.Design) : default;
            _bases.Add(basis.R);
            for (var j = 0; j < q; j++)
            {
                var values = new double[n];
                for (var i = 0; i < n; i++)
                {
                    values[i] = basis.Q is null ? block.Design[i, j] : basis.Q[j * n + i];
                }

                var orientation = basis.R is { } r && r[j * q + j] < 0 ? -1.0 : 1;
                var first = block.Covariance == Covariance.Diagonal ? j : 0;
                for (var k = first; k <= j; k++)
                {
                    entries.Add(new(block, j, k, slot + k) { Values = values, Orientation = orientation });
                }

                for (var i = 0; i < n; i++)
                {
                    _indices[i][slot + j] = checked(Dimension + q * index[block.Groups.Codes[i]] + j);
                }
            }

            slot += q;
            Dimension = checked(Dimension + levels.Length * q);
        }

        Factorization = factorization == MixedModelFactorization.Automatic
            ? Dimension > spec.Design.ColumnCount ? MixedModelFactorization.Sparse : MixedModelFactorization.Dense
            : factorization;
        _entries = entries.ToArray();
    }

    internal void Initialize(Span<double> point, Span<double> lower)
    {
        for (var t = 0; t < ParameterCount; t++)
        {
            if (_entries[t].Row == _entries[t].Column)
            {
                point[t] = 0.5;
                lower[t] = 0;
            }
        }
    }

    // Sequences of points from small to large group effects. In the first, all terms grow together. If there are several, each of
    // them also grows in a sequence of its own while the others stay small.
    internal IEnumerable<double[][]> Ladders()
    {
        int[] terms = [.. FactorBlocks.Select(block => block.First)];
        int[] alone = terms.Length > 1 ? terms : [];
        return alone.Select(term => (int?)term).Prepend(null)
            .Select(term => Array.ConvertAll(s_rungs, size => Uncorrelated(size, term)));
    }

    // Points where the columns of one term have correlations close to 1 or -1, and the other terms are small. The order of the rows
    // decides the signs of the orthonormal columns. So for two or three columns, use every pattern of signs. Then a change of sign
    // only changes the order of the points. The number of patterns doubles with each column. For a larger term, use only the
    // pattern that ChooseSigns finds for each size, and those where one column after the first differs from it. If a column changes
    // its sign, so does this pattern, and the points stay the same for the model.
    internal IEnumerable<double[]> Correlated(Func<double[], double> evaluate)
    {
        foreach (var (first, order) in FactorBlocks.Where(block => block.Order > 1))
        {
            var patterns = Array.ConvertAll(s_correlatedEffects, size =>
            {
                var point = Uncorrelated(s_rungs[0]);
                for (var j = 0; j < order; j++)
                {
                    point[first + Packed(j, 0)] = size;
                }

                return order > 3 ? ChooseSigns(point, evaluate).Point : point;
            });

            // The column whose sign differs from the pattern, or -1 if none does.
            var differing = Enumerable.Range(1, order - 1).Prepend(-1);
            foreach (var column in order == 3 ? differing.Append(0) : differing)
            {
                foreach (var pattern in patterns)
                {
                    double[] point = [.. pattern];
                    for (var j = 1; j < order; j++)
                    {
                        // A pattern and its opposite are the same point, so the first column always has a positive sign. To change
                        // it, change all others.
                        if (column == j || column == 0)
                        {
                            point[first + Packed(j, 0)] *= -1;
                        }
                    }

                    yield return point;
                }
            }
        }
    }

    // For counts, a likelihood at the usual coefficients says little about a size of the group effects. So search from a few extreme
    // points: one with small effects, and two for each varying column with large effects of that column alone.
    internal IEnumerable<double[]> Extremes()
    {
        yield return Uncorrelated(s_rungs[0]);
        for (var j = 0; j < ParameterCount; j++)
        {
            if (Diagonal(j) == j)
            {
                foreach (var size in s_largeEffects)
                {
                    var point = Uncorrelated(s_rungs[0]);
                    point[j] = size;
                    yield return point;
                }
            }
        }
    }

    // Points where the effects of one term are 10 or 100 times those of the others. In a ladder, two terms have the same size, or one
    // of them is small. The likelihood along it may not show a peak where both matter but their sizes differ.
    internal IEnumerable<double[]> Unequal()
    {
        int[] terms = [.. FactorBlocks.Select(block => block.First)];
        return terms.Length == 1 ? [] : terms.SelectMany(term =>
            s_unequalEffects.Select(size => Uncorrelated(size, term, ModerateEffect)));
    }

    // Points where one column has all the group effects, for each column. They are larger than the effects of any column at the peak.
    internal IEnumerable<double[]> Alone(double[] peak)
    {
        (int Diagonal, double Size)[] columns = [.. FactorBlocks.SelectMany(block => Enumerable.Range(0, block.Order).Select(k =>
            (block.First + Packed(k, k), PinnedPrimitives.Norm<double>(peak.AsSpan(block.First + Packed(k, 0), k + 1)))))];
        var size = AloneFactor * columns.Max(column => column.Size);
        foreach (var (diagonal, _) in columns)
        {
            // If no other column has an effect at the peak, a climb from this column would only return there.
            if (columns.Any(column => column.Diagonal != diagonal && column.Size > s_rungs[0]))
            {
                var point = Uncorrelated(s_rungs[0]);
                point[diagonal] = size;
                yield return point;
            }
        }
    }

    // Points that cover the sizes of all entries of the factors evenly, on a log scale, and both signs of those off the diagonal. Each
    // coordinate grows by a fixed step and keeps only its fraction. The steps are powers of 1 / g, where g solves
    // g^(d + 1) = g + 1 for d coordinates. Martin Roberts, "The Unreasonable Effectiveness of Quasirandom Sequences" (2018).
    internal IEnumerable<double[]> Spread()
    {
        var count = FactorBlocks.Any(block => block.Order > 1) ? CorrelatedSpreadPoints : SpreadPoints;
        var ratio = 2.0;
        for (var k = 0; k < 50; k++)
        {
            ratio = Math.Pow(1 + ratio, 1.0 / (ParameterCount + 1));
        }

        for (var k = 1; k <= count; k++)
        {
            var point = new double[ParameterCount];
            for (var j = 0; j < point.Length; j++)
            {
                var place = (0.5 + k * Math.Pow(ratio, -(j + 1))) % 1;
                point[j] = _entries[j].Row == _entries[j].Column ? Size(place)
                    : place < 0.5 ? -Size(1 - 2 * place) : Size(2 * place - 1);
            }

            yield return point;
        }

        static double Size(double place) => s_rungs[0] * Math.Pow(SpreadRange, place);
    }

    // The point with the better sign for each column, and its value there. A lower value is better. If a column changes its sign, so do
    // its covariances. The order of the rows can do this to an orthonormal column. So try both signs of each column after the first in
    // turn, while the later ones have no covariances yet. Each column with covariances adds two evaluations. To try all combinations
    // would double them. If both signs are equally good, decide by the directions of the original columns, because these do not depend
    // on the order of the rows.
    internal (double[] Point, double Value) ChooseSigns(double[] point, Func<double[], double> evaluate)
    {
        double[] chosen = [.. point.Select((size, j) => Diagonal(j) == j ? size : 0)];
        double? value = null;
        foreach (var (first, order) in FactorBlocks)
        {
            var signs = new double[order];
            signs[0] = 1;
            for (var column = 1; column < order; column++)
            {
                var usual = _entries[first].Orientation * _entries[first + Packed(column, 0)].Orientation;
                if (point.AsSpan(first + Packed(column, 0), column).IndexOfAnyExcept(0) < 0)
                {
                    signs[column] = usual;
                    continue;
                }

                var (preferred, opposite) = (WithColumn(column, usual), WithColumn(column, -usual));
                var (valueOfPreferred, valueOfOpposite) = (evaluate(preferred), evaluate(opposite));
                var limit = valueOfOpposite + TieTolerance * (1 + Math.Abs(valueOfOpposite));
                (chosen, value, signs[column]) = valueOfPreferred <= limit || !double.IsFinite(valueOfOpposite)
                    ? (preferred, valueOfPreferred, usual) : (opposite, valueOfOpposite, -usual);
            }

            double[] WithColumn(int column, double sign)
            {
                double[] next = [.. chosen];
                for (var k = 0; k < column; k++)
                {
                    var j = first + Packed(column, k);
                    next[j] = sign * signs[k] * point[j];
                }

                return next;
            }
        }

        return (chosen, value ?? evaluate(chosen));
    }

    // A point whose group effects all have this size, or only those of one term. The others are then small, unless they have a size.
    internal double[] Uncorrelated(double size, int? term = null, double? others = null)
    {
        var point = new double[ParameterCount];
        foreach (var (first, order) in FactorBlocks)
        {
            for (var k = 0; k < order; k++)
            {
                point[first + Packed(k, k)] = term is null || term == first ? size : others ?? s_rungs[0];
            }
        }

        return point;
    }

    // Each entry in row j of L multiplies local column j in Z L.
    internal double ColumnMagnitude(int parameter) => Math.Abs(TensorPrimitives.MaxMagnitude<double>(_entries[parameter].Values));

    // The diagonal entry that ends the parameter's row of L.
    internal int Diagonal(int parameter)
    {
        while (_entries[parameter].Row != _entries[parameter].Column)
        {
            parameter++;
        }

        return parameter;
    }

    // The lower triangles that the parameters fill, by rows. A diagonal block has one of order 1 for each column.
    internal IEnumerable<(int First, int Order)> FactorBlocks
    {
        get
        {
            for (var t = 0; t < ParameterCount;)
            {
                var order = _entries[t].Block.Covariance == Covariance.Diagonal ? 1 : _entries[t].Block.Design.ColumnCount;
                yield return (t, order);
                t += order * (order + 1) / 2;
            }
        }
    }

    // Replace the factor L, packed by rows, by the one of L L' + v v'. Rotations allow zero pivots and use no differences
    // of squares. This overwrites v.
    internal static void AddOuterProduct(Span<double> factor, Span<double> vector)
    {
        for (var k = 0; k < vector.Length; k++)
        {
            var pivot = factor[Packed(k, k)];
            var length = double.Hypot(pivot, vector[k]);
            if (length == 0)
            {
                continue;
            }

            var (cosine, sine) = (pivot / length, vector[k] / length);
            for (var j = k; j < vector.Length; j++)
            {
                ref var entry = ref factor[Packed(j, k)];
                (entry, vector[j]) = (cosine * entry + sine * vector[j], cosine * vector[j] - sine * entry);
            }

            factor[Packed(k, k)] = length;
        }
    }

    // Replace the factor L, packed by rows, by the one of (L + t E)(L + t E)', for a square E by rows.
    internal static void Move(Span<double> factor, ReadOnlySpan<double> change, double step, int order)
    {
        var columns = new double[order * order];
        for (var j = 0; j < order; j++)
        {
            for (var k = 0; k < order; k++)
            {
                columns[k * order + j] = step * change[j * order + k] + (k <= j ? factor[Packed(j, k)] : 0);
            }
        }

        factor[..Packed(order, 0)].Clear();
        for (var k = 0; k < order; k++)
        {
            AddOuterProduct(factor, columns.AsSpan(k * order, order));
        }
    }

    // The symmetric derivative G with respect to S = L L', by rows. The derivative with respect to a nonsingular L is the
    // lower triangle of 2 G L. Solve for G from its last column. This is empty if a value is not finite.
    internal static double[] CovarianceDerivative(ReadOnlySpan<double> factor, ReadOnlySpan<double> derivative, int order)
    {
        var matrix = new double[order * order];
        for (var k = order - 1; k >= 0; k--)
        {
            for (var j = order - 1; j >= k; j--)
            {
                var sum = 0.5 * derivative[Packed(j, k)];
                for (var m = k + 1; m < order; m++)
                {
                    sum -= matrix[j * order + m] * factor[Packed(m, k)];
                }

                matrix[j * order + k] = matrix[k * order + j] = sum / factor[Packed(k, k)];
            }
        }

        return VectorKernels.AllFinite(matrix) ? matrix : [];
    }

    // The smallest eigenvalue, and its eigenvector, of a symmetric matrix.
    internal static (double Value, double[] Vector) SmallestEigenvalue(double[] matrix, int order)
    {
        var eigen = SymmetricEigenDecomposition.Create<double>(new ReadOnlyTensorSpan<double>(matrix, [order, order]));
        var vectors = eigen.GetEigenvectors();
        return (eigen.Eigenvalues[0], [.. Enumerable.Range(0, order).Select(j => vectors[j, 0])]);
    }

    // The derivative 2 G L with respect to every entry of L, by rows, including those above the diagonal.
    internal static double[] FactorDerivative(ReadOnlySpan<double> matrix, ReadOnlySpan<double> factor, int order)
    {
        var result = new double[order * order];
        for (var j = 0; j < order; j++)
        {
            for (var k = 0; k < order; k++)
            {
                for (var m = k; m < order; m++)
                {
                    result[j * order + k] += 2 * matrix[j * order + m] * factor[Packed(m, k)];
                }
            }
        }

        return result;
    }

    private static int Packed(int row, int column) => row * (row + 1) / 2 + column;

    internal void Update(ReadOnlySpan<double> point)
    {
        for (var i = 0; i < _rows.Length; i++)
        {
            var row = _rows[i];
            Array.Clear(row);
            for (var t = 0; t < ParameterCount; t++)
            {
                var entry = _entries[t];
                row[entry.Slot] += point[t] * entry.Values[i];
            }
        }
    }

    // Chain rule from the active columns of Z L to the free lower triangle of each block.
    internal void AccumulateGradient(int i, ReadOnlySpan<double> derivative, Span<double> gradient)
    {
        for (var t = 0; t < ParameterCount; t++)
        {
            var entry = _entries[t];
            gradient[t] += entry.Values[i] * derivative[_indices[i][entry.Slot]];
        }
    }

    internal double Multiply(int i, ReadOnlySpan<double> vector)
    {
        var result = 0.0;
        for (var j = 0; j < _localWidth; j++)
        {
            result += _rows[i][j] * vector[_indices[i][j]];
        }

        return result;
    }

    internal void AddRow(int i, double scale, Span<double> destination)
    {
        for (var j = 0; j < _localWidth; j++)
        {
            destination[_indices[i][j]] += scale * _rows[i][j];
        }
    }

    // Stack K^-1 A'Wb on the weighted residual W^1/2 (b - A K^-1 A'Wb), for a factored K = I + A'WA.
    internal void Project(MixedSystem system, ReadOnlySpan<double> column, ReadOnlySpan<double> weights, Span<double> destination)
    {
        var modes = destination[..Dimension];
        var residuals = destination[Dimension..];
        modes.Clear();
        for (var i = 0; i < _rows.Length; i++)
        {
            AddRow(i, weights.IsEmpty ? column[i] : weights[i] * column[i], modes);
        }

        system.Solve(modes, modes);
        for (var i = 0; i < _rows.Length; i++)
        {
            residuals[i] = column[i] - Multiply(i, modes);
            if (!weights.IsEmpty)
            {
                residuals[i] *= Math.Sqrt(weights[i]);
            }
        }

        // Where the groups explain nearly all of a column, the subtraction leaves mostly rounding error in the residuals.
        Refine(system, weights, destination);
    }

    // Take a step of iterative refinement if the imbalance of a projected column exceeds the tolerance.
    internal void Refine(MixedSystem system, ReadOnlySpan<double> weights, Span<double> projected, double tolerance = 0)
    {
        var correction = new double[Dimension];
        if (GetImbalance(weights, projected, correction) <= tolerance)
        {
            return;
        }

        var modes = projected[..Dimension];
        var residuals = projected[Dimension..];
        system.Solve(correction, correction);
        PinnedPrimitives.Add<double>(modes, correction, modes);
        for (var i = 0; i < _rows.Length; i++)
        {
            var change = Multiply(i, correction);
            residuals[i] -= weights.IsEmpty ? change : Math.Sqrt(weights[i]) * change;
        }
    }

    // The gradient relies on A'W^1/2 r = u for the modes u and the weighted residuals r of a projected column. Rounding of r
    // breaks this in proportion to the group factor. Set the error e = A'W^1/2 r - u, and return |e| |u| relative to the sum of
    // squares of the column. This bounds what e does to the derivative with respect to a relative change of the factor.
    internal double GetImbalance(ReadOnlySpan<double> weights, ReadOnlySpan<double> projected, double[] error)
    {
        var modes = projected[..Dimension];
        var residuals = projected[Dimension..];
        PinnedPrimitives.Negate(modes, error);
        for (var i = 0; i < _rows.Length; i++)
        {
            AddRow(i, weights.IsEmpty ? residuals[i] : Math.Sqrt(weights[i]) * residuals[i], error);
        }

        return PinnedPrimitives.Norm<double>(error) * PinnedPrimitives.Norm(modes) / PinnedPrimitives.SumOfSquares(projected);
    }

    // Factor K = I + A'WA for the group coordinates.
    internal MixedSystem Factor(ReadOnlySpan<double> weights = default)
    {
        if (Factorization == MixedModelFactorization.Sparse)
        {
            return SparseFactor(weights);
        }

        var order = Dimension;
        var matrix = new double[checked(order * order)];
        for (var j = 0; j < order; j++)
        {
            matrix[j * order + j] = 1;
        }

        for (var i = 0; i < _rows.Length; i++)
        {
            var weight = weights.IsEmpty ? 1 : weights[i];
            var row = _rows[i];
            var indices = _indices[i];
            for (var j = 0; j < _localWidth; j++)
            {
                var value = weight * row[j];
                for (var k = 0; k <= j; k++)
                {
                    matrix[indices[j] * order + indices[k]] += value * row[k];
                }
            }
        }

        for (var j = 0; j < order; j++)
        {
            for (var k = 0; k < j; k++)
            {
                matrix[k * order + j] = matrix[j * order + k];
            }
        }

        return new DenseMixedSystem(CholeskyFactorization.Create<double>(new ReadOnlyTensorSpan<double>(matrix, [order, order])));
    }

    private SparseMixedSystem SparseFactor(ReadOnlySpan<double> weights)
    {
        var pattern = _groupPattern ??= new(Dimension, _indices);
        var matrix = new double[pattern.Count];
        for (var j = 0; j < Dimension; j++)
        {
            matrix[pattern.Start(j)] = 1;
        }

        for (var i = 0; i < _rows.Length; i++)
        {
            var weight = weights.IsEmpty ? 1 : weights[i];
            var indices = _indices[i];
            var row = _rows[i];
            for (var j = 0; j < _localWidth; j++)
            {
                var value = weight * row[j];
                for (var k = 0; k <= j; k++)
                {
                    matrix[pattern.Entry(indices[j], indices[k])] += value * row[k];
                }
            }
        }

        return new SparseMixedSystem(pattern, matrix);
    }

    internal ReadOnlySpan<int> GroupCoordinates(int i) => _indices[i];

    // The entry of a row of A, for a design with one block of one column.
    internal double Loading(int i) => _rows[i][0];

    internal void SolveRow(MixedSystem system, int i, Span<double> result) => system.SolveRow(_indices[i], _rows[i], result);

    // The factors L of the covariances of the original columns, for parameters of the orthonormal ones.
    internal double[] RestoreFactors(ReadOnlySpan<double> point)
    {
        var result = point[..ParameterCount].ToArray();
        var block = 0;
        var t = 0;
        while (t < ParameterCount)
        {
            var order = _entries[t].Block.Design.ColumnCount;
            var end = t;
            while (end < ParameterCount && _entries[end].Block == _entries[t].Block)
            {
                end++;
            }

            if (_bases[block++] is { } basis)
            {
                var rows = new double[order * order];
                for (var j = t; j < end; j++)
                {
                    rows[_entries[j].Row * order + _entries[j].Column] = point[j];
                }

                // R^-1 L has the right product with its transpose, but it is not triangular. Add its columns one at a time.
                RestoreRows(basis, order, rows);
                var factor = result.AsSpan(t, end - t);
                factor.Clear();
                var column = new double[order];
                for (var k = 0; k < order; k++)
                {
                    for (var j = 0; j < order; j++)
                    {
                        column[j] = rows[j * order + k];
                    }

                    AddOuterProduct(factor, column);
                }
            }

            t = end;
        }

        return result;
    }

    // Replace a square factor F by R^-1 F. A block in its original columns has no R.
    private static void RestoreRows(double[]? basis, int order, double[] factor)
    {
        if (basis is null)
        {
            return;
        }

        var column = new double[order];
        for (var k = 0; k < order; k++)
        {
            for (var j = 0; j < order; j++)
            {
                column[j] = factor[j * order + k];
            }

            PopulationColumns.Solve(basis, order, column);
            for (var j = 0; j < order; j++)
            {
                factor[j * order + k] = column[j];
            }
        }
    }

    // The effects of the groups at the modes u, with the factored system K of those modes.
    internal IReadOnlyList<FittedGroupEffects> Effects(ReadOnlySpan<double> point, ReadOnlySpan<double> u, double dispersion,
        MixedSystem system)
    {
        var effects = ImmutableArray.CreateBuilder<FittedGroupEffects>(_spec.Varying.Count);
        var t = 0;
        var start = 0;
        foreach (var block in _spec.Varying)
        {
            var q = block.Design.ColumnCount;
            var factor = new double[checked(q * q)];
            var singular = false;
            while (t < ParameterCount && _entries[t].Block == block)
            {
                var entry = _entries[t];
                // Test the largest contribution to the linear predictor, independent of column units.
                singular |= entry.Row == entry.Column && point[t] * ColumnMagnitude(t) < SingularFactor;
                factor[entry.Row * q + entry.Column] = point[t++];
            }

            RestoreRows(_bases[effects.Count], q, factor);
            var covariance = new double[factor.Length];
            var levels = _activeLevels[effects.Count];
            var modes = new double[checked(q * block.Groups.Count)];
            for (var j = 0; j < q; j++)
            {
                var row = factor.AsSpan(j * q, q);
                for (var g = 0; g < levels.Length; g++)
                {
                    var mode = PinnedPrimitives.Dot(row, u.Slice(start + g * q, q));
                    if (!double.IsFinite(mode))
                    {
                        throw new OverflowException("A group mode is not representable in the original units.");
                    }

                    modes[levels[g] * q + j] = mode;
                }
            }

            // The standard deviation of a deviation, given the responses. For a level without rows, that is the one between
            // the groups, which the scaled factor below gives.
            var errors = new double[modes.Length];
            for (var j = 0; j < q; j++)
            {
                var row = factor.AsSpan(j * q, q);
                for (var g = 0; g < levels.Length; g++)
                {
                    var error = Math.Sqrt(dispersion) * ConditionalError(system, start + g * q, row);
                    if (!double.IsFinite(error))
                    {
                        throw new OverflowException("The error of a group mode is not representable in the original units.");
                    }

                    errors[levels[g] * q + j] = error;
                }
            }

            // The modes already have response units. Apply sigma to L before squaring
            // so a large relative factor need not overflow at a small residual scale.
            PinnedPrimitives.Multiply<double>(factor, Math.Sqrt(dispersion), factor);
            for (var j = 0; j < q; j++)
            {
                var row = factor.AsSpan(j * q, q);
                for (var k = 0; k <= j; k++)
                {
                    var value = PinnedPrimitives.Dot<double>(row, factor.AsSpan(k * q, q));
                    if (!double.IsFinite(value))
                    {
                        throw new OverflowException("Group covariance is not representable in the original units.");
                    }

                    covariance[j * q + k] = covariance[k * q + j] = value;
                }
            }

            // A variance can round to zero where its root does not, so take the length of each row of the factor.
            var between = new double[q];
            for (var j = 0; j < q; j++)
            {
                foreach (var value in factor.AsSpan(j * q, q))
                {
                    between[j] = double.Hypot(between[j], value);
                }
            }

            foreach (var level in Enumerable.Range(0, block.Groups.Count).Except(levels))
            {
                between.CopyTo(errors, level * q);
            }

            effects.Add(new(block, covariance, modes, errors, singular));
            start += levels.Length * q;
        }

        return effects.MoveToImmutable();
    }

    // Given the responses, the coordinates of a group have the covariance K^-1 for a residual variance of one. A deviation
    // is their product with a row l of the factor, so its variance is l K^-1 l'.
    private static double ConditionalError(MixedSystem system, int start, ReadOnlySpan<double> row)
    {
        // Large units or effects could overflow the squares.
        var size = Math.Abs(TensorPrimitives.MaxMagnitude(row));
        if (size == 0)
        {
            return 0;
        }

        var variance = 0.0;
        for (var j = 0; j < row.Length; j++)
        {
            for (var k = 0; k < row.Length; k++)
            {
                variance += row[j] / size * (row[k] / size) * system.Inverse(start + j, start + k);
            }
        }

        return size * Math.Sqrt(variance);
    }
}
