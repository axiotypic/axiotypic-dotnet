// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>Full-column-rank least squares using pivoted QR and minimum-norm least squares using SVD.</summary>
/// <remarks>
/// Supply the design exactly as it should be fitted, including any constant column.
/// Use <see cref="MultipleLinearRegression"/> for automatic intercepts and inference.
/// A factored design owns its storage and can be reused with different responses.
/// </remarks>
public sealed class LeastSquares
{
    private const string ResponseLength = "Expected one response per row.";

    private readonly double[] _design;
    private readonly QrFactorization _qr;
    private readonly int _observations;
    private readonly bool _intercept;
    private readonly double[] _origins;
    private readonly int[] _exponents;

    private LeastSquares(double[] design, int observations, int[] exponents, double[] origins, bool intercept)
    {
        _design = design;
        _observations = observations;
        _exponents = exponents;
        _origins = origins;
        _intercept = intercept;
        var rows = design.Length / exponents.Length;
        _qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(design, [rows, exponents.Length]),
            pivotColumns: true);
        _qr.EnsureSolvable();
    }

    // The two triangular solves in refinement can each lose half the significand.
    internal bool NeedsRidgeRefinement() => _qr.EstimateRCondition() >= (1 << 26);

    /// <summary>Number of observations in the design.</summary>
    public int RowCount => _qr.RowCount;

    /// <summary>Number of coefficients in the design.</summary>
    public int ColumnCount => _qr.ColumnCount;

    /// <summary>Copies and factors a nonempty, finite design in double precision.</summary>
    /// <exception cref="NumericsArgumentException">The design does not have two dimensions, is empty, or has a value that
    /// is not finite.</exception>
    /// <exception cref="InvalidOperationException">The design is wide or numerically rank deficient.</exception>
    public static LeastSquares Create<T>(in ReadOnlyTensorSpan<T> design) where T : struct, INumberBase<T>
        => CreateCore(design, includeIntercept: false, [], nameof(design));

    // Only an unpenalized intercept permits an origin shift. The penalty rows
    // have zero response and one diagonal entry per penalized column.
    internal static LeastSquares CreateRidge(in ReadOnlyTensorSpan<double> design,
        bool includeIntercept, ReadOnlySpan<double> penaltyRoots)
        => CreateCore(design, includeIntercept, penaltyRoots, nameof(design));

    // Compare the lengths first, so that a response of the wrong length does not wait for a factorization.
    internal static LeastSquares CreateFor<TX, TY>(in ReadOnlyTensorSpan<TX> design, ReadOnlySpan<TY> response,
        bool includeIntercept, [CallerArgumentExpression(nameof(design))] string? name = null)
        where TX : struct, INumberBase<TX>
    {
        if (TensorViews.Dimensions(design, name).Rows != response.Length)
        {
            throw new NumericsArgumentException(ResponseLength, nameof(response));
        }

        return CreateCore(design, includeIntercept, [], name);
    }

    private static LeastSquares CreateCore<T>(in ReadOnlyTensorSpan<T> design, bool includeIntercept,
        ReadOnlySpan<double> penaltyRoots, string? name)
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
                matrix[(n + j - first) * p + j] = Math.ScaleB(penaltyRoot, -exponent);
            }

            exponents[j] = exponent;
            origins[j] = Math.ScaleB(scale.Origin, -exponent);
            for (var i = 0; i < n; i++)
            {
                matrix[i * p + j] = Math.ScaleB(column[i] - scale.Origin, -exponent);
            }
        }

        return new LeastSquares(matrix, n, exponents, origins, includeIntercept);
    }

    /// <summary>Minimizes the Euclidean norm of response minus design times coefficients.</summary>
    /// <remarks>A fitted value or residual outside the range of a double is infinite.</remarks>
    /// <exception cref="NumericsArgumentException">The design does not have two dimensions, is empty, or has a value that
    /// is not finite, or the response has the wrong length or a value that is not finite.</exception>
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
        using var sample = new TensorSample<TY>(response);
        return Solve(design, sample.Values);
    }

    /// <summary>
    /// Computes a minimum-norm solution by SVD, including for wide or rank-deficient designs.
    /// The rank cutoff follows <see cref="SvdFactorization.GetRank"/>.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The design does not have two dimensions, is empty, or has a value that
    /// is not finite, or the response has the wrong length or a value that is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is negative or not finite.</exception>
    /// <exception cref="OverflowException">A coefficient, fitted value or residual is outside the range of a
    /// double.</exception>
    public static LeastSquaresResult SolveMinimumNorm<TX, TY>(in ReadOnlyTensorSpan<TX> design,
        ReadOnlySpan<TY> response, double? relativeTolerance = null)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
    {
        SvdFactorization.ValidateTolerance(relativeTolerance);
        var (m, n) = DenseMatrix.Shape(design);
        if (response.Length != m)
        {
            throw new NumericsArgumentException(ResponseLength, nameof(response));
        }

        var fitted = new double[m];
        for (var i = 0; i < m; i++)
        {
            fitted[i] = DenseMatrix.Read(response[i], nameof(response));
        }

        var svd = SvdFactorization.Create(design, nameof(design));
        var rank = svd.GetRank(relativeTolerance);
        var coefficients = new double[n];
        svd.SolveWithRank(fitted, coefficients, rank);
        var residuals = new double[m];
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

            residuals[i] = SpectralProduct.Difference(fitted[i], row, coefficients);
            // Subtract from zero, because a negated zero would be -0.
            fitted[i] = 0.0 - SpectralProduct.Difference(0, row, coefficients);
            // Keep the norm scaled so successive subnormal terms can accumulate.
            norm.Add(new Scaled(residuals[i], 0).Normalize());
        }

        return new LeastSquaresResult(coefficients, fitted, residuals, rank, norm.Length);
    }

    /// <summary>Computes a minimum-norm solution with a rank-one response, including a strided view.</summary>
    /// <inheritdoc cref="SolveMinimumNorm{TX, TY}(in ReadOnlyTensorSpan{TX}, ReadOnlySpan{TY}, double?)"/>
    public static LeastSquaresResult SolveMinimumNorm<TX, TY>(in ReadOnlyTensorSpan<TX> design,
        in ReadOnlyTensorSpan<TY> response, double? relativeTolerance = null)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
    {
        using var sample = new TensorSample<TY>(response);
        return SolveMinimumNorm(design, sample.Values, relativeTolerance);
    }

    /// <summary>Solves for another finite response using the stored factors.</summary>
    /// <remarks>A fitted value or residual outside the range of a double is infinite.</remarks>
    /// <exception cref="NumericsArgumentException">The response has the wrong length or a value that is not
    /// finite.</exception>
    /// <exception cref="OverflowException">A coefficient is outside the range of a double.</exception>
    public LeastSquaresResult Solve<T>(ReadOnlySpan<T> response) where T : struct, INumberBase<T>
        => new(SolveCore(response, regression: false));

    /// <summary>Solves for another rank-one response using the stored factors.</summary>
    /// <inheritdoc cref="Solve{T}(ReadOnlySpan{T})"/>
    public LeastSquaresResult Solve<T>(in ReadOnlyTensorSpan<T> response) where T : struct, INumberBase<T>
    {
        using var sample = new TensorSample<T>(response);
        return Solve(sample.Values);
    }

    // The caller can have rounded each response, and then supplies what the rounding removed. A correction always uses that.
    // Without a correction, the solver uses it if it could matter, or as the last argument says.
    internal MultipleLinearRegressionResult Fit<T>(ReadOnlySpan<T> response, bool correct = true,
        ReadOnlySpan<double> removed = default, bool? restore = null) where T : struct, INumberBase<T>
    {
        var solution = SolveCore(response, regression: true);
        var lengths = MeasureColumns();
        var degreesOfFreedom = RowCount - ColumnCount;
        var restored = false;
        var lost = 0.0;

        // Without an origin, the terms are as large as the response, so the movement also covers its rounding. The distances
        // from an origin can be far smaller. They then have room for the digits that the response lost.
        if (degreesOfFreedom > 0 && solution.Estimates.ResponseOrigin != 0 && removed.ContainsAnyExcept(0))
        {
            var length = RegressionRounding.GetLength(removed);
            bool matters;
            if (solution.ResidualNorm.Value != 0)
            {
                lost = length.Ratio(solution.ResidualNorm) * Math.Sqrt(degreesOfFreedom);
                matters = lost > RegressionRounding.Largest;
            }
            else
            {
                // Either the rounding hides the residuals, or the fit is perfect and the digits are only the rounding of
                // decimal numbers. The size of the terms tells the two apart. Without terms, every response is the same.
                var terms = RegressionRounding.GetTerms(solution.Estimates, lengths);
                matters = terms.Value != 0 && length.Ratio(terms) > RegressionRounding.PerfectFit;
            }

            restored = !NeedsCorrection(solution) && (restore ?? (matters && !HasLargeTerms(solution)));
            if (restored)
            {
                solution = SolveCore(response, regression: true, removed);
                lost = 0;
            }
        }

        if (NeedsCorrection(solution) && FindCorrection(response, removed, solution.Estimates) is { } correction)
        {
            var corrected = EvaluateRows(correction.Estimates, correction.Response, correction.Removed, 0, regression: true);
            // The residuals can still lose digits if they are about 1e24 times smaller than the terms.
            if (RegressionRounding.KeepsResiduals(GetMovement(corrected), ColumnCount))
            {
                solution = corrected;
                lost = 0;
            }
        }

        return new MultipleLinearRegressionResult(solution, _intercept, _origins, _exponents, _qr, lengths)
        {
            LostResponse = lost,
            RestoresResponse = restored,
        };

        bool NeedsCorrection(in Solution fit) => correct && fit.Estimates.SmallWeights is null && HasLargeTerms(fit);

        bool HasLargeTerms(in Solution fit) => degreesOfFreedom > 0 && fit.ResidualNorm.Value != 0 &&
            !(GetMovement(fit) <= RegressionRounding.Largest);

        double GetMovement(in Solution fit) => RegressionRounding.GetMovement(fit.Estimates with { SmallWeights = null }, lengths,
            fit.ResidualNorm, degreesOfFreedom);
    }

    private Scaled[] MeasureColumns()
    {
        var squares = new double[ColumnCount];
        for (var i = 0; i < RowCount; i++)
        {
            var row = _design.AsSpan(i * ColumnCount, ColumnCount);
            TensorPrimitives.MultiplyAdd(row, row, squares, squares);
        }

        return Array.ConvertAll(squares, square => new Scaled(Math.Sqrt(square), 0));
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
            var length = TensorPrimitives.Norm<double>(step);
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

        void SetScale(double[] values) => TensorPrimitives.ScaleB(values, exponent + Scaled.SplitExponent, values);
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

    internal MultipleLinearRegressionPredictor FitPredictor<T>(ReadOnlySpan<T> response)
        where T : struct, INumberBase<T>
        => new(SolveCoefficients(response).Estimates, _intercept, _origins, _exponents);

    // Keep the coefficient-sized state separate from all observation-sized workspaces.
    internal readonly record struct Estimates(double[] Coefficients, double[] Weights, double[]? SmallWeights,
        double ResponseOrigin, int ResponseExponent);

    internal readonly record struct Solution(Estimates Estimates, double[] Fitted, double[] Residuals,
        Scaled ResidualNorm, Scaled ModelNorm, Scaled TotalNorm);

    private (Estimates Estimates, double[] Response, double[]? SmallResponse, double Mean) SolveCoefficients<T>(
        ReadOnlySpan<T> response, ReadOnlySpan<double> removed = default) where T : struct, INumberBase<T>
    {
        if (response.Length != _observations)
        {
            throw new NumericsArgumentException(ResponseLength, nameof(response));
        }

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
        var split = scale.Origin == 0 && scale.Exponent - Math.ILogB(smallest) > 900;
        // If only the removed parts differ, they are at most 2⁻⁵³ of the origin.
        var exponent = split ? Scaled.SplitExponent
            : scale.IsConstant && !removed.IsEmpty ? Math.ILogB(scale.Origin) - 53 : scale.Exponent;
        var origin = Math.ScaleB(scale.Origin, -exponent);
        var small = split ? new double[RowCount] : null;
        for (var i = 0; i < _observations; i++)
        {
            if (small is not null && Math.Abs(fitted[i]) < 1)
            {
                small[i] = Math.ScaleB(fitted[i], Scaled.SplitExponent);
                fitted[i] = 0;
            }
            else
            {
                // The first subtraction is exact, because the values are within a factor of two of the origin.
                var distance = fitted[i] - scale.Origin;
                fitted[i] = Math.ScaleB(removed.IsEmpty ? distance : distance + removed[i], -exponent);
            }
        }

        var step = new double[ColumnCount];
        var weights = SolveAndRefine(fitted, step);
        var rest = small is null ? null : SolveAndRefine(small, step);
        return (new Estimates(RestoreCoefficients(weights, rest, origin, exponent), weights, rest, origin, exponent), fitted,
            small, removed.IsEmpty ? scale.MeanOffset : SpanPrimitives.Mean<double, double>(fitted));
    }

    private double[] RestoreCoefficients(double[] weights, double[]? rest, double origin, int exponent)
    {
        var coefficients = new double[ColumnCount];
        for (var j = _intercept ? 1 : 0; j < ColumnCount; j++)
        {
            var estimate = new Scaled(weights[j], exponent).AddSmall(rest?[j] ?? 0);
            coefficients[j] = DenseMatrix.CheckResult(estimate.Restore(-_exponents[j]));
        }

        if (_intercept)
        {
            var intercept = new Scaled(Difference(origin, _origins, weights, weights[0]), exponent);
            if (rest is not null)
            {
                intercept = intercept.AddSmall(Difference(0, _origins, rest, rest[0]));
            }

            coefficients[0] = DenseMatrix.CheckResult(intercept.Restore());
        }

        return coefficients;
    }

    private Solution SolveCore<T>(ReadOnlySpan<T> response, bool regression, ReadOnlySpan<double> removed = default)
        where T : struct, INumberBase<T>
    {
        var (estimates, scaled, small, mean) = SolveCoefficients(response, removed);
        return EvaluateRows(estimates, scaled, small, mean, regression);
    }

    // Overwrites the scaled response with the fitted values.
    private Solution EvaluateRows(in Estimates estimates, double[] fitted, double[]? small, double mean, bool regression)
    {
        var (_, weights, rest, origin, exponent) = estimates;
        double smallMean = 0;
        if (_intercept && small is not null)
        {
            mean = SpanPrimitives.Mean<double, double>(fitted);
            smallMean = SpanPrimitives.Mean<double, double>(small);
        }

        var residuals = new double[RowCount];
        // The vector kernel evaluates the main solution for the leading rows before any is overwritten.
        var evaluated = ArrayPool<double>.Shared.Rent(checked(2 * RowCount));
        try
        {
            var mainFitted = evaluated.AsSpan(0, RowCount);
            var models = evaluated.AsSpan(RowCount, RowCount);
            var done = LeastSquaresLanes.Evaluate(_design, ColumnCount, weights, fitted, origin, mean, mainFitted,
                residuals, models);
            ScaledNorm residualNorm = default, totalNorm = default, modelNorm = default;
            for (var i = 0; i < RowCount; i++)
            {
                var row = _design.AsSpan(i * ColumnCount, ColumnCount);
                var main = i < done
                    ? (Fitted: mainFitted[i], Residual: residuals[i], Model: models[i], Total: fitted[i] - mean)
                    : Evaluate(row, weights, fitted[i], origin, mean);
                var extra = small is null ? default : Evaluate(row, rest, small[i], 0, smallMean);
                if (regression)
                {
                    totalNorm.Add(new Scaled(main.Total, exponent).AddSmall(extra.Total));
                    modelNorm.Add(new Scaled(main.Model, exponent).AddSmall(extra.Model));
                }

                var residual = new Scaled(main.Residual, exponent).AddSmall(extra.Residual);
                residualNorm.Add(residual);
                residuals[i] = residual.Restore();
                // The fitted value is a negated sum. Adding zero turns -0 into 0.
                fitted[i] = new Scaled(main.Fitted, exponent).AddSmall(extra.Fitted).Restore() + 0.0;
            }

            return new Solution(estimates, fitted, residuals,
                residualNorm.Length, modelNorm.Length, totalNorm.Length);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(evaluated);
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

            // A P = Q R. Apply R⁻ᵀ then R⁻¹ in pivot order without forming Aᵀ A.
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
