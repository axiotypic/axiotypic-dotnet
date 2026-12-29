// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Conditioning;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>
/// A run of scalar readings of a random walk with one or more states. Each reading measures the first state plus the
/// last, or the only state. The variances of every state grow by the same amount in each period, including the gaps.
/// </summary>
internal sealed class ConditioningSequence
{
    internal const double LevelVariance = 0.3;

    private readonly double[] _readings;
    private readonly double[] _design;
    private readonly double[] _mean;
    private readonly NumericMatrix<double> _prior;

    internal ConditioningSequence(int states, int periods, bool gaps)
    {
        _readings = Readings(periods, gaps);
        _design = new double[states];
        _design[0] = _design[^1] = 1;
        _mean = new double[states];
        _mean[0] = 100;
        _prior = new NumericMatrix<double>(states, states);
        for (var i = 0; i < states; i++)
        {
            for (var j = 0; j < states; j++)
            {
                _prior[i, j] = states == 1 ? 1 : i == j ? 1.5 : 0.5;
            }
        }
    }

    internal int Updates => _readings.Count(double.IsFinite);

    // The history from the measurements in #958. The gaps leave out every fifth period, starting with the first.
    internal static double[] Readings(int periods, bool gaps)
    {
        var readings = new double[periods];
        for (var i = 0; i < periods; i++)
        {
            readings[i] = gaps && i % 5 == 0 ? double.NaN : 100 + Math.Cos(0.45 * i) + 0.16 * i;
        }

        return readings;
    }

    /// <summary>One conditional per observed period. The covariance alone needs neither a mean nor a reading.</summary>
    internal (double[] Mean, NumericMatrix<double> Covariance, double LogDensity) Run(bool covarianceOnly,
        Action<double[], NumericMatrix<double>, double>? predicted = null)
    {
        double[] noiseValues = [1];
        var noise = new ReadOnlyTensorSpan<double>(noiseValues, [1, 1]);
        var design = new ReadOnlyTensorSpan<double>(_design, [1, _design.Length]);
        var mean = (double[])_mean.Clone();
        var covariance = Copy(_prior);
        var density = 0.0;
        for (var i = 0; i < _readings.Length; i++)
        {
            for (var j = 0; i > 0 && j < mean.Length; j++)
            {
                covariance[j, j] += LevelVariance;
            }

            if (double.IsNaN(_readings[i]))
            {
                continue;
            }

            predicted?.Invoke(mean, covariance, _readings[i]);
            ConditioningStatus status;
            if (covarianceOnly)
            {
                (status, covariance) = GaussianConditioning.LinearCovariance(covariance.AsTensorSpan(), design, noise);
            }
            else
            {
                (status, var update) = GaussianConditioning.Linear(mean, covariance.AsTensorSpan(), design, [0], noise,
                    [_readings[i]]);
                if (update is not null)
                {
                    (mean, covariance) = (update.Mean, update.Covariance);
                    density += update.LogDensity;
                }
            }

            if (status != ConditioningStatus.Success)
            {
                throw new InvalidOperationException($"Conditioning failed in period {i} ({status}).");
            }
        }

        return (mean, covariance, density);
    }

    /// <summary>Compare both paths with the textbook filter, which divides by the scalar innovation variance.</summary>
    internal void Check()
    {
        const double Tolerance = 1e-9;
        var states = _mean.Length;
        var mean = (double[])_mean.Clone();
        var covariance = Copy(_prior);
        var density = 0.0;
        var cross = new double[states];
        for (var i = 0; i < _readings.Length; i++)
        {
            for (var j = 0; i > 0 && j < states; j++)
            {
                covariance[j, j] += LevelVariance;
            }

            if (double.IsNaN(_readings[i]))
            {
                continue;
            }

            var innovation = 1.0;
            var residual = _readings[i];
            for (var j = 0; j < states; j++)
            {
                cross[j] = 0;
                for (var k = 0; k < states; k++)
                {
                    cross[j] += covariance[j, k] * _design[k];
                }

                innovation += _design[j] * cross[j];
                residual -= _design[j] * mean[j];
            }

            for (var j = 0; j < states; j++)
            {
                mean[j] += cross[j] * residual / innovation;
                for (var k = 0; k < states; k++)
                {
                    covariance[j, k] -= cross[j] * cross[k] / innovation;
                }
            }

            density -= 0.5 * (Math.Log(2 * Math.PI * innovation) + residual * residual / innovation);
        }

        var full = Run(covarianceOnly: false);
        var only = Run(covarianceOnly: true);
        BenchmarkCheck.Near(density, full.LogDensity, Tolerance);
        for (var i = 0; i < states; i++)
        {
            BenchmarkCheck.Near(mean[i], full.Mean[i], Tolerance);
            for (var j = 0; j < states; j++)
            {
                BenchmarkCheck.Near(covariance[i, j], full.Covariance[i, j], Tolerance);
                BenchmarkCheck.Near(full.Covariance[i, j], only.Covariance[i, j], tolerance: 0);
            }
        }
    }

    internal static NumericMatrix<double> Copy(NumericMatrix<double> matrix)
    {
        var copy = new NumericMatrix<double>(matrix.RowCount, matrix.ColumnCount);
        for (var i = 0; i < matrix.RowCount; i++)
        {
            matrix.RowSpan(i).CopyTo(copy.RowSpan(i));
        }

        return copy;
    }
}
