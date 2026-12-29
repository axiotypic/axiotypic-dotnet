// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.AutomaticDifferentiation;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Reference;

namespace Axiotypic.Statistics.Bayesian;

// Compare the public graph with a direct minimization objective. The shared design orders
// coefficients as intercept, slope. Identity parameters have no change-of-variables term.
public sealed class LossGradientTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NegativeLogDensityAgreesWithBatchLossAndCentralDifferences(bool logistic)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", GaussianExample.X).Build();
        int[] labels = [0, 1, 1];
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        if (logistic)
        {
            model.Observe("y", new RegressionSpec(design, Response.Bernoulli(labels), Link.Logit), beta);
        }
        else
        {
            model.Observe("y", new RegressionSpec(design, Response.Gaussian(GaussianExample.Y), Link.Identity), beta,
                standardDeviation: 1);
        }

        var graph = model.Compile();
        var parameter = Assert.Single(graph.Parameters);
        Assert.Equal(ParameterTransform.Identity, parameter.Transform);
        Assert.Equal(0, parameter.Offset);
        Assert.Equal(2, parameter.Length);
        var graphGradient = new double[2];
        var directGradient = new double[2];
        var scratch = new double[2];
        var builder = new DifferentiationGraph();
        var intercept = builder.Parameter(1, 1);
        var slope = builder.Parameter(1, 1);
        var predictor = builder.MatMul(builder.Input(3, 1), slope);
        var plan = builder.Compile<double>(builder.Add(predictor, intercept));
        var workspace = new double[plan.WorkspaceLength];
        var seed = new double[3];

        // A rejected position must not contaminate the next evaluation.
        Assert.Equal(double.NegativeInfinity, graph.Evaluate([double.NaN, 0], graphGradient));
        Assert.All(graphGradient, d => Assert.True(double.IsNaN(d)));
        double[][] points = [[0, 0], [1, 2], [-1, 0.5], [2.25, 1], [0.5, -15]];
        foreach (var point in points)
        {
            var density = graph.Evaluate(point, graphGradient);
            Assert.Equal(-density, Objective(point, directGradient), 1e-12);
            var pass = plan.Forward(GaussianExample.X, point, workspace);
            var loss = logistic
                ? Losses.BinaryCrossEntropyFromLogits(pass.Output, labels, seed, LossReduction.Sum)
                : Losses.HalfSquaredError(pass.Output, GaussianExample.Y, seed, LossReduction.Sum);
            var planned = pass.Backward(seed).Parameters;
            var prior = 0.5 * (point[0] * point[0] + point[1] * point[1]);
            var normalizer = (logistic ? 2 : 5) * 0.5 * Math.Log(2 * Math.PI);
            Assert.Equal(-density, loss + prior + normalizer, 1e-12);
            const double h = 1e-5;
            for (var j = 0; j < point.Length; j++)
            {
                Assert.Equal(-graphGradient[j], directGradient[j], 1e-12);
                Assert.Equal(-graphGradient[j], planned[j] + point[j], 1e-12);
                var x = point[j];
                point[j] = x + h;
                var above = Objective(point, scratch);
                point[j] = x - h;
                var below = Objective(point, scratch);
                point[j] = x;
                Assert.Equal((above - below) / (2 * h), directGradient[j], 1e-8);
            }
        }

        double Objective(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var matrix = design.AsTensorSpan();
            Span<double> scores = stackalloc double[3];
            Matrix.MultiplyVector(matrix, point, scores);
            var loss = logistic
                ? Losses.BinaryCrossEntropyFromLogits(scores, labels, scores, LossReduction.Sum)
                : Losses.HalfSquaredError(scores, GaussianExample.Y, scores, LossReduction.Sum);
            Matrix.MultiplyVector(matrix, scores, gradient, 1, 0, transpose: true);

            // Standard normal priors, including the intercept. Only Gaussian observations
            // contribute an additional log(sqrt(2 pi)) constant for each row.
            for (var i = 0; i < point.Length; i++)
            {
                gradient[i] += point[i];
                loss += 0.5 * point[i] * point[i];
            }

            var normals = point.Length + (logistic ? 0 : scores.Length);
            return loss + 0.5 * normals * Math.Log(2 * Math.PI);
        }
    }
}
