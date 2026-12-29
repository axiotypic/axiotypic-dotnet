// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Forecasting.StateSpace;

internal static class FilterChecks
{
    internal static ReadOnlyTensorSpan<double> View(double[][] matrix) =>
        new NumericMatrix<double>(matrix).AsReadOnlyTensorSpan();

    internal static FilterState Start(double[] mean, double[][] covariance) => FilterState.Create(mean, View(covariance));

    internal static StateTransition Transition(double[][] matrix, double[] offset, double[][] covariance) =>
        new(View(matrix), offset, View(covariance));

    internal static StateMeasurement Measurement(double[][] design, double[] offset, double[][] covariance) =>
        new(View(design), offset, View(covariance));

    // One entry in the state and one reading.
    internal static FilterState Start(double mean, double variance) => Start([mean], [[variance]]);

    internal static StateTransition Transition(double factor, double variance, double offset = 0) =>
        Transition([[factor]], [offset], [[variance]]);

    internal static StateMeasurement Measurement(double loading, double variance) =>
        Measurement([[loading]], [0], [[variance]]);

    internal static void Check(double[] mean, double[][] covariance, FilterState actual, double tolerance)
    {
        Assert.True(actual.Succeeded, $"{actual.Status}");
        Assert.Equal(mean.Length, actual.Mean.Length);
        Assert.Equal(mean.Length, actual.Covariance.Lengths[0]);
        Assert.Equal(mean.Length, actual.Covariance.Lengths[1]);
        for (var i = 0; i < mean.Length; i++)
        {
            Assert.Equal(mean[i], actual.Mean[i], tolerance);
            for (var j = 0; j < mean.Length; j++)
            {
                Assert.Equal(covariance[i][j], actual.Covariance[i, j], tolerance);
                Assert.Equal(actual.Covariance[i, j], actual.Covariance[j, i]);
            }
        }
    }

    internal static void CheckSame(FilterUpdate expected, FilterUpdate actual)
    {
        CheckSame(expected.Prediction, actual.Prediction);
        CheckSame((FilterState)expected, actual);
        Assert.Equal(expected.Residual.ToArray(), actual.Residual.ToArray());
        Assert.Equal(expected.LogDensity, actual.LogDensity);
    }

    private static void CheckSame(FilterState expected, FilterState actual)
    {
        var covariance = new double[expected.Mean.Length * expected.Mean.Length];
        var other = new double[covariance.Length];
        expected.Covariance.FlattenTo(covariance);
        actual.Covariance.FlattenTo(other);
        Assert.Equal(expected.Mean.ToArray(), actual.Mean.ToArray());
        Assert.Equal(covariance, other);
        Assert.Equal(expected.LogLikelihood, actual.LogLikelihood);
    }
}
