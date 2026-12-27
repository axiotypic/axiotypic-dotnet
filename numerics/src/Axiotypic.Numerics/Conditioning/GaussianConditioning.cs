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

    private sealed record Conditional(CholeskyFactorization Factor, NumericMatrix<double> Gain,
        NumericMatrix<double> Covariance);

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

        var residual = observation.ToArray();
        for (var i = 0; i < residual.Length; i++)
        {
            residual[i] -= location[i];
        }

        if (linear)
        {
            Matrix.MultiplyVector<double>(relation, mean, residual, -1, 1);
        }

        if (!Finite(residual))
        {
            return (Status.LossOfPrecision, null);
        }

        var posteriorMean = mean.ToArray();
        Matrix.MultiplyVector<double>(conditional.Gain.AsTensorSpan(), residual, posteriorMean, 1, 1);

        // ||L⁻¹ v||² avoids a second triangular solve and retains the original observation units.
        var standardized = new double[residual.Length];
        try
        {
            conditional.Factor.SolveLower(residual, standardized);
        }
        catch (OverflowException)
        {
            return (Status.LossOfPrecision, null);
        }

        var density = -0.5 * (residual.Length * Math.Log(2 * Math.PI) + conditional.Factor.LogDeterminant());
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

            var cross = new NumericMatrix<double>(n, d);
            Matrix.Multiply<double>(prior, relation, cross.AsTensorSpan(), 1, 0, transposeRight: true);
            var innovation = Copy(variance, d);
            Matrix.Multiply<double>(relation, cross.AsTensorSpan(), innovation.AsTensorSpan(), 1, 1);
            if (!Finite(cross) || !Symmetrize(innovation))
            {
                return (Status.LossOfPrecision, null);
            }

            return Solve(prior, cross.AsTensorSpan(), innovation.AsTensorSpan(), relation, variance);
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
        return validity == Status.Success
            ? Solve(prior, relation, variance, default, default)
            : (validity, null);
    }

    private static (Status, Conditional?) Solve(in MatrixView prior, in MatrixView cross, in MatrixView innovation,
        in MatrixView design, in MatrixView noise)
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
        var gain = new NumericMatrix<double>(n, factor.Order);
        try
        {
            if (!TrySolveGain(cross, innovation, factor, gain))
            {
                return (Status.LossOfPrecision, null);
            }
        }
        catch (OverflowException)
        {
            return (Status.LossOfPrecision, null);
        }

        if (!Finite(gain))
        {
            return (Status.LossOfPrecision, null);
        }

        NumericMatrix<double> posterior;
        if (design.Rank == 2)
        {
            posterior = Joseph(prior, design, noise, gain.AsTensorSpan(), n);
        }
        else
        {
            posterior = Copy(prior, n);
            Matrix.Multiply<double>(gain.AsTensorSpan(), cross, posterior.AsTensorSpan(), -1, 1, transposeRight: true);
        }

        if (!Symmetrize(posterior) || CheckCovariance(posterior.AsTensorSpan()) != Status.Success)
        {
            return (Status.LossOfPrecision, null);
        }

        return (Status.Success, new Conditional(factor, gain, posterior));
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

    // The linear representation retains R even when H P Hᵀ + R rounds to H P Hᵀ.
    private static NumericMatrix<double> Joseph(in MatrixView prior, in MatrixView design, in MatrixView noise,
        in MatrixView gain, int n)
    {
        var remaining = new NumericMatrix<double>(n, n);
        for (var i = 0; i < n; i++)
        {
            remaining[i, i] = 1;
        }

        Matrix.Multiply<double>(gain, design, remaining.AsTensorSpan(), -1, 1);
        var state = new NumericMatrix<double>(n, n);
        var error = new NumericMatrix<double>(n, (int)noise.Lengths[0]);
        var result = new NumericMatrix<double>(n, n);
        Matrix.Multiply<double>(remaining.AsTensorSpan(), prior, state.AsTensorSpan());
        Matrix.Multiply<double>(state.AsTensorSpan(), remaining.AsTensorSpan(), result.AsTensorSpan(), 1, 0,
            transposeRight: true);
        Matrix.Multiply<double>(gain, noise, error.AsTensorSpan());
        Matrix.Multiply<double>(error.AsTensorSpan(), gain, result.AsTensorSpan(), 1, 1, transposeRight: true);
        return result;
    }

    private static NumericMatrix<double> Copy(in MatrixView matrix, int order) =>
        new(DenseMatrix.Copy(matrix, order, order), order, order);
}
