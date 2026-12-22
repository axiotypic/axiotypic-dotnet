// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    private readonly double[] _design;
    private readonly QrFactorization _qr;
    private readonly bool _intercept;
    private readonly double[] _origins;
    private readonly int[] _exponents;

    private LeastSquares(double[] design, int rows, int[] exponents, double[] origins, bool intercept)
    {
        _design = design;
        _exponents = exponents;
        _origins = origins;
        _intercept = intercept;
        _qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(design, [rows, exponents.Length]),
            pivotColumns: true);
        _qr.EnsureSolvable();
    }

    /// <summary>Number of observations in the design.</summary>
    public int RowCount => _qr.RowCount;

    /// <summary>Number of coefficients in the design.</summary>
    public int ColumnCount => _qr.ColumnCount;

    /// <summary>Copies and factors a nonempty, finite design in double precision.</summary>
    /// <exception cref="InvalidOperationException">The design is wide or numerically rank deficient.</exception>
    public static LeastSquares Create<T>(in ReadOnlyTensorSpan<T> design) where T : struct, INumberBase<T>
        => Create(design, includeIntercept: false);

    internal static LeastSquares Create<T>(in ReadOnlyTensorSpan<T> design, bool includeIntercept,
        [CallerArgumentExpression(nameof(design))] string? name = null)
        where T : struct, INumberBase<T>
    {
        var (n, count) = TensorViews.Dimensions(design, name);
        if (n == 0 || count == 0)
        {
            throw new NumericsArgumentException("Expected a nonempty design.", name);
        }

        var first = includeIntercept ? 1 : 0;
        var p = checked(count + first);
        if (p > n)
        {
            throw new InvalidOperationException("The design has more coefficients than observations.");
        }

        // A power of two per column makes the QR rank check insensitive to changes
        // of units. An origin shift is legal only when we also fit a constant.
        var matrix = new double[checked(n * p)];
        var exponents = new int[p];
        var origins = new double[p];
        var column = new double[n];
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

            for (var i = 0; i < n; i++)
            {
                column[i] = DenseMatrix.Read(design[i, j - first], name);
            }

            var scale = new SampleCentre<double, double>(column, aboutZero: !includeIntercept);
            exponents[j] = scale.Exponent;
            origins[j] = Math.ScaleB(scale.Origin, -scale.Exponent);
            for (var i = 0; i < n; i++)
            {
                matrix[i * p + j] = scale.GetValue(column[i]);
            }
        }

        return new LeastSquares(matrix, n, exponents, origins, includeIntercept);
    }

    /// <summary>Minimises the Euclidean norm of response minus design times coefficients.</summary>
    public static LeastSquaresResult Solve<TX, TY>(in ReadOnlyTensorSpan<TX> design, ReadOnlySpan<TY> response)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
        => Create(design).Solve(response);

    /// <summary>Solves with a rank-one response, including a strided view.</summary>
    public static LeastSquaresResult Solve<TX, TY>(in ReadOnlyTensorSpan<TX> design,
        in ReadOnlyTensorSpan<TY> response)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
        => Create(design).Solve(response);

    /// <summary>
    /// Computes a minimum-norm solution by SVD, including for wide or rank-deficient designs.
    /// The rank cutoff follows <see cref="SvdFactorization.GetRank"/>.
    /// </summary>
    public static LeastSquaresResult SolveMinimumNorm<TX, TY>(in ReadOnlyTensorSpan<TX> design,
        ReadOnlySpan<TY> response, double? relativeTolerance = null)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
    {
        SvdFactorization.ValidateTolerance(relativeTolerance);
        var (m, n) = DenseMatrix.Shape(design);
        if (response.Length != m)
        {
            throw new NumericsArgumentException("Expected one response per row.", nameof(response));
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
        var row = new double[n];
        var norm = new Norm();
        for (var i = 0; i < m; i++)
        {
            for (var j = 0; j < n; j++)
            {
                row[j] = DenseMatrix.Read(design[i, j], nameof(design));
            }

            residuals[i] = SpectralProduct.Difference(fitted[i], row, coefficients);
            fitted[i] = -SpectralProduct.Difference(0, row, coefficients);
            // Keep the norm scaled so successive subnormal terms can accumulate.
            norm.Add(new Scaled(residuals[i], 0).Normalize());
        }

        return new LeastSquaresResult(coefficients, fitted, residuals, rank, norm.Length);
    }

    /// <summary>Computes a minimum-norm solution with a rank-one response, including a strided view.</summary>
    public static LeastSquaresResult SolveMinimumNorm<TX, TY>(in ReadOnlyTensorSpan<TX> design,
        in ReadOnlyTensorSpan<TY> response, double? relativeTolerance = null)
        where TX : struct, INumberBase<TX> where TY : struct, INumberBase<TY>
    {
        using var sample = new TensorSample<TY>(response);
        return SolveMinimumNorm(design, sample.Values, relativeTolerance);
    }

    /// <summary>Solves for another finite response using the stored factors.</summary>
    public LeastSquaresResult Solve<T>(ReadOnlySpan<T> response) where T : struct, INumberBase<T>
        => new(SolveCore(response, regression: false));

    /// <summary>Solves for another rank-one response using the stored factors.</summary>
    public LeastSquaresResult Solve<T>(in ReadOnlyTensorSpan<T> response) where T : struct, INumberBase<T>
    {
        using var sample = new TensorSample<T>(response);
        return Solve(sample.Values);
    }

    internal MultipleLinearRegressionResult Fit<T>(ReadOnlySpan<T> response) where T : struct, INumberBase<T>
    {
        var solution = SolveCore(response, regression: true);
        return new MultipleLinearRegressionResult(solution, _intercept, _origins, _exponents, _qr);
    }

    internal readonly record struct Solution(double[] Coefficients, double[] Fitted, double[] Residuals,
        double[] ScaledCoefficients, double[]? SmallCoefficients, double ResponseOrigin, int ResponseExponent,
        Scaled ResidualNorm, Scaled ModelNorm, Scaled TotalNorm);

    // A value times a power of two. Restore units only after all factors are accounted
    // for, since an intermediate coefficient, norm or quotient may not fit in a double.
    internal readonly record struct Scaled(double Value, int Exponent)
    {
        public double Restore(int adjustment = 0) => Math.ScaleB(Value, Exponent + adjustment);

        public Scaled Normalize()
        {
            if (Value == 0)
            {
                return default;
            }

            var shift = Math.ILogB(Value);
            return new Scaled(Math.ScaleB(Value, -shift), Exponent + shift);
        }

        public double Ratio(Scaled divisor)
        {
            var a = Normalize();
            var b = divisor.Normalize();
            return Math.ScaleB(a.Value / b.Value, a.Exponent - b.Exponent);
        }

        public Scaled AddSmall(double small)
        {
            if (small == 0)
            {
                return this;
            }

            var other = new Scaled(small, -SplitExponent);
            if (Value == 0)
            {
                return other;
            }

            // Align the two parts only after any cancellation within each part.
            var exponent = Math.Max(Exponent + Math.ILogB(Value), other.Exponent + Math.ILogB(small));
            return new Scaled(Restore(-exponent) + other.Restore(-exponent), exponent);
        }
    }

    internal struct Norm
    {
        public Scaled Length { get; private set; }

        public void Add(Scaled term)
        {
            if (term.Value == 0)
            {
                return;
            }

            if (Length.Value == 0)
            {
                Length = new Scaled(Math.Abs(term.Value), term.Exponent);
                return;
            }

            if (Length.Exponent == term.Exponent)
            {
                Length = new Scaled(double.Hypot(Length.Value, term.Value), term.Exponent);
                return;
            }

            var exponent = Math.Max(Length.Exponent + Math.ILogB(Length.Value), term.Exponent + Math.ILogB(term.Value));
            Length = new Scaled(double.Hypot(Length.Restore(-exponent), term.Restore(-exponent)), exponent);
        }
    }

    // Splitting at magnitude one and shifting by half the normal exponent range
    // leaves headroom for both QR projections and the subsequent triangular solves.
    private const int SplitExponent = 512;

    private Solution SolveCore<T>(ReadOnlySpan<T> response, bool regression) where T : struct, INumberBase<T>
    {
        if (response.Length != RowCount)
        {
            throw new NumericsArgumentException("Expected one response per row.", nameof(response));
        }

        var fitted = new double[RowCount];
        var smallest = double.PositiveInfinity;
        for (var i = 0; i < RowCount; i++)
        {
            fitted[i] = DenseMatrix.Read(response[i], nameof(response));
            if (fitted[i] != 0)
            {
                smallest = Math.Min(smallest, Math.Abs(fitted[i]));
            }
        }

        var scale = new SampleCentre<double, double>(fitted, aboutZero: !_intercept);
        // If one scale could erase an observation, use linearity in the response.
        // Keep the two solutions separate through prediction and residual evaluation.
        var split = scale.Origin == 0 && scale.Exponent - Math.ILogB(smallest) > 900;
        var exponent = split ? SplitExponent : scale.Exponent;
        var origin = Math.ScaleB(scale.Origin, -exponent);
        var small = split ? new double[RowCount] : null;
        for (var i = 0; i < fitted.Length; i++)
        {
            if (small is not null && Math.Abs(fitted[i]) < 1)
            {
                small[i] = Math.ScaleB(fitted[i], SplitExponent);
                fitted[i] = 0;
            }
            else
            {
                fitted[i] = Math.ScaleB(fitted[i] - scale.Origin, -exponent);
            }
        }

        var residuals = new double[RowCount];
        var coefficients = new double[ColumnCount];
        var weights = SolveAndRefine(fitted, coefficients);
        var rest = small is null ? null : SolveAndRefine(small, coefficients);
        for (var j = _intercept ? 1 : 0; j < ColumnCount; j++)
        {
            var estimate = new Scaled(weights[j], exponent).AddSmall(rest?[j] ?? 0);
            coefficients[j] = DenseMatrix.CheckResult(estimate.Restore(-_exponents[j]));
        }

        var mean = scale.MeanOffset;
        double smallMean = 0;
        if (_intercept)
        {
            var intercept = new Scaled(Difference(origin, _origins, weights, weights[0]), exponent);
            if (rest is not null)
            {
                intercept = intercept.AddSmall(Difference(0, _origins, rest, rest[0]));
                mean = SpanPrimitives.Mean<double, double>(fitted);
                smallMean = SpanPrimitives.Mean<double, double>(small);
            }

            coefficients[0] = DenseMatrix.CheckResult(intercept.Restore());
        }

        Norm residualNorm = default, totalNorm = default, modelNorm = default;
        for (var i = 0; i < RowCount; i++)
        {
            var row = _design.AsSpan(i * ColumnCount, ColumnCount);
            var main = Evaluate(row, weights, fitted[i], origin, mean);
            var extra = small is null ? default : Evaluate(row, rest, small[i], 0, smallMean);
            if (regression)
            {
                totalNorm.Add(new Scaled(main.Total, exponent).AddSmall(extra.Total));
                modelNorm.Add(new Scaled(main.Model, exponent).AddSmall(extra.Model));
            }

            var residual = new Scaled(main.Residual, exponent).AddSmall(extra.Residual);
            residualNorm.Add(residual);
            residuals[i] = residual.Restore();
            fitted[i] = new Scaled(main.Fitted, exponent).AddSmall(extra.Fitted).Restore();
        }

        return new Solution(coefficients, fitted, residuals, weights, rest, origin, exponent,
            residualNorm.Length, modelNorm.Length, totalNorm.Length);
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
        var gradient = new FloatingPointSummation<double>[ColumnCount];
        for (var j = 0; j < ColumnCount; j++)
        {
            gradient[j] = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        }

        for (var i = 0; i < RowCount; i++)
        {
            var row = _design.AsSpan(i * ColumnCount, ColumnCount);
            var residual = Accumulate(response[i], row, weights, 0);
            var high = residual.GetSum();
            residual.Add(-high);
            var low = residual.GetSum();
            for (var j = 0; j < ColumnCount; j++)
            {
                var product = row[j] * high;
                gradient[j].Add(product);
                gradient[j].Add(Math.FusedMultiplyAdd(row[j], high, -product));
                gradient[j].Add(row[j] * low);
            }
        }

        // A P = Q R. Apply R⁻ᵀ then R⁻¹ in pivot order without forming Aᵀ A.
        var permutation = _qr.ColumnPermutation;
        for (var j = 0; j < ColumnCount; j++)
        {
            correction[j] = gradient[permutation[j]].GetSum();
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
        for (var j = 0; j < row.Length; j++)
        {
            var product = row[j] * weights[j];
            sum.Add(-product);
            sum.Add(Math.FusedMultiplyAdd(-row[j], weights[j], product));
        }

        return sum;
    }
}
