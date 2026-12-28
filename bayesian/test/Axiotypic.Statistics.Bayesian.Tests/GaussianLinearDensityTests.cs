// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling.Reference;

namespace Axiotypic.Statistics.Bayesian;

public sealed class GaussianLinearDensityTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    [InlineData(2.25, 1)]
    [InlineData(-1, 0.5)]
    public void JointMatchesCompletedSquare(double intercept, double slope)
    {
        var target = Example();
        double[] score = [double.NaN, double.NaN];
        var actual = target.Evaluate([intercept, slope], score);
        var a = intercept - GaussianExample.PosteriorMean[0];
        var b = slope - GaussianExample.PosteriorMean[1];

        // Posterior precision is diagonal (4, 3). The minimum sum of squares is 33 - 81/4 - 3.
        var expected = (-2.5 * Math.Log(2 * Math.PI)) - (0.5 * (9.75 + (4 * a * a) + (3 * b * b)));
        Assert.Equal(2, target.CoordinateCount);
        Assert.Equal(expected, actual, 12);
        Assert.Equal(-4 * a, score[0], 12);
        Assert.Equal(-3 * b, score[1], 12);
    }

    [Fact]
    public void CurvatureGivesTheGaussianPredictionVariance()
    {
        var target = Example();
        var first = new double[2];
        var second = new double[2];
        var mode = GaussianExample.PosteriorMean;
        target.Evaluate([mode[0] + 1, mode[1]], first);
        target.Evaluate([mode[0], mode[1] + 1], second);
        Assert.Equal(0, first[1]);
        Assert.Equal(0, second[0]);
        var row = GaussianExample.Prediction;
        var variance = (row[0] * row[0] / -first[0]) + (row[1] * row[1] / -second[1]);
        Assert.Equal(GaussianExample.MeanAtTwo, (row[0] * mode[0]) + (row[1] * mode[1]));
        Assert.Equal(GaussianExample.MeanVarianceAtTwo, variance, 12);
        Assert.Equal(GaussianExample.ObservationVarianceAtTwo, variance + 1, 12);
    }

    [Fact]
    public void StridedViewIsCopiedAndItsGradientMatchesCentralDifferences()
    {
        // Non-orthogonal columns, transposed storage and unused padding.
        double[] data = [1, 2, 3, double.NaN, 4, 5, 6];
        double[] y = [0.5, 1, -2];
        var target = new GaussianLinearDensity(new ReadOnlyTensorSpan<double>(data, [3, 2], [1, 4]), y);
        Array.Fill(data, double.NaN);
        Array.Fill(y, double.NaN);
        double[] point = [0.5, -0.25];
        var gradient = new double[2];
        var joint = target.Evaluate(point, gradient);
        // Residuals 1, 1.25 and -2.
        Assert.Equal((-2.5 * Math.Log(2 * Math.PI)) - (0.5 * 6.875), joint, 12);
        var scratch = new double[2];
        const double Step = 1.0 / 65536;
        for (var i = 0; i < point.Length; i++)
        {
            var saved = point[i];
            point[i] = saved + Step;
            var above = target.Evaluate(point, scratch);
            point[i] = saved - Step;
            var below = target.Evaluate(point, scratch);
            point[i] = saved;
            Assert.Equal((above - below) / (2 * Step), gradient[i], 8);
        }
    }

    [Fact]
    public void InvalidShapesValuesAndAliasingFailBeforeWriting()
    {
        Assert.Throws<ArgumentException>(() => new GaussianLinearDensity(new double[3], [1, 2, 3]));
        Assert.Throws<ArgumentException>(() => new GaussianLinearDensity(Matrix([], 2, 0), [1, 2]));
        Assert.Throws<ArgumentException>(() => new GaussianLinearDensity(Matrix([1, 2], 2, 1), [1]));
        Assert.Throws<ArgumentException>(() => new GaussianLinearDensity(Matrix([1], 1, 1), [double.NaN]));
        Assert.Throws<ArgumentException>(() => new GaussianLinearDensity(Matrix([double.PositiveInfinity], 1, 1), [1]));
        var target = Example();
        double[] buffer = [1, 2, 3];
        Assert.Throws<ArgumentException>(() => target.Evaluate(buffer, buffer.AsSpan(0, 2)));
        Assert.Throws<ArgumentException>(() => target.Evaluate([1, 2], buffer));
        Assert.Throws<ArgumentException>(() => target.Evaluate(buffer.AsSpan(0, 2), buffer.AsSpan(1, 2)));
        Assert.Equal([1, 2, 3], buffer);

        static ReadOnlyTensorSpan<double> Matrix(double[] values, int rows, int columns) => new(values, [rows, columns]);
    }

    private static GaussianLinearDensity Example() =>
        new(new ReadOnlyTensorSpan<double>(GaussianExample.Design, [3, 2]), GaussianExample.Y);
}
