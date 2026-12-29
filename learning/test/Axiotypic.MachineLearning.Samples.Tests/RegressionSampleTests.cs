// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Modeling.Reference;

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class RegressionSampleTests
{
    [Theory]
    [InlineData("RidgeRegression.cs")]
    [InlineData("RidgeRegression.fsx")]
    public async Task RidgeHalvesTheSlopeOfTheLeastSquaresLine(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.Equal(3, lines.Length);
        Check(lines[0], "Input scale", Math.Sqrt(2.0 / 3));
        Check(lines[1], "Least squares at 2", 6);
        Check(lines[2], "Ridge at 2", 4.5);
    }

    [Theory]
    [InlineData("GaussianProcess.cs")]
    [InlineData("GaussianProcess.fsx")]
    public async Task GaussianProcessMatchesTheMeanAndBothVariancesOfTheLinearModel(string sample)
    {
        var lines = await SampleProgram.OutputAsync(sample);
        Assert.Equal(3, lines.Length);
        Check(lines[0], "Mean at 2", GaussianExample.MeanAtTwo);
        Check(lines[1], "Latent variance", GaussianExample.MeanVarianceAtTwo);
        Check(lines[2], "Observation variance", GaussianExample.ObservationVarianceAtTwo);
    }

    [Theory]
    [InlineData("SavedPipeline.cs", "SavedPipeline.fsx")]
    [InlineData("SavedPipeline.fsx", "SavedPipeline.cs")]
    public async Task BothLanguagesExchangeTheTrainingScaleAndTheRidgePredictor(string writer, string reader)
    {
        var inMemory = await SampleProgram.OutputAsync(writer);
        Assert.Equal(2, inMemory.Length);
        Check(inMemory[0], "Input scale", Math.Sqrt(2.0 / 3));
        Check(inMemory[1], "Ridge at 2", 4.5);

        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, "ridge.pipeline");
            var limit = SampleProgram.DefaultLimit;
            var original = await SampleProgram.RunSampleAsync(writer, limit, "save", path);
            original.EnsureSuccess();
            var reloaded = await SampleProgram.RunSampleAsync(reader, limit, "load", path);
            reloaded.EnsureSuccess();

            // The programs print round-trip values so even a one-bit change survives formatting.
            Assert.Equal(inMemory, original.StandardOutput.Split('\n'));
            Assert.Equal(original.StandardOutput, reloaded.StandardOutput);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void Check(string line, string name, double expected)
    {
        var prefix = name + " = ";
        Assert.StartsWith(prefix, line, StringComparison.Ordinal);
        var value = double.Parse(line.AsSpan(prefix.Length), CultureInfo.InvariantCulture);
        Assert.Equal(expected, value, tolerance: 2e-14);
    }
}
