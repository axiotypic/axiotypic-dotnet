// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modelling;

namespace Axiotypic.Numerics.Regression;

/// <summary>Results shared by Gaussian, binomial and Poisson fits.</summary>
public abstract class RegressionFit
{
    private protected RegressionFit(RegressionSpec spec, FitStatus status, int iterations)
        => (Specification, Status, Iterations) = (spec, status, iterations);

    private protected InvalidOperationException Unavailable() => new($"Estimates are unavailable because the fit returned {Status}.");

    /// <summary>Gets the specification supplied to Fit, including any missing coordinates.</summary>
    public RegressionSpec Specification { get; }
    /// <summary>Gets the encoding learned on the training observations.</summary>
    public DesignSchema Schema => Specification.Design.Schema;
    /// <summary>Gets the fit outcome.</summary>
    public FitStatus Status { get; }
    /// <summary>Gets the original number of observations.</summary>
    public int ObservationCount => Specification.Design.RowCount;
    /// <summary>Gets the number of reweighting iterations, zero for direct solvers.</summary>
    public int Iterations { get; }
    /// <summary>Gets the estimated coefficients in schema order.</summary>
    public abstract CoefficientVector Coefficients { get; }
    /// <summary>Gets the number of identifiable columns for a successful fit.</summary>
    public abstract int Rank { get; }
    /// <summary>Gets the number of observations less the fitted rank.</summary>
    public int DegreesOfFreedom => ObservationCount - Rank;
    /// <summary>Gets the estimated coefficient covariance in schema order.</summary>
    public abstract ReadOnlyTensorSpan<double> Covariance { get; }
    /// <summary>Gets the fitted means, probabilities per trial for binomial data.</summary>
    public abstract ReadOnlySpan<double> FittedValues { get; }
    /// <summary>Gets the observed means less their fitted values.</summary>
    public abstract ReadOnlySpan<double> Residuals { get; }
    /// <summary>Gets the residual deviance on the unit dispersion scale.</summary>
    public abstract double Deviance { get; }
    /// <summary>Gets the maximized log likelihood including normalizing constants.</summary>
    public abstract double LogLikelihood { get; }
    /// <summary>Predicts means using the training schema and fresh offsets if required.</summary>
    public abstract double[] PredictMean(DesignMatrix rows, Offset? offset = null);

    internal abstract double EstimateRow(ReadOnlySpan<double> weights, Span<double> factor);
    private protected abstract void RequireInference();

    /// <summary>Estimates linear functions with their full covariance, excluding fixed offsets.</summary>
    public ContrastEstimate Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        ValidateContrast(contrast);
        return new ContrastEstimate(contrast, this);
    }

    private void ValidateContrast(Contrast contrast)
    {
        RequireInference();
        if (contrast.Schema != Schema)
        {
            throw new ArgumentException("Use a contrast from the fitted schema.", nameof(contrast));
        }
    }

    /// <summary>Tests independent linear restrictions with an F or chi-squared reference distribution.</summary>
    public abstract WaldTestResult WaldTest(LinearHypothesis hypothesis);

    private protected double WaldStatistic(LinearHypothesis hypothesis)
    {
        var contrast = hypothesis.Contrast;
        var count = contrast.RowCount;
        ValidateContrast(contrast);
        if (count > Rank)
        {
            throw new ArgumentException("There are more restrictions than coefficients.", nameof(hypothesis));
        }

        // Let B Bᵀ = V. Normalize each row of L B and the corresponding difference by
        // the same standard error. QR on the transpose checks rank without forming L V Lᵀ.
        var factors = new double[checked(count * Rank)];
        var difference = new double[count];
        for (var i = 0; i < count; i++)
        {
            var row = factors.AsSpan(i * Rank, Rank);
            var value = EstimateRow(contrast.RowSpan(i), row);
            var error = 0.0;
            foreach (var element in row)
            {
                error = double.Hypot(error, element);
            }

            if (!(error > 0) || !double.IsFinite(error))
            {
                throw new ArgumentException("Each restriction needs a finite, positive standard error.", nameof(hypothesis));
            }

            difference[i] = (value - hypothesis.Target[i]) / error;
            TensorPrimitives.Divide<double>(row, error, row);
        }

        if (count == 1)
        {
            return difference[0] * difference[0];
        }

        var transpose = new ReadOnlyTensorSpan<double>(factors, [Rank, count], [1, Rank]);
        var qr = QrFactorization.Create(transpose, pivotColumns: true);
        var r = qr.GetR();
        var threshold = Math.Abs(r[0]) * Rank * (double.BitIncrement(1) - 1);
        // (L B)ᵀ P = Q R. Solve Rᵀ z = Pᵀ difference. The Wald sum of squares is zᵀ z.
        var z = new double[count];
        for (var i = 0; i < count; i++)
        {
            var diagonal = r[i * count + i];
            if (Math.Abs(diagonal) <= threshold)
            {
                throw new ArgumentException("The joint test requires independent contrast rows.", nameof(hypothesis));
            }

            var rhs = difference[qr.ColumnPermutation[i]];
            for (var j = 0; j < i; j++)
            {
                rhs = Math.FusedMultiplyAdd(-r[j * count + i], z[j], rhs);
            }

            z[i] = rhs / diagonal;
        }

        return TensorPrimitives.Dot<double>(z, z);
    }

    internal int CheckNested(RegressionFit reduced)
    {
        return CheckNested(reduced, Specification, Rank);
    }

    internal static int CheckNested(RegressionFit reduced, RegressionSpec full, int rank)
    {
        GeneralizedLinearModel.RequireFixedEffects(full);
        return CheckPopulationColumns(reduced.Specification, full, rank);
    }

    internal static int CheckPopulationColumns(RegressionSpec reduced, RegressionSpec full, int rank)
    {
        var omitted = rank - reduced.Design.ColumnCount;
        if (omitted <= 0 || !ReferenceEquals(reduced.Response, full.Response) ||
            !ReferenceEquals(reduced.Offset, full.Offset))
        {
            throw new ArgumentException("Supply a smaller fit using the same response and offsets.", nameof(reduced));
        }

        var k = 0;
        for (var j = 0; j < reduced.Design.ColumnCount; j++)
        {
            while (k < rank && full.FullColumnIndices[k] != reduced.FullColumnIndices[j])
            {
                k++;
            }

            if (k == rank)
            {
                throw new ArgumentException("The retained columns must be nested.", nameof(reduced));
            }

            for (var i = 0; i < reduced.Design.RowCount; i++)
            {
                if (reduced.Design[i, j] != full.Design[i, k])
                {
                    throw new ArgumentException("The encoded columns or their row order differ.", nameof(reduced));
                }
            }

            k++;
        }

        return omitted;
    }
}
