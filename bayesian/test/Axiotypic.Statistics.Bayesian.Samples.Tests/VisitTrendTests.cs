// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Samples;

[Trait("Tier", "Functional")]
public sealed class VisitTrendTests
{
    [Fact]
    public async Task BothLanguagesMatchTheJointPredictionFromTheTrainingDays()
    {
        var lines = await SampleProgram.OutputAsync("VisitTrends.cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync("VisitTrends.fsx"));
        Assert.Equal(6, lines.Count(line => line.Length > 0));

        // The analytic posterior in samples/VisitTrends/README.md uses the four training pairs in each fold.
        // Their midpoints and half differences give independent information about the level and slope.
        double[] first = [-1.4, -1.8, -0.6, -0.5, 0.7, 0.9];
        double[] second = [0.4, -0.1, 0.6, 1.6, 1.5, 2.6];
        double[] centers = [5.5, 4.5, 3.5];
        const double variance = 0.36 + 0.5;
        const double levelVariance = 1 / (1 + 4 / variance);
        const double tolerance = 0.06;
        for (var i = 0; i < 6; i++)
        {
            var fold = i / 2;
            var fields = lines[i].Split('|', StringSplitOptions.TrimEntries);
            Assert.Equal($"Fold {10 * (fold + 1)}", fields[0]);
            Assert.Equal($"participant {i}", fields[1]);
            var sampled = SampleEstimate.Number(fields[2]);
            var level = 0.0;
            var precision = 1.0;
            var slope = 0.0;
            for (var j = 0; j < 6; j++)
            {
                if (j / 2 == fold)
                {
                    continue;
                }

                var time = j + 2 - centers[fold];
                var average = (first[j] + second[j]) / 2;
                level += levelVariance * average / variance;
                precision += time * time / variance + 2;
                slope += time * average / variance + second[j] - first[j];
            }

            slope /= precision;
            var a = i + 1 - centers[fold];
            var b = a + 2;
            var x = first[i] - level - a * slope;
            var y = second[i] - level - b * slope;
            var xx = 1.36 + levelVariance + a * a / precision;
            var yy = 1.36 + levelVariance + b * b / precision;
            var covariance = levelVariance + a * b / precision;
            var exact = LogDensity(covariance + 0.36);
            Assert.True(Math.Abs(exact - sampled) < tolerance, $"Seed {72110 + fold}, participant {i}, exact {exact}, sampled {sampled}.");
            if (i == 0)
            {
                // Even retaining the same population draw, separate intercepts give a different answer.
                Assert.True(Math.Abs(LogDensity(covariance) - sampled) > tolerance);
            }

            double LogDensity(double xy)
            {
                var determinant = xx * yy - xy * xy;
                var square = (yy * x * x + xx * y * y - 2 * xy * x * y) / determinant;
                return -Math.Log(2 * Math.PI) - 0.5 * (Math.Log(determinant) + square);
            }
        }
    }
}
