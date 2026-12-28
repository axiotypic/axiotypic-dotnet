// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Rows predicted jointly under one training fit, for example all visits of a new participant.</summary>
public sealed class ValidationUnit
{
    private readonly double _average;

    internal ValidationUnit(int unit, int fold, int[] rows, double[] data, int[] positions)
    {
        Unit = unit;
        Fold = fold;
        Rows = Array.AsReadOnly(rows);
        var values = Array.ConvertAll(rows, row => data[row]);
        Observations = Array.AsReadOnly(values);
        _average = Stats.Mean<double>(values);
        Positions = Array.ConvertAll(rows, row => positions[row]);
    }

    internal int[] Positions { get; }

    /// <summary>Gets the supplied unit key, or the original row index when scoring rows separately.</summary>
    public int Unit { get; }
    /// <summary>Gets the fold that excluded every row in this unit.</summary>
    public int Fold { get; }
    /// <summary>Gets the original zero-based row indices in observation order.</summary>
    public IReadOnlyList<int> Rows { get; }
    /// <summary>Gets the held-out responses in the same order as the rows.</summary>
    public IReadOnlyList<double> Observations { get; }
    /// <summary>Gets the joint log predictive density only after the whole fold succeeds.</summary>
    public double? Elpd { get; internal set; }

    /// <summary>Integrates a single fresh normal intercept shared by all observations in this unit.</summary>
    /// <remarks>
    /// At one population draw, the intercept has the supplied mean and group standard deviation.
    /// Conditional on it, observations are independent normals with the supplied residual standard deviation.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A parameter is non-finite or a scale is invalid.</exception>
    public double NormalLogDensity(double mean, double standardDeviation, double groupStandardDeviation)
    {
        if (!double.IsFinite(mean))
        {
            throw new ArgumentOutOfRangeException(nameof(mean));
        }

        if (!double.IsFinite(standardDeviation) || standardDeviation <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(standardDeviation));
        }

        if (!double.IsFinite(groupStandardDeviation) || groupStandardDeviation < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(groupStandardDeviation));
        }

        // The shared effect changes only the variance in the direction of the all-ones vector.
        var n = Observations.Count;
        var root = Math.Sqrt(n);
        var scale = double.Hypot(standardDeviation / root, groupStandardDeviation);
        var z = (_average - mean) / scale;
        var square = z * z;
        for (var i = 0; i < n; i++)
        {
            var residual = (Observations[i] - _average) / standardDeviation;
            square += residual * residual;
        }

        return -0.5 * (n * Math.Log(2 * Math.PI) + square) - (n - 1) * Math.Log(standardDeviation)
            - Math.Log(scale) - Math.Log(root);
    }
}
