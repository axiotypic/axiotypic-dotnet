// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Checks the package guide on many locations. GuideExampleTests.fs has the same example in F#.</summary>
public sealed class GuideExampleTests
{
    [Fact]
    public void AModelForEachGroupOfLocationsPredictsTheHeights()
    {
        var token = TestContext.Current.CancellationToken;

        // The height in meters at 900 places, 1 km apart.
        double[][] places = [.. from east in Enumerable.Range(0, 30)
                                from north in Enumerable.Range(0, 30)
                                select new double[] { east, north }];
        static double Height(double[] place) => 50 + 20 * Math.Sin(place[0] / 4) + 10 * Math.Cos(place[1] / 3);
        static Tensor<double> Matrix(double[][] rows) => Tensor.Create(rows.SelectMany(row => row).ToArray(), [rows.Length, 2]);
        double[] heights = [.. places.Select(Height)];
        var mean = heights.Average();

        var groups = Clusterers.KMeans(clusters: 6).Fit(Matrix(places), new FitOptions { Seed = 1 }, token);
        var plan = GaussianProcessRegressors.Exact(Kernels.SquaredExponential(variance: 200, lengthScale: 5), noiseVariance: 0.01);

        var numbers = groups.Assign(Matrix(places), cancellationToken: token);
        var models = new ExactGaussianProcessModel[6];
        for (var group = 0; group < models.Length; group++)
        {
            int[] rows = [.. Enumerable.Range(0, places.Length).Where(row => numbers[row] == group)];
            models[group] = plan.Fit(Matrix([.. rows.Select(row => places[row])]),
                [.. rows.Select(row => heights[row] - mean)], cancellationToken: token);
        }

        double[][] unseen = [[2.5, 7.5], [20.5, 18.5]];
        var nearest = groups.Assign(Matrix(unseen), cancellationToken: token);
        double[] predicted = [.. unseen.Select((place, i) => mean + models[nearest[i]].Predict(Matrix([place]))[0])];

        Assert.Equal(53.7, predicted[0], 0.05);
        Assert.Equal(41.6, predicted[1], 0.05);

        // One model of every place agrees here, because the heights are smooth and the places lie close together.
        var whole = plan.Fit(Matrix(places), [.. heights.Select(height => height - mean)], cancellationToken: token)
            .Predict(Matrix(unseen), token);
        for (var i = 0; i < unseen.Length; i++)
        {
            Assert.Equal(Height(unseen[i]), predicted[i], 0.01);
            Assert.Equal(mean + whole[i], predicted[i], 0.01);
        }
    }
}
