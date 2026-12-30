// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

/// <summary>A reference for the filter that conditions on every reading at once, with no step from one period to the next.</summary>
/// <remarks>
/// Collect the error of the starting state, every change and every measurement error in one long vector z, whose blocks
/// are independent. Each state and each reading is then a constant plus a weighted sum of z. Write out the weights, form
/// the joint covariance and solve once.
/// </remarks>
internal sealed class StackedHistory
{
    private readonly List<(int Start, double[][] Covariance)> _blocks = [];
    private readonly List<(double[] Weights, double Difference)> _readings = [];
    private readonly int _size;
    private double[][] _state;
    private double[] _constant;
    private int _used;

    internal StackedHistory(double[] mean, double[][] covariance, int size)
    {
        _size = size;
        _constant = mean;
        _state = [.. mean.Select(_ => new double[size])];
        AddErrors(_state, covariance);
    }

    private void AddErrors(double[][] rows, double[][] covariance)
    {
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i][_used + i] = 1;
        }

        _blocks.Add((_used, covariance));
        _used += rows.Length;
    }

    private (double[][] Rows, double[] Constant) Combine(double[][] matrix, double[] offset)
    {
        var rows = new double[offset.Length][];
        var constant = new double[offset.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = new double[_size];
            constant[i] = offset[i];
            for (var j = 0; j < _state.Length; j++)
            {
                constant[i] += matrix[i][j] * _constant[j];
                for (var k = 0; k < _size; k++)
                {
                    rows[i][k] += matrix[i][j] * _state[j][k];
                }
            }
        }

        return (rows, constant);
    }

    internal void Move(double[][] matrix, double[] offset, double[][] covariance)
    {
        (_state, _constant) = Combine(matrix, offset);
        AddErrors(_state, covariance);
    }

    internal void Read(double[][] design, double[] offset, double[][] covariance, double[] observation)
    {
        var (rows, constant) = Combine(design, offset);
        AddErrors(rows, covariance);
        for (var i = 0; i < rows.Length; i++)
        {
            if (!double.IsNaN(observation[i]))
            {
                _readings.Add((rows[i], observation[i] - constant[i]));
            }
        }
    }

    private double Covariance(double[] left, double[] right)
    {
        var sum = 0.0;
        foreach (var (start, covariance) in _blocks)
        {
            for (var i = 0; i < covariance.Length; i++)
            {
                for (var j = 0; j < covariance.Length; j++)
                {
                    sum += left[start + i] * covariance[i][j] * right[start + j];
                }
            }
        }

        return sum;
    }

    internal (double[] Mean, double[][] Covariance, double LogDensity) Solve()
    {
        var n = _state.Length;
        var count = _readings.Count;
        var mean = (double[])_constant.Clone();
        var covariance = new double[n][];
        for (var i = 0; i < n; i++)
        {
            covariance[i] = new double[n];
            for (var j = 0; j < n; j++)
            {
                covariance[i][j] = Covariance(_state[i], _state[j]);
            }
        }

        if (count == 0)
        {
            return (mean, covariance, 0);
        }

        var joint = new double[count * count];
        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j < count; j++)
            {
                joint[i * count + j] = Covariance(_readings[i].Weights, _readings[j].Weights);
            }
        }

        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(joint, [count, count]),
            Triangle.Lower);
        double[] differences = [.. _readings.Select(reading => reading.Difference)];
        var cross = _state.Select(row => _readings.Select(reading => Covariance(row, reading.Weights)).ToArray()).ToArray();
        for (var i = 0; i < n; i++)
        {
            var weights = factor.Solve(cross[i]);
            mean[i] += Dot(weights, differences);
            for (var j = 0; j < n; j++)
            {
                covariance[i][j] -= Dot(weights, cross[j]);
            }
        }

        var square = Dot(factor.Solve(differences), differences);
        return (mean, covariance, -0.5 * (count * Math.Log(2 * Math.PI) + factor.LogDeterminant() + square));
    }

    private static double Dot(double[] left, double[] right) => left.Zip(right, (a, b) => a * b).Sum();
}
