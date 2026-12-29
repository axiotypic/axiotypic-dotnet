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
            "Leaves 2",
            "Input 1 predicts 0",
            "Input 2.5 predicts 0",
            "Input 4 predicts 10",
            "Missing input predicts 10"
        ], await BothLanguagesAsync("RegressionTree"));
    }

    [Fact]
    public async Task EachTreeCorrectsHalfTheRemainingError()
    {
        Assert.Equal([
            "Starting value 5",
            "Input 1 after one tree 2.5, after two trees 1.25",
            "Input 2 after one tree 2.5, after two trees 1.25",
            "Input 3 after one tree 7.5, after two trees 8.75",
            "Input 4 after one tree 7.5, after two trees 8.75"
        ], await BothLanguagesAsync("BoostedTrees"));
    }

    [Fact]
    public async Task TreeShapExplainsTheDifferenceFromTheMeanOfTheFourPredictions()
    {
        Assert.Equal([
            "Reference mean 5",
            "Input 1 contributes -3.75, prediction 1.25",
            "Input 4 contributes +3.75, prediction 8.75"
        ], await BothLanguagesAsync("TreeShap"));
    }

    [Theory]
    [InlineData("SavedTrees.cs", "SavedTrees.fsx")]
    [InlineData("SavedTrees.fsx", "SavedTrees.cs")]
    public async Task BothLanguagesExchangeTheModelAndMatchTheInMemoryPredictions(string writer, string reader)
    {
        var expected = await SampleProgram.OutputAsync(writer);
        Assert.Equal([
            "Trees 2",
            "Input 1.5 predicts 1.25",
            "Input 2.5 predicts 1.25",
            "Input 3.5 predicts 8.75"
        ], expected);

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

    private static async Task<string[]> BothLanguagesAsync(string name)
    {
        var lines = await SampleProgram.OutputAsync(name + ".cs");
        Assert.Equal(lines, await SampleProgram.OutputAsync(name + ".fsx"));
        return lines;
    }
}
