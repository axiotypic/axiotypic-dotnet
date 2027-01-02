// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics.Tensors;
using System.Text.Json.Nodes;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class SavedBoostedTreesTests
{
    // Two trees on two features. The first splits on feature 1 at 2.5, and then its right side on feature 0 at 0.
    // The second is one leaf.
    private const string Content = """
        {
            "format": "axiotypic.boosted-trees", "version": 1, "features": 2, "nodes": 6, "trees": 2, "start": 5,
            "gains": { "array": "gains" }, "roots": { "array": "roots" }, "numbers": { "array": "numbers" },
            "children": { "array": "children" }, "columns": { "array": "columns" },
            "missingLeft": { "array": "missingLeft" }
        }
        """;

    private const string NoTrees = """
        {
            "format": "axiotypic.boosted-trees", "version": 1, "features": 2, "nodes": 0, "trees": 0, "start": 5,
            "gains": { "array": "gains" }
        }
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SavedArray[] Arrays =>
    [
        Vector("gains", 1.5, 100), Vector("roots", 0, 5), Vector("numbers", 2.5, -5, 0, 1, 2, 0.25),
        Vector("children", 1, 0, 3, 0, 0, 0), Vector("columns", 1, 0, 0, 0, 0, 0),
        Vector("missingLeft", true, false, false, false, false, false),
    ];

    [Theory]
    [MemberData(nameof(BoostedTreesTests.Losses), MemberType = typeof(BoostedTreesTests))]
    public void ALoadedModelGivesTheSameBits(string name)
    {
        var (x, y) = MakeData(300, 5);
        var plan = TreeRegressors.BoostedTrees(25, 0.17, Loss(name), rowShare: 0.8, columnShare: 0.8);
        var model = plan.StopEarly(Splits.Holdout(0.2)).Fit(x, y, cancellationToken: Token);
        var bytes = Save(model);
        using var stream = new MemoryStream(bytes);
        var loaded = BoostedTreesRegressionModel.Load(stream);
        AssertSameModel(model, loaded);
        AssertSameBits(model.Predict(x), loaded.Predict(x));
        Assert.Equal(model.SplitCounts.ToArray(), loaded.SplitCounts.ToArray());
        Assert.Equal(5, loaded.FeatureCount);
        Assert.NotNull(model.EarlyStopping);
        Assert.Null(loaded.EarlyStopping);
        Assert.Equal(SavedTrainingData.Derived, loaded.TrainingData);
        Assert.Equal(bytes, Save(loaded));
    }

    internal static BoostedTreesRegressionModel LoadVersionOne() => Load("derived", Content, Arrays);

    [Fact]
    public void TheStartOfAFileSaysWhatItHolds()
    {
        var bytes = Wrap("derived", Content, Arrays);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.boosted-trees", 1, SavedTrainingData.Derived, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Fact]
    public void APipelineCannotSaveTreesThatCanBeSavedAlone()
    {
        // One step in the targets gives the trees a split. A standardizer accepts no missing values, unlike the trees.
        double[] x = [.. Enumerable.Range(0, 50)];
        double[] y = [.. x.Select(value => value < 25 ? 0d : 1)];
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(TreeRegressors.BoostedTrees(4, 0.5))
            .Fit(Tensor.Create(x, [x.Length, 1]), y, cancellationToken: Token);
        using var stream = new MemoryStream(Save(pipeline.Model));
        Assert.Equal(SavedTrainingData.Derived, SavedFileInfo.Read(stream).TrainingData);
        AssertHasNoSavedForm(pipeline.TryGetSavedTrainingData);
        Assert.Throws<NotSupportedException>(() => pipeline.TrainingData);
    }

    [Fact]
    public void AFileOfVersionOneKeepsItsMeaning()
    {
        var model = LoadVersionOne();
        Assert.Equal(2, model.TreeCount);
        Assert.Equal([1.5, 100], model.TotalGains.ToArray());
        Assert.Equal([1, 1], model.SplitCounts.ToArray());
        var x = Tensor.Create(
            [9, 2.5, 0, 3, 0.5, 3, double.NaN, 3, 9, double.NaN], [5, 2]);
        Assert.Equal([0.25, 6.25, 7.25, 7.25, 0.25], model.Predict(x));

        // Saving gives the same arrays under the same names.
        var (manifest, arrays) = Parts(Save(model));
        Assert.Equal("derived", (string)manifest["trainingData"]!);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Content), manifest["content"]), manifest.ToJsonString());
        Assert.Equal(["children", "columns", "gains", "missingLeft", "numbers", "roots"], arrays.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Save(model), Wrap("derived", manifest["content"]!.ToJsonString(), Arrays));
    }

    [Fact]
    public void AModelWithoutTreesKeepsOnlyItsStartingValue()
    {
        var (x, y) = MakeData(40, 2);
        var model = TreeRegressors.BoostedTrees()
            .StopEarly(Splits.Holdout(0.2), 1, [new("loss", (_, _) => 0, BestScore.Smallest)])
            .Fit(x, y, cancellationToken: Token);
        Assert.Equal(SavedTrainingData.None, model.TrainingData);
        var (manifest, arrays) = Parts(Save(model));
        Assert.Equal("none", (string)manifest["trainingData"]!);
        Assert.Equal(["gains"], arrays.Keys);
        using var stream = new MemoryStream(Save(model));
        AssertSameBits(model.Predict(x), BoostedTreesRegressionModel.Load(stream).Predict(x));
        Assert.Equal([5.0], Load("none", NoTrees, [Vector("gains", 0.0, 0)]).Predict(
            Tensor.Create([1.0, 2], [1, 2])));
    }

    [Fact]
    public void AGainCanBeInfinite()
    {
        var arrays = Arrays;
        arrays[0] = Vector("gains", 0, double.PositiveInfinity);
        Assert.Equal([0, double.PositiveInfinity], Load("derived", Content, arrays).TotalGains.ToArray());
    }

    public static TheoryData<string, string, string> InvalidFields => new()
    {
        { "\"version\": 1", "\"version\": 4", "UnknownVersion" },
        { "\"version\": 1", "\"version\": 3", "UnsupportedContent" }, // Version 3 holds a classifier.
        { "\"version\": 1", "\"version\": 2", "MissingField" }, // Version 2 always has categories.
        { "boosted-trees", "other-trees", "UnknownFormat" },
        { "\"features\": 2", "\"features\": 0", "InvalidValue" },
        { "\"features\": 2", "\"features\": 3", "DimensionMismatch" },
        { "\"nodes\": 6", "\"nodes\": -1", "InvalidValue" },
        { "\"nodes\": 6", "\"nodes\": 0", "DimensionMismatch" },
        { "\"nodes\": 6", "\"nodes\": 7", "DimensionMismatch" },
        { "\"trees\": 2", "\"trees\": 0", "DimensionMismatch" },
        { "\"trees\": 2", "\"trees\": 1", "DimensionMismatch" },
        { "\"start\": 5", "\"start\": \"NaN\"", "InvalidValue" },
        { "\"start\": 5", "\"start\": 5, \"loss\": 1", "UnknownField" },
        { "\"start\": 5,", "", "MissingField" },
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public void AnInvalidFieldIsRefused(string field, string change, string word)
    {
        Assert.Contains(field, Content, StringComparison.Ordinal);
        AssertWord(word, () => Load("derived", Content.Replace(field, change, StringComparison.Ordinal), Arrays));
    }

    public static TheoryData<string, double[]> InvalidArrays => new()
    {
        { "gains", [-1, 100] },
        { "gains", [double.NaN, 100] },
        { "gains", [1, 2, 3] },
        { "numbers", [2.5, -5, 0, 1, double.NaN, 0.25] },
        { "numbers", [double.PositiveInfinity, -5, 0, 1, 2, 0.25] },
        { "roots", [1, 5] },
        { "roots", [0, 0] },
        { "roots", [0, 6] },
        { "roots", [0, -5] },
        { "children", [1, 0, 0, 0, 0, 0] }, // Nodes 3 and 4 would have no parent.
        { "children", [1, 0, 1, 0, 0, 0] }, // Node 2 would be its own ancestor.
        { "children", [1, 3, 3, 0, 0, 0] }, // Nodes 3 and 4 would have two parents.
        { "children", [1, 0, 4, 0, 0, 0] }, // A child would be in the second tree.
        { "children", [1, 0, 3, 0, 0, 6] },
        { "children", [-1, 0, 3, 0, 0, 0] },
        { "children", [1, 0, int.MaxValue, 0, 0, 0] },
        { "columns", [2, 0, 0, 0, 0, 0] },
        { "columns", [-1, 0, 0, 0, 0, 0] },
        { "columns", [1, 1, 0, 0, 0, 0] }, // A leaf has no column.
        { "missingLeft", [1, 0, 0, 1, 0, 0] },
    };

    [Theory]
    [MemberData(nameof(InvalidArrays))]
    public void AnInvalidArrayIsRefused(string name, double[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var arrays = Arrays;
        arrays[Array.FindIndex(arrays, array => array.Name == name)] = name switch
        {
            "gains" or "numbers" => Vector(name, values),
            "missingLeft" => Vector(name, Array.ConvertAll(values, value => value != 0)),
            _ => Vector(name, Array.ConvertAll(values, value => (int)value)),
        };
        var error = Assert.Throws<FormatException>(() => Load("derived", Content, arrays));

        // The message says where the fault is.
        Assert.Contains(name, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANodeCannotLeadToAnotherTree()
    {
        // The trees have nodes 0 to 2, 3 to 4, and 5. Node 1 leads to the second tree, whose nodes would all be in use.
        var arrays = Arrays;
        arrays[1] = Vector("roots", 0, 3, 5);
        arrays[3] = Vector("children", 1, 3, 0, 0, 0, 0);
        AssertWord("InvalidValue", () =>
            Load("derived", Content.Replace("\"trees\": 2", "\"trees\": 3", StringComparison.Ordinal), arrays));
    }

    [Fact]
    public void TheFileMustStateWhatItKeepsFromTraining()
    {
        AssertWord("InvalidValue", () => Load("none", Content, Arrays));
        AssertWord("InvalidValue", () => Load("rows", Content, Arrays));
        AssertWord("InvalidValue", () => Load("derived", NoTrees, [Vector("gains", 0.0, 0)]));

        // A model without trees must not carry arrays that nothing reads.
        AssertWord("InvalidValue", () => Load("none",
            NoTrees.Replace("\"gains\": {", "\"roots\": { \"array\": \"roots\" }, \"gains\": {", StringComparison.Ordinal),
            [Vector("gains", 0.0, 0), Vector("roots", 0)]));
    }

    [Fact]
    public void LimitsApplyToBothDirections()
    {
        var model = LoadVersionOne();
        var limits = new SavedFileLimits { MaxArrays = 5 };
        using var output = new MemoryStream();
        Assert.Throws<NotSupportedException>(() => model.Save(output, limits));
        Assert.Equal(0, output.Length);
        using var input = new MemoryStream(Save(model));
        Assert.Throws<FormatException>(() => BoostedTreesRegressionModel.Load(input, limits));
        Assert.Throws<ArgumentNullException>(() => model.Save(null!));
        Assert.Throws<ArgumentNullException>(() => BoostedTreesRegressionModel.Load(null!));
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedNumbersGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the manifest or of the arrays, then add a correct checksum. A changed link between nodes
        // must neither leave the tree nor make a prediction go around in a circle.
        var random = new Philox(seed);
        var (x, y) = MakeData(300, 3);
        byte[][] files =
        [
            Save(LoadVersionOne()),
            Save(TreeRegressors.BoostedTrees(4, 0.5).Fit(x, y, cancellationToken: Token)),
        ];
        int[] sizes = [.. files.Select(file => Parts(file).Arrays.Values.Sum(array => array.Count * array.Type.Size))];
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var bytes = files[round % 2].ToArray();
            var arrays = bytes.Length - 32 - sizes[round % 2];
            var start = random.NextDouble() < 0.5 ? arrays : 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
            Change(bytes, start, 1 + (round % 3), random);
            BoostedTreesRegressionModel loaded;
            try
            {
                using var stream = new MemoryStream(bytes);
                loaded = BoostedTreesRegressionModel.Load(stream);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            var query = Tensor.Create<double>([.. Enumerable.Range(0, 2 * loaded.FeatureCount)
                .Select(i => i < loaded.FeatureCount ? double.NaN : (i % 2 == 0 ? 1e200 : -3))], [2, loaded.FeatureCount]);
            var error = Record.Exception(() => loaded.Predict(query));
            Assert.True(error is null or OverflowException, error?.ToString());
        }

        Assert.InRange(loads, 300, 2500);
    }

    private static byte[] Save(BoostedTreesRegressionModel model)
    {
        using var stream = new MemoryStream();
        model.Save(stream);
        return stream.ToArray();
    }

    private static BoostedTreesRegressionModel Load(string trainingData, string content, SavedArray[] arrays)
    {
        using var stream = new MemoryStream(Wrap(trainingData, content, arrays));
        return BoostedTreesRegressionModel.Load(stream);
    }
}
