// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics.Tensors;
using System.Text.Json.Nodes;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;
using static Axiotypic.MachineLearning.Trees.BoostedTreesClassifierTests;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;
using static Axiotypic.MachineLearning.Trees.SavedCategorySplitTests;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Checks version 3 of the format, which holds a classifier. The tests of versions 1 and 2 cover the trees and the
/// categories, because all versions share their reader.</summary>
public sealed class SavedBoostedClassifierTests
{
    // Feature 0 has the categories 3, 7 and 40. The first tree sends 3 and 40 to the left. Its right side then sends 40 and the
    // missing values to the left, and the second tree splits feature 1 at 2.5.
    private const string Content = """
        {
            "format": "axiotypic.boosted-trees", "version": 3, "features": 2, "nodes": 8, "trees": 2, "start": -1.25,
            "labelRule": { "positiveLabel": 2, "negativeLabel": 7, "threshold": 0.5, "tieIsPositive": false },
            "categories": [{ "column": 0, "type": "int32", "comparer": "default", "keys": [3, 7, 40] }],
            "gains": { "array": "gains" }, "roots": { "array": "roots" }, "numbers": { "array": "numbers" },
            "children": { "array": "children" }, "columns": { "array": "columns" },
            "missingLeft": { "array": "missingLeft" }, "keysLeft": { "array": "keysLeft" }
        }
        """;

    private static readonly LabelRule s_rule = new(positiveLabel: 2, negativeLabel: 7, threshold: 0.3, tieIsPositive: false);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SavedArray[] Arrays =>
    [
        Vector("gains", 150.0, 8), Vector("roots", 0, 5), Vector("numbers", 0, -5, 0, 1, 2, 2.5, 0.25, 0.5),
        Vector("children", 1, 0, 3, 0, 0, 6, 0, 0), Vector("columns", 0, 0, 0, 0, 0, 1, 0, 0),
        Vector("missingLeft", false, false, true, false, false, true, false, false),
        Vector("keysLeft", true, false, true, false, false, true),
    ];

    // Categories 3 and 40 lead to -5. Category 7 goes right twice and gives 2. A missing or new one goes right, then left.
    private static Tensor<double> Query => Tensor.Create([3, 0, 40, 9, 7, 0, double.NaN, 0, 8, 9, 0, double.NaN], [6, 2]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFileOfVersionThreeKeepsItsMeaning(bool tieIsPositive)
    {
        var content = Content.Replace("\"tieIsPositive\": false", tieIsPositive ? "\"tieIsPositive\": true" : "\"tieIsPositive\": false",
            StringComparison.Ordinal);
        var model = Load("derived", content, Arrays);
        Assert.Equal(new LabelRule(2, 7, 0.5, tieIsPositive), model.LabelRule);
        Assert.Equal((2, -1.25, 2), (model.TreeCount, model.StartingLogOdds, model.FeatureCount));
        Assert.Equal([150, 8], model.TotalGains.ToArray());
        Assert.Equal([2, 1], model.SplitCounts.ToArray());
        Assert.Equal([3, 7, 40], Assert.Single(model.Categories).Codes);
        Assert.Equal(SavedTrainingData.Derived, model.TrainingData);
        Assert.Null(model.EarlyStopping);

        // The missing category and the last new one have even odds, so their probability ties with the threshold.
        Assert.Equal([-6, -5.75, 1, 0, 0.25, 0], model.PredictLogOdds(Query));
        var probabilities = model.PredictProbabilities(Query);
        Assert.Equal((0.5, 0.5), (probabilities[3], probabilities[5]));
        double tie = tieIsPositive ? 2 : 7;
        Assert.Equal([7, 7, 2, tie, 2, tie], model.PredictLabels(Query));
        Assert.Equal((2, 2), (model.CountNewCategories(Query).RowCount, model.CountNewCategories(Query).ByColumn[0]));

        // Saving gives the same fields, and the same arrays under the same names.
        var (manifest, _) = Parts(Save(model));
        Assert.Equal("derived", (string)manifest["trainingData"]!);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(content), manifest["content"]), manifest.ToJsonString());
        Assert.Equal(Save(model), Wrap("derived", manifest["content"]!.ToJsonString(), Arrays));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALoadedClassifierGivesTheSameBits(bool hasCategories)
    {
        var (x, targets) = hasCategories ? MakeCategories(1500) : MakeLabels(600, 4);
        var median = targets.Order().ElementAt(targets.Length / 2);
        double[] labels = [.. targets.Select(target => (hasCategories ? target > median : target == 1) ? 2.0 : 7)];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 8, minRowsPerLeaf: 5,
            categories: hasCategories ? new CategoryColumns([0, 2], minRows: 3, shrinkage: 1) : null);

        // The rule does not change the trees, so the first row ties with the threshold in the second fit.
        var threshold = Fit(s_rule).PredictProbabilities(x)[0];
        var model = Fit(new LabelRule(2, 7, threshold, tieIsPositive: false));
        var bytes = Save(model);
        var loaded = Load(bytes);
        Assert.Equal((model.TreeCount, model.StartingLogOdds), (loaded.TreeCount, loaded.StartingLogOdds));
        AssertSameBits(model.TotalGains.ToArray(), loaded.TotalGains.ToArray());
        AssertSameCategories(model.Categories, loaded.Categories);
        Assert.Equal(model.LabelRule, loaded.LabelRule);
        Assert.Equal(model.SplitCounts, loaded.SplitCounts);
        Assert.Equal(bytes, Save(loaded));

        // Multiplying the first column by 2 makes most of its categories new to the model.
        var width = model.FeatureCount;
        var changed = Tensor.Create([.. x.Select((value, i) => i % width == 0 ? 2 * value : value)], x.Lengths);
        foreach (var rows in new[] { x, changed })
        {
            AssertSameBits(model.PredictLogOdds(rows), loaded.PredictLogOdds(rows));
            AssertSameBits(model.PredictProbabilities(rows), loaded.PredictProbabilities(rows));
            Assert.Equal(model.PredictLabels(rows), loaded.PredictLabels(rows));
            AssertSameCounts(model.CountNewCategories(rows), loaded.CountNewCategories(rows));
        }

        // The test can fail. Early stopping dropped trees, some rows have no value, both labels occur and a row ties.
        var report = model.EarlyStopping!;
        Assert.InRange(model.TreeCount, 1, report.Scores[0].Count - 2);
        Assert.Null(loaded.EarlyStopping);
        Assert.Contains(x, double.IsNaN);
        Assert.Equal([2, 7], loaded.PredictLabels(x).Distinct().Order());
        Assert.Equal(7, loaded.PredictLabels(x)[0]);
        Assert.Equal(threshold, loaded.PredictProbabilities(x)[0]);
        Assert.Equal(hasCategories, loaded.CountNewCategories(changed).RowCount > 0);

        // Both kinds of classifier have version 3. Only one has fields for categories.
        var content = Parts(bytes).Manifest["content"]!.AsObject();
        Assert.Equal(3, (int)content["version"]!);
        Assert.Equal((hasCategories, hasCategories), (content.ContainsKey("categories"), content.ContainsKey("keysLeft")));

        BoostedTreesClassificationModel Fit(LabelRule rule) =>
            TreeClassifiers.BoostedTrees(300, 0.2, labelRule: rule, tree: tree, rowShare: 0.8)
                .StopEarly(Splits.StratifiedHoldout(0.25, labels), patience: 10)
                .Fit(x, labels, new FitOptions { Seed = 1465 }, Token);
    }

    [Fact]
    public void AClassifierWithoutSplitsKeepsItsCategories()
    {
        var tree = TreeRegressors.RegressionTree(maxLeaves: 1, categories: new CategoryColumns([0], minRows: 1, shrinkage: 1));
        var model = TreeClassifiers.BoostedTrees(3, labelRule: s_rule, tree: tree)
            .Fit(Column(3, 3, 7, 7), [2, 7, 7, 7], cancellationToken: Token);
        var bytes = Save(model);
        var (manifest, arrays) = Parts(bytes);
        var content = manifest["content"]!.AsObject();
        Assert.Equal((3, 3), ((int)content["trees"]!, (int)content["nodes"]!));
        Assert.True(content.ContainsKey("categories"));
        Assert.False(content.ContainsKey("keysLeft"));
        Assert.DoesNotContain("keysLeft", arrays.Keys);

        // Every row gets the same prediction, so only the counts show that the file kept the categories. A missing value is
        // not new.
        var loaded = Load(bytes);
        var rows = Column(3, 9, double.NaN);
        Assert.Equal([3, 7], Assert.Single(loaded.Categories).Codes);
        Assert.Equal(1, loaded.CountNewCategories(rows).RowCount);
        AssertSameCounts(model.CountNewCategories(rows), loaded.CountNewCategories(rows));
        AssertSameBits(model.PredictLogOdds(rows), loaded.PredictLogOdds(rows));
        Assert.Single(loaded.PredictLogOdds(rows).Distinct());
        Assert.Equal(bytes, Save(loaded));
    }

    [Fact]
    public void AClassifierWithoutTreesKeepsItsStartAndItsRule()
    {
        var never = new ValidationScore("never better", (_, _) => 1, BestScore.Smallest);
        var model = TreeClassifiers.BoostedTrees(5, labelRule: s_rule).StopEarly(Splits.FromAssignments([-1, -1, -1, 0, 0]), 1, [never])
            .Fit(Column(1, 2, 3, 4, 5), [2, 7, 7, 2, 7], cancellationToken: Token);
        Assert.Equal((0, SavedTrainingData.None), (model.TreeCount, model.TrainingData));
        var bytes = Save(model);
        Assert.Equal(["gains"], Parts(bytes).Arrays.Keys);
        Assert.Equal("none", (string)Parts(bytes).Manifest["trainingData"]!);
        var loaded = Load(bytes);

        // One of the three training rows is positive, which is above the threshold of 0.3.
        Assert.Equal(1.0 / 3, loaded.PredictProbabilities(Column(9))[0], 1e-15);
        Assert.Equal([2], loaded.PredictLabels(Column(9)));
        AssertSameBits([model.StartingLogOdds], [loaded.StartingLogOdds]);
    }

    [Fact]
    public void ASavedSelectionKeepsTheChosenThreshold()
    {
        var (x, targets) = MakeLabels(200, 3);
        double[] labels = [.. targets.Select(target => target == 1 ? 2.0 : 7)];
        var plan = TreeClassifiers.BoostedTrees(10, labelRule: s_rule, tree: TreeRegressors.RegressionTree(maxLeaves: 4));
        var search = new ThresholdSearch(ValidationScore.TotalCost(s_rule, 1, 4));
        var selected = Validation.SelectThreshold(plan, x, labels, Splits.StratifiedKFold(4, labels), search,
            new FitOptions { Seed = 1465 }, Token);
        Assert.NotEqual(s_rule, selected.LabelRule);
        using var stream = new MemoryStream();
        selected.Save(stream);
        var loaded = Load(stream.ToArray());
        Assert.Equal(selected.LabelRule, loaded.LabelRule);
        Assert.Equal(selected.PredictLabels(x), loaded.PredictLabels(x));
        AssertSameBits(selected.ProbabilityModel.PredictLogOdds(x), loaded.PredictLogOdds(x));

        // The model itself still has the rule of the plan.
        Assert.Equal(s_rule, Load(Save(selected.ProbabilityModel)).LabelRule);
    }

    [Fact]
    public void EachKindOfModelHasItsOwnMethod()
    {
        foreach (var regression in new[] { SavedBoostedTreesTests.LoadVersionOne(), LoadVersionTwo() })
        {
            using var file = new MemoryStream();
            regression.Save(file);
            CheckOtherMethod("BoostedTreesRegressionModel.Load", () => Load(file.ToArray()));
        }

        using var classifier = new MemoryStream(Wrap("derived", Content, Arrays));
        CheckOtherMethod("BoostedTreesClassificationModel.Load", () => BoostedTreesRegressionModel.Load(classifier));

        static void CheckOtherMethod(string method, Action load)
        {
            var error = Assert.Throws<FormatException>(load);
            Assert.StartsWith("UnsupportedContent. ", error.Message, StringComparison.Ordinal);
            Assert.Contains(method, error.Message, StringComparison.Ordinal);
        }
    }

    public static TheoryData<string, string, string> InvalidFields => new()
    {
        { "\"version\": 3", "\"version\": 4", "UnknownVersion" },
        { "\"version\": 3", "\"version\": 0", "UnknownVersion" },
        { "boosted-trees", "other-trees", "UnknownFormat" },
        { "\"labelRule\"", "\"rule\"", "MissingField" },
        { "\"start\": -1.25,", "\"start\": -1.25, \"loss\": 1,", "UnknownField" },
        { "\"start\": -1.25", "\"start\": \"-Infinity\"", "InvalidValue" },
        { "\"positiveLabel\": 2", "\"positiveLabel\": 7", "InvalidValue" }, // The labels would be equal.
        { "\"negativeLabel\": 7", "\"negativeLabel\": 2.0", "InvalidValue" },
        { "\"positiveLabel\": 2", "\"positiveLabel\": \"2\"", "InvalidValue" },
        { "\"positiveLabel\": 2", "\"positiveLabel\": 1e999", "InvalidValue" },
        { "\"positiveLabel\": 2,", "", "MissingField" },
        { "\"positiveLabel\": 2,", "\"positiveLabel\": 2, \"positiveLabel\": 2,", "RepeatedField" },
        { "\"positiveLabel\": 2,", "\"positiveLabel\": 2, \"thirdLabel\": 3,", "UnknownField" },
        { "\"threshold\": 0.5", "\"threshold\": 1.5", "InvalidValue" },
        { "\"threshold\": 0.5", "\"threshold\": -0.5", "InvalidValue" },
        { "\"tieIsPositive\": false", "\"tieIsPositive\": 0", "InvalidValue" },
        { ", \"tieIsPositive\": false", "", "MissingField" },
        { "\"column\": 0", "\"column\": 2", "InvalidValue" }, // There is no such feature.
        { "\"column\": 0", "\"column\": 1", "InvalidValue" }, // The number of the split on feature 1 is not 0.
        { "[3, 7, 40]", "[3, 3, 40]", "RepeatedKey" },
        { "[3, 7, 40]", "[3, 7]", "DimensionMismatch" }, // The splits tell three keys apart.
        { "[{ \"column\": 0, \"type\": \"int32\", \"comparer\": \"default\", \"keys\": [3, 7, 40] }]", "[]", "InvalidValue" },
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public void AnInvalidFieldIsRefused(string field, string change, string word)
    {
        Assert.Contains(field, Content, StringComparison.Ordinal);
        AssertWord(word, () => Load("derived", Content.Replace(field, change, StringComparison.Ordinal), Arrays));
    }

    [Fact]
    public void AClassifierOfNumbersHasNoSetsOfKeys()
    {
        // Without a column of categories, the splits on feature 0 have a cut at 0 and need no array of keys.
        var content = JsonNode.Parse(Content)!.AsObject();
        content.Remove("categories");
        AssertWord("InvalidValue", () => Load("derived", content.ToJsonString(), Arrays));
        content.Remove("keysLeft");
        var model = Load("derived", content.ToJsonString(), Arrays[..^1]);
        Assert.Empty(model.Categories);
        Assert.Equal([-6], model.PredictLogOdds(Tensor.Create([-1.0, 0], [1, 2])));
        Assert.True(JsonNode.DeepEquals(content, Parts(Save(model)).Manifest["content"]));
        AssertWord("InvalidValue", () => Load("none", Content, Arrays));
    }

    [Theory]
    [InlineData("features", 2)]
    [InlineData("nodes", 8)]
    [InlineData("trees", 2)]
    public void ALargeCountIsRefusedBeforeAnyArrayForIt(string name, int count)
    {
        Load("derived", Content, Arrays);
        foreach (var (large, word) in new[] { ("2147483591", "DimensionMismatch"), ("2147483647", "DimensionMismatch"), ("2147483648", "InvalidValue") })
        {
            var bytes = Wrap("derived", Content.Replace($"\"{name}\": {count}", $"\"{name}\": {large}", StringComparison.Ordinal), Arrays);
            var before = AllocationCounter.Start();
            var error = Record.Exception(() => Load(bytes));
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 1, 1_000_000);
            Assert.StartsWith(word + ". ", Assert.IsType<FormatException>(error).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LimitsApplyToBothDirections()
    {
        var model = Load("derived", Content, Arrays);
        foreach (var limits in new[] { new SavedFileLimits { MaxArrays = 5 }, new SavedFileLimits { MaxManifestBytes = 256 }, new SavedFileLimits { MaxFileBytes = 512 } })
        {
            using var output = new MemoryStream();
            Assert.StartsWith("LimitExceeded. ", Assert.Throws<NotSupportedException>(() => model.Save(output, limits)).Message,
                StringComparison.Ordinal);
            Assert.Equal(0, output.Length);
            using var input = new MemoryStream(Save(model));
            AssertWord("LimitExceeded", () => BoostedTreesClassificationModel.Load(input, limits));
        }

        Assert.Throws<ArgumentNullException>("destination", () => model.Save(null!));
        Assert.Throws<ArgumentNullException>("source", () => BoostedTreesClassificationModel.Load(null!));
    }

    [Fact]
    public void ChangedBytesGiveNoOtherException()
    {
        // Change random bytes of the manifest or of the arrays, then add a correct checksum.
        var random = new Philox(1465);
        var file = Wrap("derived", Content, Arrays);
        var arrays = file.Length - 32 - Arrays.Sum(array => array.Count * array.Type.Size);
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var bytes = file.ToArray();
            Change(bytes, round % 2 == 0 ? arrays : 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes), 1 + (round % 3), random);
            BoostedTreesClassificationModel loaded;
            try
            {
                loaded = Load(bytes);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            var error = Record.Exception(() => loaded.PredictLabels(Query));
            Assert.True(error is null or OverflowException, error?.ToString());
        }

        Assert.InRange(loads, 100, 2700);
    }

    private static byte[] Save(BoostedTreesClassificationModel model)
    {
        using var stream = new MemoryStream();
        model.Save(stream);
        return stream.ToArray();
    }

    private static BoostedTreesClassificationModel Load(string trainingData, string content, SavedArray[] arrays) =>
        Load(Wrap(trainingData, content, arrays));

    private static BoostedTreesClassificationModel Load(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return BoostedTreesClassificationModel.Load(stream);
    }
}
