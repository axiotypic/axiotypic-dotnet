// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>Full-column-rank least squares using pivoted QR and minimum-norm least squares using SVD.</summary>
/// <remarks>
/// <para>
/// Supply the design exactly as it should be fitted, including any constant column.
/// Use <c>MultipleLinearRegression</c>, in Axiotypic.Statistics, for automatic intercepts and inference.
/// A factored design owns its storage and can be reused with different responses.
/// </para>
/// <para>
/// The solution from the factors gets one correction. See
/// <see href="https://doi.org/10.1007/BF01436084">Businger and Golub (1965)</see> for the factors and section 7 of
/// <see href="https://doi.org/10.1007/BF02166032">Golub and Wilkinson (1966)</see> for the correction.
/// </para>
/// </remarks>
public sealed partial class LeastSquares
{
    private const string ResponseLength = "Expected one response per row.";

    private readonly double[] _design;
    private readonly QrFactorization _qr;
    private readonly int _observations;
    private readonly bool _intercept;
    private readonly double[] _origins;
    private readonly int[] _exponents;
    private readonly UnscaledEntry[] _unscaled;

    // A check of the columns calculates these before the first fit, which then uses them.
    private Scaled[]? _lengths;
    private double[]? _inverse;

    private LeastSquares(double[] design, int observations, int[] exponents, double[] origins, bool intercept,
        UnscaledEntry[] unscaled)
    {
        _design = design;
        _observations = observations;
        _exponents = exponents;
        _origins = origins;
        _intercept = intercept;
        _unscaled = unscaled;
        var rows = design.Length / exponents.Length;
        _qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(design, [rows, exponents.Length]),
            pivotColumns: true);
    }

    // Only a solver that was created without the rank check needs this, before its first solution.
    internal void EnsureSolvable() => _qr.EnsureSolvable();

    // Whether every column of the caller is so far from the others that no part of the columns before it can rebuild it to within
    // the tolerance, relative to the size of the column plus the sizes of the pieces. This only compares bounds, so columns that
    // fail can still be independent.
    //
    // The row of P R⁻¹ for column j has the length 1 / d, where d is the distance from that column of the scaled design to the
    // span of all the others. So at least d is left of it. The weight of column k in the closest combination is at most the
    // length of column j divided by the distance of column k. A column of the caller is a scaled one plus a multiple of the ones.
    // That multiple counts twice, because it also changes the weight of the ones.
    internal bool AreClearlyIndependent(double tolerance)
    {
        if (!_qr.HasFullRank())
        {
            return false;
        }

        _lengths = MeasureColumns();
        _inverse = InvertFactor();
        var p = ColumnCount;
        using var buffer = new PooledBuffer<double>(p);
        var inverseDistances = buffer.Values;
        var pieces = 1.0;
        for (var j = 0; j < p; j++)
        {
            inverseDistances[j] = PinnedPrimitives.Norm<double>(_inverse.AsSpan(j * p, p));
            pieces += (_lengths[j].Value + Shift(j)) * inverseDistances[j];
        }

        for (var j = 0; j < p; j++)
        {
            // The factor of two allows for rounding in the distances.
            if (!(2 * tolerance * (_lengths[j].Value * pieces + Shift(j)) * inverseDistances[j] < 1))
            {
                return false;
            }
        }

        return true;

        // Only a design with an intercept has origins. Then the first column is the ones.
        double Shift(int j) => 2 * Math.Abs(_origins[j]) * _lengths[0].Value;
    }

    // Writes each column of the design that the caller supplied, one after the other. Each is divided by a power of two and has
    // the coordinates of Q, so it has only as many entries as there are columns. The lengths and the angles stay the same.
    internal void CopyColumns(Span<double> destination)
    {
        _qr.CopyRColumns(destination);
        var p = ColumnCount;
        for (var j = 0; j < p; j++)
        {
            if (_origins[j] == 0)
            {
                continue;
            }

            // Only a design with an intercept has origins. Then the first column is the ones. The origin of a constant column can
            // be near the largest double.
            var exponent = Math.Max(0, Math.ILogB(_origins[j]));
            var column = destination.Slice(j * p, p);
            PinnedPrimitives.Multiply(column, Math.ScaleB(1, -exponent), column);
            PinnedPrimitives.FusedMultiplyAdd(destination[..p], Math.ScaleB(_origins[j], -exponent), column, column);
        }
    }

    // The two triangular solves in refinement can each lose half the significand. If the caller rounded the rows, that
    // error grows with the square of the condition number, and no solve of the rounded rows can remove it.
    internal bool NeedsRidgeRefinement(bool roundedRows = false) =>
        _qr.EstimateRCondition() >= (1 << (roundedRows ? 10 : 26));

    /// <summary>Number of observations in the design.</summary>
    public int RowCount => _qr.RowCount;

    /// <summary>Number of coefficients in the design.</summary>
    public int ColumnCount => _qr.ColumnCount;

    /// <summary>Copies and factors a nonempty, finite design in double precision.</summary>
    /// <exception cref="NumericsArgumentException">The design does not have two dimensions, is empty, or has a value that
    /// is not real and finite.</exception>
    /// <exception cref="InvalidOperationException">The design is wide or numerically rank deficient.</exception>
    public static LeastSquares Create<T>(in ReadOnlyTensorSpan<T> design) where T : struct, INumberBase<T>
        => CreateCore(design, includeIntercept: false, [], nameof(design));

    // Only an unpenalized intercept permits an origin shift. The penalty rows
    // have zero response and one diagonal entry per penalized column. See Golub
    // (1965), section 5, https://doi.org/10.1007/BF01436075.
    internal static LeastSquares CreateRidge(in ReadOnlyTensorSpan<double> design,
        bool includeIntercept, ReadOnlySpan<double> penaltyRoots)
        => CreateCore(design, includeIntercept, penaltyRoots, nameof(design));

    // Compare the lengths first, so that a response of the wrong length does not wait for a factorization. A caller that has a
    // rank check of its own can leave out this one, and then call EnsureSolvable.
    internal static LeastSquares CreateFor<TX, TY>(in ReadOnlyTensorSpan<TX> design, ReadOnlySpan<TY> response,
        bool includeIntercept, bool checkRank = true, [CallerArgumentExpression(nameof(design))] string? name = null)
        where TX : struct, INumberBase<TX>
    {
        CheckResponseLength(response.Length, TensorViews.Dimensions(design, name).Rows, nameof(response));
        return CreateCore(design, includeIntercept, [], name, checkRank);
    }

    // A broadcast response can describe more values than fit in a row buffer.
    internal static TensorSample<T> ReadResponse<T>(ReadOnlyTensorSpan<T> response, int rows)
    {
        CheckResponseLength(TensorViews.VectorLength(response), rows, nameof(response));
        return new TensorSample<T>(response);
    }

    private static void CheckResponseLength(int length, int rows, string name)
    {
        if (length != rows)
        {
            throw new NumericsArgumentException(ResponseLength, name);
        }
    }

    private static LeastSquares CreateCore<T>(in ReadOnlyTensorSpan<T> design, bool includeIntercept,
        ReadOnlySpan<double> penaltyRoots, string? name, bool checkRank = true)
        where T : struct, INumberBase<T>
    {
        var (n, count) = TensorViews.Dimensions(design, name);
        if (n == 0 || count == 0)
        {
            throw new NumericsArgumentException("Expected a nonempty design.", name);
        }

        var first = includeIntercept ? 1 : 0;
        var p = checked(count + first);
        var rows = penaltyRoots.IsEmpty ? n : checked(n + count);
        if (p > rows)
        {
            throw new InvalidOperationException("The design has more coefficients than observations.");
        }

        // A power of two per column makes the QR rank check insensitive to changes
        // of units. An origin shift is legal only when we also fit a constant.
        var matrix = new double[checked(rows * p)];
        var exponents = new int[p];
        var origins = new double[p];
        List<UnscaledEntry>? unscaled = null;
        using var pooledColumn = new PooledBuffer<double>(n);
        using var pooledEntries = new PooledBuffer<T>(n);
        var column = pooledColumn.Values;
        for (var j = 0; j < p; j++)
        {
            if (includeIntercept && j == 0)
            {
                for (var i = 0; i < n; i++)
                {
                    matrix[i * p] = 1;
                }

                continue;
            }

            var entries = TensorViews.ReadLane(design, [0, j - first], 0, pooledEntries.Values);
            for (var i = 0; i < n; i++)
            {
                column[i] = DenseMatrix.Read(entries[i], name);
            }

            var scale = new SampleCenter<double, double>(column, aboutZero: !includeIntercept);
            // The penalty row participates in scaling, but not in the origin shift.
            var exponent = scale.Exponent;
            if (!penaltyRoots.IsEmpty)
            {
                var penaltyRoot = penaltyRoots[j - first];
                exponent = Math.Max(exponent, Math.ILogB(penaltyRoot));
                var row = n + j - first;
                matrix[row * p + j] = ScaleEntry(penaltyRoot, exponent, row, j, ref unscaled);
            }

            exponents[j] = exponent;
            origins[j] = Math.ScaleB(scale.Origin, -exponent);
            for (var i = 0; i < n; i++)
            {
                matrix[i * p + j] = ScaleEntry(column[i] - scale.Origin, exponent, i, j, ref unscaled);
            }
        }

        // The columns came one after the other, and the sort keeps their order within a row.
        var solver = new LeastSquares(matrix, n, exponents, origins, includeIntercept,
            unscaled is null ? [] : [.. unscaled.OrderBy(entry => entry.Row)]);
        if (checkRank)
        {
            solver.EnsureSolvable();
        }

        return solver;
    }

    /// <summary>Minimizes the Euclidean norm of response minus design times coefficients.</summary>
    /// <remarks>A fitted value or residual outside the range of a double is infinite.</remarks>
    /// <exception cref="NumericsArgumentException">The design does not have two dimensions, is empty, or has a value that
    /// is not real and finite, or the response has the wrong length or such a value.</exception>
    /// <exception cref="InvalidOperationException">The design is wide or numerically rank deficient.</exception>
    /// <exception cref="OverflowException">A coefficient is outside the range of a double.</exception>
    public static LeastSquaresResult Solve<TX, TY>(in ReadOnlyTensorSpan<TX> design, ReadOnlySpan<TY> response)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
        => CreateFor(design, response, includeIntercept: false).Solve(response);

    /// <summary>Solves with a rank-one response, including a strided view.</summary>
    /// <inheritdoc cref="Solve{TX, TY}(in ReadOnlyTensorSpan{TX}, ReadOnlySpan{TY})"/>
    public static LeastSquaresResult Solve<TX, TY>(in ReadOnlyTensorSpan<TX> design,
        in ReadOnlyTensorSpan<TY> response)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
    {
        using var sample = ReadResponse(response, TensorViews.Dimensions(design).Rows);
        return Solve(design, sample.Values);
    }

    /// <summary>
    /// Computes a minimum-norm solution by SVD, including for wide or rank-deficient designs.
    /// The rank cutoff follows <see cref="SvdFactorization.GetRank"/>.
    /// </summary>
    /// <remarks>See <see href="https://doi.org/10.1007/BF02163027">Golub and Reinsch (1970)</see>.</remarks>
    /// <exception cref="NumericsArgumentException">The design does not have two dimensions, is empty, or has a value that
    /// is not real and finite, or the response has the wrong length or such a value.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is negative or not finite.</exception>
    /// <exception cref="OverflowException">A coefficient, fitted value or residual is outside the range of a
    /// double.</exception>
#pragma warning disable RS0026 // The type of the response tells the two overloads apart.
    public static LeastSquaresResult SolveMinimumNorm<TX, TY>(in ReadOnlyTensorSpan<TX> design,
        ReadOnlySpan<TY> response, double? relativeTolerance = null)
#pragma warning restore RS0026
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
    {
        SvdFactorization.ValidateTolerance(relativeTolerance);
        CheckResponseLength(response.Length, DenseMatrix.Shape(design).Rows, nameof(response));

        var values = new double[response.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = DenseMatrix.Read(response[i], nameof(response));
        }

        var svd = SvdFactorization.Create(design, nameof(design));
        return SolveMinimumNorm(design, svd, svd.GetRank(relativeTolerance), values);
    }

    // Solves with factors of the design that the caller can use for more than one response. The result takes ownership of the
    // finite response and replaces it with the fitted values.
    internal static LeastSquaresResult SolveMinimumNorm<TX>(in ReadOnlyTensorSpan<TX> design, SvdFactorization svd, int rank,
        double[] response) where TX : struct, INumberBase<TX>
    {
        var (m, n) = (svd.RowCount, svd.ColumnCount);
        var fitted = response;
        var coefficients = new double[n];
        svd.SolveWithRank(fitted, coefficients, rank);
        var residuals = new double[m];
        Scaled[]? exceptional = null;
        using var rows = new MatrixLanes<TX>(design, reread: false);
        using var pooledRow = new PooledBuffer<double>(n);
        var row = pooledRow.Values;
        var norm = new ScaledNorm();
        for (var i = 0; i < m; i++)
        {
            var entries = rows.Get(i);
            for (var j = 0; j < n; j++)
            {
                row[j] = DenseMatrix.Read(entries[j], nameof(design));
            }

            residuals[i] = SpectralProduct.Difference(fitted[i], row, coefficients, out var residual);
            KeepResidual(residuals, i, residual, ref exceptional);
            // Subtract from zero, because a negated zero would be -0.
            fitted[i] = 0.0 - SpectralProduct.Difference(0, row, coefficients, out _);
            // Keep the norm scaled so successive subnormal terms can accumulate.
            norm.Add(residual.Normalize());
        }

        return new LeastSquaresResult(coefficients, fitted, residuals, rank, norm.Length)
        {
            ExceptionalResiduals = exceptional,
        };
    }

    /// <summary>Computes a minimum-norm solution with a rank-one response, including a strided view.</summary>
    /// <inheritdoc cref="SolveMinimumNorm{TX, TY}(in ReadOnlyTensorSpan{TX}, ReadOnlySpan{TY}, double?)"/>
#pragma warning disable RS0026 // The type of the response tells the two overloads apart.
    public static LeastSquaresResult SolveMinimumNorm<TX, TY>(in ReadOnlyTensorSpan<TX> design,
        in ReadOnlyTensorSpan<TY> response, double? relativeTolerance = null)
#pragma warning restore RS0026
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
    {
        using var sample = ReadResponse(response, TensorViews.Dimensions(design).Rows);
        return SolveMinimumNorm(design, sample.Values, relativeTolerance);
    }

    /// <summary>Solves for another finite response using the stored factors.</summary>
    /// <remarks>A fitted value or residual outside the range of a double is infinite.</remarks>
    /// <exception cref="NumericsArgumentException">The response has the wrong length or a value that is not
    /// real and finite.</exception>
    /// <exception cref="OverflowException">A coefficient is outside the range of a double.</exception>
    public LeastSquaresResult Solve<T>(ReadOnlySpan<T> response) where T : struct, INumberBase<T>
        => new(SolveCore(response, regression: false));

    /// <summary>Solves for another rank-one response using the stored factors.</summary>
    /// <inheritdoc cref="Solve{T}(ReadOnlySpan{T})"/>
    public LeastSquaresResult Solve<T>(in ReadOnlyTensorSpan<T> response) where T : struct, INumberBase<T>
    {
        using var sample = ReadResponse(response, _observations);
        return Solve(sample.Values);
    }

    // The caller can have rounded each response, and then gives the part that the rounding removed. A correction uses that part.
    // Other fits use it if restore is true. If restore is null, they use it if it is long enough to change the tests. If the
    // part is only noise, a fit without residuals stays exact. A correction is made only if the movement is more than allowed.
    internal RegressionSolution SolveRegression<T>(ReadOnlySpan<T> response, bool correct = true,
        ReadOnlySpan<double> removed = default, bool? restore = null, bool isNoise = false,
        double allowed = RegressionRounding.Largest) where T : struct, INumberBase<T>
    {
        var lengths = _lengths ?? MeasureColumns();
        var degreesOfFreedom = RowCount - ColumnCount;
        var solution = SolveCore(response, regression: true, restore == true ? removed : default);
        if (!Correct(response, removed, ref solution) && restore is null &&
            IsLong(ScaledNorm.Measure(removed), solution.ResidualNorm, degreesOfFreedom, isNoise))
        {
            solution = SolveCore(response, regression: true, removed);
            Correct(response, removed, ref solution);
        }

        var factor = degreesOfFreedom == 0 ? null : GetCovarianceFactor(lengths);
        return new RegressionSolution(solution, _intercept, _origins, _exponents, factor, lengths);

        bool Correct(ReadOnlySpan<T> response, ReadOnlySpan<double> removed, ref Solution fit)
        {
            if (!correct || degreesOfFreedom == 0 || fit.ResidualNorm.Value == 0 || fit.Estimates.SmallWeights is not null ||
                GetMovement(fit) <= allowed ||
                FindCorrection(response, removed, fit.Estimates) is not { } correction)
            {
                return false;
            }

            var result = EvaluateRows(correction.Estimates, correction.Response, correction.Removed, 0, regression: true);
            // The residuals can still lose digits if they are about 1e24 times smaller than the terms.
            if (!RegressionRounding.KeepsResiduals(GetMovement(result), ColumnCount))
            {
                return false;
            }

            fit = result with { IsComplete = true };
            return true;
        }

        double GetMovement(in Solution fit) => RegressionRounding.GetMovement(fit.Estimates with { SmallWeights = null }, lengths,
            fit.ResidualNorm, degreesOfFreedom);
    }

    // Solves a model that has only an intercept. The mean of a large response rounds to a double, and then each residual has that
    // error. If the caller removed a part from the response, this subtracts an origin first and puts the part back.
    internal static LeastSquaresResult SolveMean(in ReadOnlyTensorSpan<double> ones, ReadOnlySpan<double> response,
        ReadOnlySpan<double> removed, bool? restore, bool isNoise)
    {
        var solution = Solve(ones, response);
        if (removed.IsEmpty || restore == false)
        {
            return solution;
        }

        var norm = new ScaledNorm();
        norm.Add(ScaledNorm.Measure(removed));
        norm.Add(new Scaled(solution.Coefficients[0] * RegressionRounding.UnitRoundoff * Math.Sqrt(response.Length), 0).Normalize());
        var origin = new SampleCenter<double, double>(response).Origin;
        if (origin == 0 ||
            (restore is null && !IsLong(norm.Length, solution.ScaledResidualNorm, solution.DegreesOfFreedom, isNoise)))
        {
            return solution;
        }

        var values = new double[response.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = response[i] - origin + removed[i];
        }

        var centered = Solve(ones, values);
        var fitted = centered.FittedValues.ToArray();
        PinnedPrimitives.Add(fitted, origin, fitted);
        var mean = origin + centered.Coefficients[0];
        return new LeastSquaresResult([mean], fitted, centered.Residuals.ToArray(), rank: 1, centered.ScaledResidualNorm)
        {
            IsComplete = true,
            MeanRounding = FloatingPointSummation<double>.RoundingError(origin, centered.Coefficients[0], mean),
            ExceptionalResiduals = centered.ExceptionalResiduals,
        };
    }

    // Whether an error of this length could change the tests. Without residuals or degrees of freedom, there is no standard
    // deviation to compare with. Any error then counts, except noise in a fit that has degrees of freedom but no residuals.
    private static bool IsLong(Scaled error, Scaled residualNorm, int degreesOfFreedom, bool isNoise) => error.Value != 0 &&
        (degreesOfFreedom == 0 || (residualNorm.Value == 0
            ? !isNoise
            : !(error.Ratio(residualNorm) * Math.Sqrt(degreesOfFreedom) <= RegressionRounding.Largest)));

    private Scaled[] MeasureColumns()
    {
        var squares = new double[ColumnCount];
        for (var i = 0; i < RowCount; i++)
        {
            var row = _design.AsSpan(i * ColumnCount, ColumnCount);
            PinnedPrimitives.MultiplyAdd(row, row, squares, squares);
        }

        return Array.ConvertAll(squares, square => new Scaled(Math.Sqrt(square), 0));
    }

    private double[] GetCovarianceFactor(ReadOnlySpan<Scaled> lengths)
    {
        // The result owns its factor, so use the stored one only once.
        var factor = _inverse ?? InvertFactor();
        _inverse = null;
        if (!(RegressionRounding.GetFactorChange(lengths, factor) <= RegressionRounding.LargestUncorrected))
        {
            CorrectCovarianceFactor(factor);
        }

        return factor;
    }

    // For the scaled design A P = Q R, the covariance factor is P R⁻¹. This solves for its columns, and never forms the normal
    // equations or Q.
    private double[] InvertFactor()
    {
        var factor = new double[checked(ColumnCount * ColumnCount)];
        var column = new double[ColumnCount];
        for (var j = 0; j < ColumnCount; j++)
        {
            Array.Clear(column);
            column[j] = 1;
            _qr.SolveR(column);
            for (var k = 0; k < ColumnCount; k++)
            {
                factor[_qr.ColumnPermutation[k] * ColumnCount + j] = column[k];
            }
        }

        return factor;
    }

    // With the right factor F, the columns of W = A F have length one and are at right angles to each other. Rounding in R
    // changes that. For Wᵀ W = L Lᵀ, the factor F L⁻ᵀ is right again. The terms of W are large and nearly cancel, so each sum
    // carries its rounding errors.
    private void CorrectCovarianceFactor(double[] factor)
    {
        var p = ColumnCount;
        var count = LeastSquaresLanes.Count;
        var width = (p + count - 1) / count * count;
        var sums = new double[width];
        var corrections = new double[width];
        var entries = new double[width];
        var products = new double[factor.Length];
        for (var i = 0; i < RowCount; i++)
        {
            Array.Clear(sums);
            Array.Clear(corrections);
            for (var k = 0; k < p; k++)
            {
                LeastSquaresLanes.AddGradient(factor.AsSpan(k * p, p), _design[i * p + k], 0, sums, corrections, entries);
            }

            PinnedPrimitives.Add(sums, corrections, sums);
            for (var j = 0; j < p; j++)
            {
                var row = products.AsSpan(j * p, j + 1);
                PinnedPrimitives.MultiplyAdd(sums.AsSpan(0, j + 1), sums[j], row, row);
            }
        }

        var change = 0.0;
        for (var j = 0; j < p; j++)
        {
            for (var k = 0; k < j; k++)
            {
                products[k * p + j] = products[j * p + k];
                change += 2 * products[j * p + k] * products[j * p + k];
            }

            change += (products[j * p + j] - 1) * (products[j * p + j] - 1);
        }

        // A smaller change leaves a positive definite matrix. A larger one needs a condition number that allows no tests.
        if (!(change < 0.25))
        {
            return;
        }

        var root = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(products, [p, p]));
        for (var k = 0; k < p; k++)
        {
            var row = factor.AsSpan(k * p, p);
            root.SolveLower(row, row);
        }
    }

    // Rounding the weights moved the fitted values too far from the least-squares ones. This finds what each weight lost, as a
    // second double. It repeats the refinement of SolveAndRefine with the residuals of both parts. The parts add up in the way
    // that the two solutions of a split response do, so predictions and saved models need nothing new.
    // The result is null if the steps do not get shorter. The columns then nearly repeat each other, or the weights fit the
    // response exactly and only have no exact double.
    private (Estimates Estimates, double[] Response, double[] Removed)? FindCorrection<T>(ReadOnlySpan<T> response,
        ReadOnlySpan<double> removed, in Estimates estimates) where T : struct, INumberBase<T>
    {
        var (_, weights, _, origin, exponent) = estimates;
        if (Math.Abs(exponent) > Scaled.SplitExponent / 2)
        {
            // In the units of the second part, a correction might be out of range.
            return null;
        }

        var scaled = new double[RowCount];
        var small = new double[RowCount];
        var start = Math.ScaleB(origin, exponent);
        for (var i = 0; i < _observations; i++)
        {
            scaled[i] = Math.ScaleB(DenseMatrix.Read(response[i], nameof(response)) - start, -exponent);
            small[i] = removed.IsEmpty ? 0 : Math.ScaleB(removed[i], -exponent);
        }

        var rest = new double[ColumnCount];
        var step = new double[ColumnCount];
        var permutation = _qr.ColumnPermutation;
        for (var previous = double.PositiveInfinity; ;)
        {
            // Rᵀ z = Pᵀ Aᵀ r, for the residuals r. The length of z is how far the fitted values are from the right ones.
            var sigma = GetGradient(scaled, small, weights, rest, step) / Math.Sqrt(RowCount - ColumnCount);
            _qr.SolveR(step, transpose: true);
            var length = PinnedPrimitives.Norm<double>(step);
            if (sigma != 0 && length <= RegressionRounding.Unfinished * sigma)
            {
                break;
            }

            if (sigma == 0 || !(length <= previous / 2))
            {
                return null;
            }

            previous = length;
            _qr.SolveR(step);
            for (var j = 0; j < step.Length; j++)
            {
                rest[permutation[j]] += step[j];
            }
        }

        SetScale(rest);
        SetScale(small);
        return (new Estimates(RestoreCoefficients(weights, rest, origin, exponent), weights, rest, origin, exponent), scaled, small);

        void SetScale(double[] values) => PinnedPrimitives.ScaleB(values, exponent + Scaled.SplitExponent, values);
    }

    // Writes Pᵀ Aᵀ r for the residuals r = b + small - A (x + rest), and returns the length of r.
    private double GetGradient(ReadOnlySpan<double> response, ReadOnlySpan<double> small, ReadOnlySpan<double> weights,
        ReadOnlySpan<double> rest, Span<double> gradient)
    {
        var count = LeastSquaresLanes.Count;
        var width = (ColumnCount + count - 1) / count * count;
        var sums = new double[width];
        var corrections = new double[width];
        var entries = new double[width];
        var square = 0.0;
        for (var i = 0; i < RowCount; i++)
        {
            var row = _design.AsSpan(i * ColumnCount, ColumnCount);
            var residual = Accumulate(response[i], row, weights, small[i]);
            Subtract(ref residual, row, rest);
            var high = residual.GetSum();
            residual.Add(-high);
            LeastSquaresLanes.AddGradient(row, high, residual.GetSum(), sums, corrections, entries);
            square += high * high;
        }

        var permutation = _qr.ColumnPermutation;
        for (var j = 0; j < gradient.Length; j++)
        {
            gradient[j] = sums[permutation[j]] + corrections[permutation[j]];
        }

        return Math.Sqrt(square);
    }

    internal PredictorSolution SolvePredictor<T>(ReadOnlySpan<T> response)
        where T : struct, INumberBase<T>
        => new(SolveCoefficients(response).Estimates, _intercept, _origins, _exponents);

    /// <summary>What a multiple linear regression makes its result from. Factor is null for a saturated fit.</summary>
    internal readonly record struct RegressionSolution(Solution Solution, bool HasIntercept, double[] Origins,
        int[] Exponents, double[]? Factor, Scaled[] Lengths);

    /// <summary>What a multiple linear regression makes its predictor from.</summary>
    internal readonly record struct PredictorSolution(Estimates Estimates, bool HasIntercept, double[] Origins, int[] Exponents);

    // Keep the coefficient-sized state separate from all observation-sized workspaces.
    internal readonly record struct Estimates(double[] Coefficients, double[] Weights, double[]? SmallWeights,
        double ResponseOrigin, int ResponseExponent);

    internal readonly record struct Solution(Estimates Estimates, double[] Fitted, double[] Residuals,
        Scaled ResidualNorm, Scaled ModelNorm, Scaled TotalNorm, Scaled[]? ExceptionalResiduals, bool IsComplete = false);

    private (Estimates Estimates, double[] Response, double[]? SmallResponse, double Mean) SolveCoefficients<T>(
        ReadOnlySpan<T> response, ReadOnlySpan<double> removed = default, bool forceSplit = false)
        where T : struct, INumberBase<T>
    {
        CheckResponseLength(response.Length, _observations, nameof(response));

        var fitted = new double[RowCount];
        var smallest = double.PositiveInfinity;
        for (var i = 0; i < _observations; i++)
        {
            fitted[i] = DenseMatrix.Read(response[i], nameof(response));
            if (fitted[i] != 0)
            {
                smallest = Math.Min(smallest, Math.Abs(fitted[i]));
            }
        }

        var scale = new SampleCenter<double, double>(fitted.AsSpan(0, _observations), aboutZero: !_intercept);
        // If one scale could erase an observation, use linearity in the response.
        // Keep the two solutions separate through prediction and residual evaluation.
        var split = scale.Origin == 0 && (forceSplit || scale.Exponent - Math.ILogB(smallest) > 900);
        var exponent = split ? Scaled.SplitExponent : scale.Exponent;
        var origin = Math.ScaleB(scale.Origin, -exponent);
        var small = split ? new double[RowCount] : null;
        // After an origin is subtracted, the numbers are small enough to hold the part that the caller removed.
        var restore = scale.Origin != 0 && !removed.IsEmpty;
        for (var i = 0; i < _observations; i++)
        {
            if (small is not null && Math.Abs(fitted[i]) < 1)
            {
                small[i] = Math.ScaleB(fitted[i], Scaled.SplitExponent);
                fitted[i] = 0;
            }
            else
            {
                var value = fitted[i] - scale.Origin;
                fitted[i] = Math.ScaleB(restore ? value + removed[i] : value, -exponent);
            }
        }

        var mean = restore ? Reduction.Mean<double, double>(fitted.AsSpan(0, _observations)) : scale.MeanOffset;

        var step = new double[ColumnCount];
        var weights = SolveAndRefine(fitted, step);
        var rest = small is null ? null : SolveAndRefine(small, step);
        // After an origin is subtracted, the rounding of the responses is larger than what these entries do to the weights.
        if (_unscaled.Length != 0 && scale.Origin == 0)
        {
            if (small is not null)
            {
                rest = SolveUnscaled(fitted, small, weights, rest, exponent, -Scaled.SplitExponent, step);
            }
            else if (!weights.All(OutweighsUnscaled))
            {
                // Far below the scale of the response, but with room for the weights. One set of weights can hold the sum unless the
                // entries are all that a weight depends on. The second set of a split response can then hold smaller numbers, if the
                // response is not small itself.
                var unit = exponent - 1000;
                var second = SolveUnscaled(fitted, null, weights, null, exponent, unit, step);
                if (!TryAddWeights(weights, exponent, second, unit) && exponent > -Scaled.SplitExponent)
                {
                    return SolveCoefficients(response, removed, forceSplit: true);
                }
            }
        }

        if (scale.Origin == 0 && small is null && !removed.IsEmpty && Math.Abs(exponent) <= Scaled.SplitExponent / 2)
        {
            // Without an origin, only the weights and the residuals can hold the part. The least-squares solution is linear in the
            // response, so solve for the part alone and add the weights.
            small = new double[RowCount];
            PinnedPrimitives.ScaleB(removed, -exponent, small);
            PinnedPrimitives.Add(weights, SolveAndRefine(small, step), weights);
            PinnedPrimitives.ScaleB(removed, Scaled.SplitExponent, small);
        }

        return (new Estimates(RestoreCoefficients(weights, rest, origin, exponent), weights, rest, origin, exponent), fitted,
            small, mean);
    }

    private double[] RestoreCoefficients(double[] weights, double[]? rest, double origin, int exponent) =>
        RestoreCoefficients(weights, rest, origin, exponent, _intercept, _origins, _exponents);

    // Returns the coefficients in the units of the predictors and the response, whose origins and scales the solver changed.
    internal static double[] RestoreCoefficients(double[] weights, double[]? rest, double origin, int exponent,
        bool hasIntercept, double[] origins, int[] exponents)
    {
        var coefficients = new double[weights.Length];
        for (var j = hasIntercept ? 1 : 0; j < coefficients.Length; j++)
        {
            var estimate = new Scaled(weights[j], exponent).AddSmall(rest?[j] ?? 0);
            coefficients[j] = DenseMatrix.CheckResult(estimate.Restore(-exponents[j]));
        }

        if (hasIntercept)
        {
            var intercept = new Scaled(Difference(origin, origins, weights, weights[0]), exponent);
            if (rest is not null)
            {
                intercept = intercept.AddSmall(Difference(0, origins, rest, rest[0]));
            }

            coefficients[0] = DenseMatrix.CheckResult(intercept.Restore());
        }

        return coefficients;
    }

    private Solution SolveCore<T>(ReadOnlySpan<T> response, bool regression, ReadOnlySpan<double> removed = default)
        where T : struct, INumberBase<T>
    {
        var (estimates, scaled, small, mean) = SolveCoefficients(response, removed);
        var solution = EvaluateRows(estimates, scaled, small, mean, regression);
        var isComplete = !removed.IsEmpty && (estimates.ResponseOrigin != 0 || (small is not null && estimates.SmallWeights is null));
        return solution with { IsComplete = isComplete };
    }

    // Overwrites the scaled response with the fitted values. A small part of the response can have no weights of its own.
    private Solution EvaluateRows(in Estimates estimates, double[] fitted, double[]? small, double mean, bool regression)
    {
        var (_, weights, rest, origin, exponent) = estimates;
        double smallMean = 0;
        if (_intercept && small is not null)
        {
            mean = Reduction.Mean<double, double>(fitted);
            smallMean = Reduction.Mean<double, double>(small);
        }

        if (small is not null)
        {
            rest ??= new double[ColumnCount];
        }

        var residuals = new double[RowCount];
        Scaled[]? exceptional = null;
        // The vector kernel evaluates the main solution for the leading rows before any is overwritten.
        var evaluated = ArrayPool<double>.Shared.Rent(checked(2 * RowCount));
        try
        {
            var mainFitted = evaluated.AsSpan(0, RowCount);
            var models = evaluated.AsSpan(RowCount, RowCount);
            var done = LeastSquaresLanes.Evaluate(_design, ColumnCount, weights, fitted, origin, mean, mainFitted,
                residuals, models);
            ScaledNorm residualNorm = default, totalNorm = default, modelNorm = default;
            var start = 0;
            for (var i = 0; i < RowCount; i++)
            {
                var row = _design.AsSpan(i * ColumnCount, ColumnCount);
                var main = i < done
                    ? (Fitted: mainFitted[i], Residual: residuals[i], Model: models[i], Total: fitted[i] - mean)
                    : Evaluate(row, weights, fitted[i], origin, mean);
                var extra = small is null ? default : Evaluate(row, rest, small[i], 0, smallMean);
                var value = new Scaled(main.Fitted, exponent).AddSmall(extra.Fitted);
                var residual = new Scaled(main.Residual, exponent).AddSmall(extra.Residual);
                var model = new Scaled(main.Model, exponent).AddSmall(extra.Model);
                var entries = NextUnscaled(ref start, i);
                if (!entries.IsEmpty && (small is not null || !OutweighsUnscaled(main.Fitted) ||
                    !OutweighsUnscaled(main.Residual) || !OutweighsUnscaled(main.Model)))
                {
                    (value, residual, model) = EvaluateUnscaled(i, entries, weights, rest, exponent, fitted[i], small?[i] ?? 0,
                        origin, mean, smallMean);
                }

                if (regression)
                {
                    totalNorm.Add(new Scaled(main.Total, exponent).AddSmall(extra.Total));
                    modelNorm.Add(model);
                }

                residualNorm.Add(residual);
                residuals[i] = residual.Restore();
                KeepResidual(residuals, i, residual, ref exceptional);
                // The fitted value is a negated sum. Adding zero turns -0 into 0.
                fitted[i] = value.Restore() + 0.0;
            }

            return new Solution(estimates, fitted, residuals,
                residualNorm.Length, modelNorm.Length, totalNorm.Length, exceptional);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(evaluated);
        }
    }

    // A comparison of fits needs the individual residuals at the precision used by the norm.
    private static void KeepResidual(double[] rounded, int index, Scaled residual, ref Scaled[]? exceptional)
    {
        if (!double.IsNormal(rounded[index]) && residual.Value != 0)
        {
            exceptional ??= new Scaled[rounded.Length];
            exceptional[index] = residual;
        }
    }

    private static (double Fitted, double Residual, double Model, double Total) Evaluate(
        ReadOnlySpan<double> row, ReadOnlySpan<double> weights, double response, double origin, double mean)
    {
        var sum = Accumulate(0, row, weights, 0);
        var residual = sum;
        residual.Add(response);
        var model = sum;
        model.Add(mean);
        sum.Add(-origin);
        return (-sum.GetSum(), residual.GetSum(), -model.GetSum(), response - mean);
    }

    private double[] SolveAndRefine(ReadOnlySpan<double> response, Span<double> correction)
    {
        var weights = _qr.Solve(response);
        // A large residual is nearly orthogonal to the columns. Projecting it through
        // rounded reflectors can swamp the correction. Accumulate Aᵀ(b - A x) using
        // both parts of each compensated residual and the original scaled columns.
        // Each column's compensated sum is padded to whole vectors, beside one row.
        var permutation = _qr.ColumnPermutation;
        var count = LeastSquaresLanes.Count;
        var width = (ColumnCount + count - 1) / count * count;
        var buffer = ArrayPool<double>.Shared.Rent(3 * width);
        try
        {
            var gradient = buffer.AsSpan(0, 3 * width);
            gradient.Clear();
            var sums = gradient[..width];
            var corrections = gradient.Slice(width, width);
            var entries = gradient[(2 * width)..];
            var done = LeastSquaresLanes.AddGradients(_design, ColumnCount, response, weights, sums, corrections,
                entries);
            for (var i = done; i < RowCount; i++)
            {
                var row = _design.AsSpan(i * ColumnCount, ColumnCount);
                var residual = Accumulate(response[i], row, weights, 0);
                var high = residual.GetSum();
                residual.Add(-high);
                LeastSquaresLanes.AddGradient(row, high, residual.GetSum(), sums, corrections, entries);
            }

            // A P = Q R. Apply R⁻ᵀ then R⁻¹ in pivot order without forming Aᵀ A. See Golub and
            // Wilkinson (1966), equation 54, https://doi.org/10.1007/BF02166032.
            for (var j = 0; j < ColumnCount; j++)
            {
                correction[j] = sums[permutation[j]] + corrections[permutation[j]];
            }
        }
        finally
        {
            ArrayPool<double>.Shared.Return(buffer);
        }

        _qr.SolveR(correction, transpose: true);
        _qr.SolveR(correction);
        for (var j = 0; j < ColumnCount; j++)
        {
            weights[permutation[j]] += correction[j];
        }

        return weights;
    }

    internal static double Difference(double value, ReadOnlySpan<double> row,
        ReadOnlySpan<double> weights, double offset = 0)
        => Accumulate(value, row, weights, offset).GetSum();

    // Keep both the summation error and the rounding error of each product.
    private static FloatingPointSummation<double> Accumulate(double value, ReadOnlySpan<double> row,
        ReadOnlySpan<double> weights, double offset)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        sum.Add(value);
        sum.Add(offset);
        Subtract(ref sum, row, weights);
        return sum;
    }

    private static void Subtract(ref FloatingPointSummation<double> sum, ReadOnlySpan<double> row, ReadOnlySpan<double> weights)
    {
        for (var j = 0; j < row.Length; j++)
        {
            var product = row[j] * weights[j];
            sum.Add(-product);
            sum.Add(Math.FusedMultiplyAdd(-row[j], weights[j], product));
        }
    }
}
