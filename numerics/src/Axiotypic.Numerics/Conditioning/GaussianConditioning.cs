// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using MatrixView = System.Numerics.Tensors.ReadOnlyTensorSpan<double>;
using Status = Axiotypic.Numerics.Conditioning.ConditioningStatus;

namespace Axiotypic.Numerics.Conditioning;

internal enum ConditioningStatus
{
    InvalidInput,
    InvalidCovariance,
    SingularInnovation,
    LossOfPrecision,
    Success,
}

// All arrays and the covariance storage belong to the caller. No result aliases an input.
internal sealed record GaussianUpdate(double[] Residual, double[] Mean, NumericMatrix<double> Covariance,
    double LogDensity);

/// <summary>One finite Gaussian conditional.</summary>
/// <remarks>
/// The design has one row per observation. The cross block has one row per state coordinate.
/// See docs/bayesian-compendium-plan.md for the two covariance identities and input checks.
/// </remarks>
internal static partial class GaussianConditioning
{
    internal static (Status Status, GaussianUpdate? Update) Linear(ReadOnlySpan<double> mean, in MatrixView prior,
        in MatrixView design, ReadOnlySpan<double> offset, in MatrixView noise, ReadOnlySpan<double> observation) =>
        Observe(mean, prior, design, offset, noise, observation, linear: true);

    internal static (Status Status, GaussianUpdate? Update) Joint(ReadOnlySpan<double> mean, in MatrixView prior,
        in MatrixView cross, ReadOnlySpan<double> observationMean, in MatrixView innovation, ReadOnlySpan<double> observation) =>
        Observe(mean, prior, cross, observationMean, innovation, observation, linear: false);

    // The two covariance-only paths stop before computing a residual or a log determinant.
    internal static (Status Status, NumericMatrix<double> Covariance) LinearCovariance(in MatrixView prior,
        in MatrixView design, in MatrixView noise) => Covariance(prior, design, noise, linear: true);

    internal static (Status Status, NumericMatrix<double> Covariance) JointCovariance(in MatrixView prior,
        in MatrixView cross, in MatrixView innovation) => Covariance(prior, cross, innovation, linear: false);

    private sealed record Conditional(CholeskyFactorization Factor, NumericMatrix<double> Weights,
        ExactProductSum Divisor, NumericMatrix<double> Covariance, int[]? Shifts);

    private static (Status, NumericMatrix<double>) Covariance(in MatrixView prior, in MatrixView relation,
        in MatrixView variance, bool linear)
    {
        var (status, conditional) = Prepare(prior, relation, variance, linear);
        return (status, conditional?.Covariance ?? default);
    }

    private static (Status, GaussianUpdate?) Observe(ReadOnlySpan<double> mean, in MatrixView prior, in MatrixView relation,
        ReadOnlySpan<double> location, in MatrixView variance, ReadOnlySpan<double> observation, bool linear)
    {
        if (prior.Rank != 2 || variance.Rank != 2 || mean.Length != prior.Lengths[0]
            || observation.Length != variance.Lengths[0] || location.Length != observation.Length
            || !Finite(mean) || !Finite(location) || !Finite(observation))
        {
            return (Status.InvalidInput, null);
        }

        var (status, conditional) = Prepare(prior, relation, variance, linear);
        if (conditional is null)
        {
            return (status, null);
        }

        // The published residual can round away a small reading that survives in m + Kv.
        // Keep the products and sums unrounded through the mean update.
        var residual = new double[observation.Length];
        var differences = new ExactProductSum[residual.Length];
        var scaled = new double[residual.Length];
        var logScale = 0.0;
        for (var i = 0; i < residual.Length; i++)
        {
            ref var value = ref differences[i];
            value.AddProduct(observation[i], 1);
            value.AddProduct(-location[i], 1);
            if (linear)
            {
                for (var j = 0; j < mean.Length; j++)
                {
                    value.AddProduct(-relation[i, j], mean[j]);
                }
            }

            residual[i] = value.GetSum();
            var shift = conditional.Shifts?[i] ?? 0;
            value.Multiply(1, shift);
            scaled[i] = shift == 0 ? residual[i] : value.GetSum();
            logScale += shift * Math.Log(2);
        }

        if (!Finite(residual) || !Finite(scaled))
        {
            return (Status.LossOfPrecision, null);
        }

        var posteriorMean = new double[mean.Length];
        for (var i = 0; i < mean.Length; i++)
        {
            var sum = conditional.Divisor;
            sum.Multiply(mean[i]);
            for (var j = 0; j < differences.Length; j++)
            {
                var term = differences[j];
                term.Multiply(conditional.Weights[i, j]);
                sum.Add(term);
            }

            posteriorMean[i] = sum.GetSum(conditional.Divisor);
        }

        // The change of units multiplies the density by the determinant of the row scaling.
        var standardized = new double[residual.Length];
        try
        {
            conditional.Factor.SolveLower(scaled, standardized);
        }
        catch (OverflowException)
        {
            return (Status.LossOfPrecision, null);
        }

        var density = logScale - 0.5 * (residual.Length * Math.Log(2 * Math.PI) + conditional.Factor.LogDeterminant());
        foreach (var value in standardized)
        {
            density = Math.FusedMultiplyAdd(-0.5 * value, value, density);
        }

        if (!double.IsFinite(density) || !Finite(posteriorMean))
        {
            return (Status.LossOfPrecision, null);
        }

        return (Status.Success, new GaussianUpdate(residual, posteriorMean, conditional.Covariance, density));
    }

    private static (Status, Conditional?) Prepare(in MatrixView prior, in MatrixView relation, in MatrixView variance,
        bool linear)
    {
        if (!ValidShapes(prior, relation, variance, linear) || !ValidEntries(prior, symmetric: true)
            || !ValidEntries(variance, symmetric: true) || !ValidEntries(relation, symmetric: false))
        {
            return (Status.InvalidInput, null);
        }

        var n = (int)prior.Lengths[0];
        var d = (int)variance.Lengths[0];
        if (linear)
        {
            var status = CheckCovariance(prior);
            if (status == Status.Success)
            {
                status = CheckCovariance(variance);
            }

            if (status != Status.Success)
            {
                return (status, null);
            }

            return PrepareLinear(prior, relation, variance);
        }

        var joint = new NumericMatrix<double>(n + d, n + d);
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                joint[i, j] = prior[i, j];
            }

            for (var j = 0; j < d; j++)
            {
                joint[i, n + j] = joint[n + j, i] = relation[i, j];
            }
        }

        for (var i = 0; i < d; i++)
        {
            for (var j = 0; j < d; j++)
            {
                joint[n + i, n + j] = variance[i, j];
            }
        }

        var validity = CheckCovariance(joint.AsTensorSpan());
        var divisor = new ExactProductSum();
        divisor.AddProduct(d == 1 ? variance[0, 0] : 1, 1);
        return validity == Status.Success
            ? Solve(prior, relation, variance, default, default, divisor, null)
            : (validity, null);
    }

    // Rescale before forming PHᵀ and HPHᵀ. Once a signal variance has underflowed,
    // scaling the completed innovation cannot recover it.
    private static (Status, Conditional?) PrepareLinear(in MatrixView prior, in MatrixView design, in MatrixView noise)
    {
        var n = (int)prior.Lengths[0];
        var d = (int)noise.Lengths[0];
        int[]? shifts = null;
        for (var i = 0; i < d; i++)
        {
            // Estimate the largest standard deviation contributing to this row in powers of two.
            var exponent = noise[i, i] == 0 ? int.MinValue : Math.ILogB(noise[i, i]) >> 1;
            for (var j = 0; j < n; j++)
            {
                if (design[i, j] != 0 && prior[j, j] > 0)
                {
                    exponent = Math.Max(exponent, Math.ILogB(design[i, j]) + (Math.ILogB(prior[j, j]) >> 1));
                }
            }

            // The smallest normal binary64 variance is 2⁻¹⁰²².
            if (exponent != int.MinValue && exponent < -511)
            {
                shifts ??= new int[d];
                shifts[i] = -exponent;
            }
        }

        if (shifts is null)
        {
            return FormInnovation(prior, design, noise, null);
        }

        var scaledDesign = new NumericMatrix<double>(d, n);
        var scaledNoise = new NumericMatrix<double>(d, d);
        for (var i = 0; i < d; i++)
        {
            for (var j = 0; j < n; j++)
            {
                scaledDesign[i, j] = Math.ScaleB(design[i, j], shifts[i]);
            }

            for (var j = 0; j < d; j++)
            {
                scaledNoise[i, j] = Math.ScaleB(noise[i, j], shifts[i] + shifts[j]);
            }
        }

        if (!Finite(scaledDesign) || !Finite(scaledNoise))
        {
            return (Status.LossOfPrecision, null);
        }

        return FormInnovation(prior, scaledDesign.AsTensorSpan(), scaledNoise.AsTensorSpan(), shifts);
    }

    private static (Status, Conditional?) FormInnovation(in MatrixView prior, in MatrixView design, in MatrixView noise,
        int[]? shifts)
    {
        var n = (int)prior.Lengths[0];
        var d = (int)noise.Lengths[0];
        var cross = new NumericMatrix<double>(n, d);
        Matrix.Multiply<double>(prior, design, cross.AsTensorSpan(), 1, 0, transposeRight: true);
        var innovation = Copy(noise, d);
        if (!Finite(cross))
        {
            return (Status.LossOfPrecision, null);
        }

        var divisor = ExactProductSum.FromFixedPoint(1, 0);
        if (d == 1)
        {
            divisor = default;
            divisor.AddProduct(noise[0, 0], 1);
            for (var j = 0; j < n; j++)
            {
                divisor.AddProduct(design[0, j], cross[j, 0]);
            }

            innovation[0, 0] = divisor.GetSum();
        }
        else
        {
            Matrix.Multiply<double>(design, cross.AsTensorSpan(), innovation.AsTensorSpan(), 1, 1);
        }

        if (!Symmetrize(innovation))
        {
            return (Status.LossOfPrecision, null);
        }

        return Solve(prior, cross.AsTensorSpan(), innovation.AsTensorSpan(), design, noise, divisor, shifts);
    }

    private static (Status, Conditional?) Solve(in MatrixView prior, in MatrixView cross, in MatrixView innovation,
        in MatrixView design, in MatrixView noise, in ExactProductSum divisor, int[]? shifts)
    {
        var status = CheckCovariance(innovation, requirePositive: true);
        if (status != Status.Success)
        {
            return (status == Status.InvalidCovariance ? Status.LossOfPrecision : status, null);
        }

        if (!CholeskyFactorization.TryCreate<double>(innovation, out var factor))
        {
            return (Status.LossOfPrecision, null);
        }

        var n = (int)prior.Lengths[0];
        var weights = new NumericMatrix<double>(n, factor.Order);
        if (factor.Order == 1)
        {
            // The scalar solve is C/S. Carry the numerator and divisor separately so that
            // m + Kv, P - KCᵀ and I - KH round only after the subtraction.
            for (var i = 0; i < n; i++)
            {
                weights[i, 0] = cross[i, 0];
            }
        }
        else
        {
            try
            {
                if (!TrySolveGain(cross, innovation, factor, weights) || !Finite(weights))
                {
                    return (Status.LossOfPrecision, null);
                }
            }
            catch (OverflowException)
            {
                return (Status.LossOfPrecision, null);
            }
        }

        var posterior = design.Rank == 2
            ? Joseph(prior, design, noise, weights, divisor)
            : Schur(prior, cross, weights, divisor);
        if (!Symmetrize(posterior) || CheckCovariance(posterior.AsTensorSpan()) != Status.Success)
        {
            return (Status.LossOfPrecision, null);
        }

        return (Status.Success, new Conditional(factor, weights, divisor, posterior, shifts));
    }

    private static bool TrySolveGain(in MatrixView cross, in MatrixView innovation, CholeskyFactorization factor,
        NumericMatrix<double> gain)
    {
        var correction = new double[factor.Order];
        for (var i = 0; i < gain.RowCount; i++)
        {
            var row = gain.RowSpan(i);
            for (var j = 0; j < row.Length; j++)
            {
                row[j] = cross[i, j];
            }

            factor.Solve(row, row);

            // One refinement step can recover an exact unit gain after two divisions by sqrt(3).
            for (var j = 0; j < row.Length; j++)
            {
                var error = cross[i, j];
                for (var k = 0; k < row.Length; k++)
                {
                    error = Math.FusedMultiplyAdd(-innovation[j, k], row[k], error);
                }

                correction[j] = error;
            }

            if (!Finite(correction))
            {
                return false;
            }

            if (!correction.AsSpan().ContainsAnyExcept(0.0))
            {
                continue;
            }

            factor.Solve(correction, correction);
            for (var j = 0; j < row.Length; j++)
            {
                row[j] += correction[j];
            }
        }

        return true;
    }

    private static NumericMatrix<double> Schur(in MatrixView prior, in MatrixView cross, NumericMatrix<double> weights,
        in ExactProductSum divisor)
    {
        var n = weights.RowCount;
        var result = new NumericMatrix<double>(n, n);
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                var sum = divisor;
                sum.Multiply(prior[i, j]);
                for (var k = 0; k < weights.ColumnCount; k++)
                {
                    sum.AddProduct(-weights[i, k], cross[j, k]);
                }

                result[i, j] = sum.GetSum(divisor);
            }
        }

        return result;
    }

    // The linear representation retains R even when H P Hᵀ + R rounds to H P Hᵀ.
    private static NumericMatrix<double> Joseph(in MatrixView prior, in MatrixView design, in MatrixView noise,
        NumericMatrix<double> weights, in ExactProductSum divisor)
    {
        var n = weights.RowCount;
        var remaining = new NumericMatrix<double>(n, n);
        var gain = weights;
        if (weights.ColumnCount == 1)
        {
            // I - KH = (S I - C H) / S. In a noiseless scalar update the numerator is exactly zero.
            gain = new NumericMatrix<double>(n, 1);
            for (var i = 0; i < n; i++)
            {
                var numerator = new ExactProductSum();
                numerator.AddProduct(weights[i, 0], 1);
                gain[i, 0] = numerator.GetSum(divisor);
                for (var j = 0; j < n; j++)
                {
                    var sum = i == j ? divisor : default;
                    sum.AddProduct(-weights[i, 0], design[0, j]);
                    remaining[i, j] = sum.GetSum(divisor);
                }
            }
        }
        else
        {
            for (var i = 0; i < n; i++)
            {
                remaining[i, i] = 1;
            }

            Matrix.Multiply<double>(gain.AsTensorSpan(), design, remaining.AsTensorSpan(), -1, 1);
        }
        var state = new NumericMatrix<double>(n, n);
        var error = new NumericMatrix<double>(n, (int)noise.Lengths[0]);
        var result = new NumericMatrix<double>(n, n);
        Matrix.Multiply<double>(remaining.AsTensorSpan(), prior, state.AsTensorSpan());
        Matrix.Multiply<double>(state.AsTensorSpan(), remaining.AsTensorSpan(), result.AsTensorSpan(), 1, 0,
            transposeRight: true);
        Matrix.Multiply<double>(gain.AsTensorSpan(), noise, error.AsTensorSpan());
        Matrix.Multiply<double>(error.AsTensorSpan(), gain.AsTensorSpan(), result.AsTensorSpan(), 1, 1, transposeRight: true);
        return result;
    }

    private static NumericMatrix<double> Copy(in MatrixView matrix, int order) =>
        new(DenseMatrix.Copy(matrix, order, order), order, order);
}
