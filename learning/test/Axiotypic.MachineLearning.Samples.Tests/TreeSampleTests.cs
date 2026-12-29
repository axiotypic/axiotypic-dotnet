// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Samples;

[Trait("Tier", "Functional")]
public sealed class TreeSampleTests
{
    [Fact]
    public async Task OneTreeSendsTheCutToTheLeftAndMissingInputsToTheRight()
    {
        Assert.Equal([
            "The tree has 2 leaves.",
            "Input | Prediction",
            "1 | 0",
            "2.5 | 0",
            "4 | 10",
            "NaN | 10"
        ], await SampleOutput.BothLanguagesAsync("RegressionTree"));
    }

    [Fact]
    public async Task EachTreeCorrectsHalfTheRemainingError()
    {
        Assert.Equal([
            "The starting value is 5.",
            "Input | After one tree | After two trees",
            "1 | 2.5 | 1.25",
            "2 | 2.5 | 1.25",
            "3 | 7.5 | 8.75",
            "4 | 7.5 | 8.75"
        ], await SampleOutput.BothLanguagesAsync("BoostedTrees"));
    }

    [Fact]
    public async Task TreeShapExplainsTheDifferenceFromTheMeanOfTheFourPredictions()
    {
        Assert.Equal([
            "The reference mean is 5.",
            "Input | Contribution | Prediction",
            "1 | -3.75 | 1.25",
            "4 | +3.75 | 8.75"
        ], await SampleOutput.BothLanguagesAsync("TreeShap"));
    }

    [Theory]
    [InlineData("SavedTrees.cs", "SavedTrees.fsx")]
    [InlineData("SavedTrees.fsx", "SavedTrees.cs")]
    public async Task BothLanguagesExchangeTheModelAndMatchTheInMemoryPredictions(string writer, string reader)
    {
        var expected = await SampleProgram.OutputAsync(writer);
        Assert.Equal([
            "The model has 2 trees.",
            "Input | Prediction",
            "1.5 | 1.25",
            "2.5 | 1.25",
            "3.5 | 8.75"
        ], SampleOutput.Rows(expected));

        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, "model.trees");
            var limit = SampleProgram.DefaultLimit;
            var original = await SampleProgram.RunSampleAsync(writer, limit, "save", path);
            original.EnsureSuccess();
            var reloaded = await SampleProgram.RunSampleAsync(reader, limit, "load", path);
            reloaded.EnsureSuccess();

            Assert.Equal(expected, original.StandardOutput.Split('\n'));
            Assert.Equal(original.StandardOutput, reloaded.StandardOutput);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
