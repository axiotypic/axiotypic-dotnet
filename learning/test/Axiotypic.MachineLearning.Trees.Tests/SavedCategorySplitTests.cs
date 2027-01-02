// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics.Tensors;
using System.Text.Json.Nodes;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;
using static Axiotypic.MachineLearning.Trees.BoostedTreesTests;

namespace Axiotypic.MachineLearning.Trees;

public sealed class SavedCategorySplitTests
{
    // Feature 0 has the categories 3, 7 and 40, and feature 2 has two that no tree uses. The first tree sends 3 and 40 to the
    // left. Its right side then sends 40 and the missing values to the left, and the second tree splits on a number.
    private const string Content = """
        {
            "format": "axiotypic.boosted-trees", "version": 2, "features": 3, "nodes": 8, "trees": 2, "start": 5,
            "categories": [
                { "column": 0, "type": "int32", "comparer": "default", "keys": [3, 7, 40] },
                { "column": 2, "type": "int32", "comparer": "default", "keys": [0, 2147483647] }
            ],
            "gains": { "array": "gains" }, "roots": { "array": "roots" }, "numbers": { "array": "numbers" },
            "children": { "array": "children" }, "columns": { "array": "columns" },
            "missingLeft": { "array": "missingLeft" }, "keysLeft": { "array": "keysLeft" }
        }
        """;

    private const string NoTrees = """
        {
            "format": "axiotypic.boosted-trees", "version": 2, "features": 2, "nodes": 0, "trees": 0, "start": 5,
            "categories": [{ "column": 1, "type": "int32", "comparer": "default", "keys": [] }],
            "gains": { "array": "gains" }
        }
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SavedArray[] Arrays =>
    [
        Vector("gains", 150.0, 8, 0), Vector("roots", 0, 5), Vector("numbers", 0, -5, 0, 1, 2, 2.5, 0.25, 0.5),
        Vector("children", 1, 0, 3, 0, 0, 6, 0, 0), Vector("columns", 0, 0, 0, 0, 0, 1, 0, 0),
        Vector("missingLeft", false, false, true, false, false, true, false, false),
        Vector("keysLeft", true, false, true, false, false, true),
    ];

    [Theory]
    [MemberData(nameof(BoostedTreesTests.Losses), MemberType = typeof(BoostedTreesTests))]
    public void ALoadedModelTreatsEveryKindOfCategoryTheSame(string name)
    {
        const int Rows = 1500;
        var (x, y) = MakeCategories(Rows);
        var tree = TreeRegressors.RegressionTree(maxLeaves: 12, categories: new CategoryColumns([2, 0], minRows: 3, shrinkage: 1));
        var plan = TreeRegressors.BoostedTrees(25, 0.17, Loss(name), tree, rowShare: 0.8, columnShare: 0.8);
        var model = plan.StopEarly(Splits.Holdout(0.1)).Fit(x, y, cancellationToken: Token);
        var bytes = Save(model);
        var loaded = Load(bytes);

        // Every known category, and numbers around them that are new. The last two columns take a few values each.
        var pooled = model.Categories[0].PooledCodes;
        Assert.True(pooled.Count > 5);
        double[] first = [.. model.Categories[0].Codes, double.NaN, .. model.Categories[0].Codes.Select(code => code + 1.0), int.MaxValue];
        double[] second = [double.NaN, 0, 1, 2, 3, 4, 5, 6];
        var query = Tensor.Create<double>([.. from a in first from b in second from c in (double[])[double.NaN, 0.1, 0.9]
                                              select (double[])[a, c, b] into row from value in row select value],
            [first.Length * second.Length * 3, 3]);
        var predictions = model.Predict(query);
        AssertSameBits(predictions, loaded.Predict(query));
        AssertSameBits(model.Predict(x), loaded.Predict(x));
        AssertSameCounts(model.CountNewCategories(query), loaded.CountNewCategories(query));
        AssertSameCounts(model.CountNewCategories(x), loaded.CountNewCategories(x));
        AssertSameCategories(model.Categories, loaded.Categories);
        AssertSameBits(model.TotalGains.ToArray(), loaded.TotalGains.ToArray());
        Assert.Equal(model.SplitCounts.ToArray(), loaded.SplitCounts.ToArray());
        Assert.Equal((model.TreeCount, model.StartingValue), (loaded.TreeCount, loaded.StartingValue));
        Assert.Equal(SavedTrainingData.Derived, loaded.TrainingData);
        Assert.Null(loaded.EarlyStopping);
        Assert.Equal(bytes, Save(loaded));

        // The test can fail. The trees split on both columns, send missing values each way and tell many categories apart.
        Assert.True(model.SplitCounts[0] > 0 && model.SplitCounts[2] > 0);
        Assert.Equal([false, true], model.Nodes.ToArray().Where(node => node.Set > 0).Select(node => node.MissingLeft).Distinct().Order());
        Assert.True(predictions.Distinct().Count() > 50);
        Assert.True(model.CountNewCategories(query).RowCount > 0);
    }

    internal static BoostedTreesRegressionModel LoadVersionTwo() => Load("derived", Content, Arrays);

    [Fact]
    public void AFileOfVersionTwoKeepsItsMeaning()
    {
        var model = LoadVersionTwo();
        Assert.Equal([0, 2], model.Categories.Select(column => column.Column));
        Assert.Equal([3, 7, 40], model.Categories[0].Codes);
        Assert.Equal([0, int.MaxValue], model.Categories[1].Codes);
        Assert.Equal([2, 1, 0], model.SplitCounts.ToArray());

        // Categories 3 and 40 lead to -5. Category 7 goes right twice and gives 2. A missing or new one goes right, then left.
        var x = Tensor.Create(
            [3, 0, 0, 40, 9, 0, 7, 0, 0, double.NaN, 0, double.NaN, 8, 9, 1, 0, double.NaN, int.MaxValue], [6, 3]);
        Assert.Equal([0.25, 0.5, 7.25, 6.25, 6.5, 6.25], model.Predict(x));
        var counts = model.CountNewCategories(x);
        Assert.Equal(2, counts.RowCount);
        Assert.Equal([2, 0, 1], counts.ByColumn);

        // Saving gives the same fields, and the same arrays under the same names.
        var (manifest, _) = Parts(Save(model));
        Assert.Equal("derived", (string)manifest["trainingData"]!);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Content), manifest["content"]), manifest.ToJsonString());
        Assert.Equal(Save(model), Wrap("derived", manifest["content"]!.ToJsonString(), Arrays));
    }

    [Fact]
    public void AFileCanPoolCategories()
    {
        // The keys are 0, 10, 20 and so on up to 2,550. The first and the last are pooled. The split sends 10 to the left.
        var content = Pool([.. Enumerable.Range(1, 254)]);
        var arrays = PoolArrays();
        var model = Load("derived", content, arrays);
        var categories = Assert.Single(model.Categories);
        Assert.Equal(256, categories.Codes.Count);
        Assert.Equal([0, 2550], categories.PooledCodes);
        var x = Column(10, 20, 2540, 0, 2550, double.NaN, 5);
        Assert.Equal([1.0, 2, 2, 2, 2, 2, 2], model.Predict(x));
        Assert.Equal(1, model.CountNewCategories(x).RowCount);

        // The other direction for missing values takes the pooled and the new keys along.
        arrays[^2] = Vector("missingLeft", true, false, false);
        Assert.Equal([1.0, 2, 2, 1, 1, 1, 1], Load("derived", content, arrays).Predict(x));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(content), Parts(Save(model)).Manifest["content"]));
    }

    [Fact]
    public void AnInvalidListOfKeptKeysIsRefused()
    {
        Check("DimensionMismatch", [.. Enumerable.Range(0, 253)]);
        Check("DimensionMismatch", [.. Enumerable.Range(0, 255)]);
        Check("InvalidValue", [.. Enumerable.Range(0, 253), 256]); // There are 256 keys, so the last position is 255.
        Check("InvalidValue", [-1, .. Enumerable.Range(0, 253)]);
        Check("InvalidValue", [1, 0, .. Enumerable.Range(2, 252)]);
        Check("RepeatedKey", [0, 0, .. Enumerable.Range(1, 252)]);

        // More than 254 keys need the list.
        var node = JsonNode.Parse(Pool([.. Enumerable.Range(0, 254)]))!;
        node["categories"]![0]!.AsObject().Remove("kept");
        AssertWord("MissingField", () => Load("derived", node.ToJsonString(), PoolArrays()));

        static void Check(string word, int[] kept) => AssertWord(word, () => Load("derived", Pool(kept), PoolArrays()));
    }

    [Fact]
    public void AModelKeepsItsCategoriesWithoutASplitOnThem()
    {
        // A column where every value is missing, and one whose categories are all alike. Neither gets a split.
        double[] values = [.. Enumerable.Range(0, 40).SelectMany(row => (double[])[double.NaN, row % 2, row])];
        var x = Tensor.Create(values, [40, 3]);
        double[] y = [.. Enumerable.Range(0, 40).Select(row => row < 20 ? 0.0 : 1)];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: new CategoryColumns([0, 1]));
        var query = Tensor.Create([4.0, 5, 6, double.NaN, 1, 30], [2, 3]);

        var trees = TreeRegressors.BoostedTrees(3, tree: tree).Fit(x, y, cancellationToken: Token);
        Assert.Equal([0, 0, 3], trees.SplitCounts.ToArray());
        Check(trees, SavedTrainingData.Derived);
        Assert.DoesNotContain("keysLeft", Parts(Save(trees)).Arrays.Keys);

        var none = TreeRegressors.BoostedTrees(tree: tree)
            .StopEarly(Splits.Holdout(0.2), 1, [new("loss", (_, _) => 0, BestScore.Smallest)])
            .Fit(x, y, cancellationToken: Token);
        Assert.Equal(0, none.TreeCount);
        Check(none, SavedTrainingData.None);
        Assert.Equal(["gains"], Parts(Save(none)).Arrays.Keys);

        // An empty list of columns marks nothing, so the file is one that older code can read.
        var numeric = TreeRegressors.BoostedTrees(3, tree: TreeRegressors.RegressionTree(maxLeaves: 2,
            categories: new CategoryColumns([]))).Fit(x, y, cancellationToken: Token);
        Assert.Equal(1, (int)Parts(Save(numeric)).Manifest["content"]!["version"]!);

        void Check(BoostedTreesRegressionModel model, SavedTrainingData trainingData)
        {
            var loaded = Load(Save(model));
            Assert.Empty(loaded.Categories[0].Codes);
            AssertSameCategories(model.Categories, loaded.Categories);
            AssertSameBits(model.Predict(query), loaded.Predict(query));
            AssertSameCounts(model.CountNewCategories(query), loaded.CountNewCategories(query));
            Assert.Equal([1, 1, 0], loaded.CountNewCategories(query).ByColumn);
            Assert.Equal(trainingData, loaded.TrainingData);

            // The model still refuses a value that is not a category.
            Assert.Throws<ArgumentException>(() => loaded.Predict(Tensor.Create([1.5, 0, 0], [1, 3])));
        }
    }

    [Fact]
    public void ALoadedModelIsNotExplainedAsNumbers()
    {
        var model = LoadVersionTwo();
        var x = Tensor.Create([3.0, 0, 0, 7, 9, 0], [2, 3]);
        Assert.Contains("categories", Assert.Throws<NotSupportedException>(() => TreeShap.Exact(model, x, x,
            cancellationToken: Token)).Message, StringComparison.Ordinal);
        Assert.Equal(2, Shap.Exact(model, x, x, cancellationToken: Token).Predictions.Length);
    }

    public static TheoryData<string, string, string> InvalidFields => new()
    {
        { "\"version\": 2", "\"version\": 4", "UnknownVersion" },
        { "\"version\": 2", "\"version\": 3", "UnsupportedContent" }, // Version 3 holds a classifier.
        { "\"version\": 2", "\"version\": 1", "UnknownField" }, // Version 1 has no categories.
        { "\"categories\": [", "\"others\": [", "UnknownField" },
        { "\"column\": 0", "\"column\": -1", "InvalidValue" },
        { "\"column\": 0", "\"column\": 2", "InvalidValue" }, // The column occurs twice.
        { "\"column\": 2", "\"column\": 3", "InvalidValue" }, // There is no such feature.
        { "\"column\": 2", "\"column\": 0", "InvalidValue" },
        { "\"column\": 0,", "", "MissingField" },
        { "\"column\": 0,", "\"column\": 0, \"column\": 0,", "RepeatedField" },
        { "\"column\": 0,", "\"column\": 0, \"name\": \"site\",", "UnknownField" },
        { "\"column\": 0", "\"column\": 1", "InvalidValue" }, // The number of the split on feature 1 is not 0.
        { "\"column\": 0, \"type\": \"int32\"", "\"column\": 0, \"type\": \"int64\"", "UnknownType" },
        { "\"column\": 0, \"type\": \"int32\"", "\"column\": 0, \"type\": \"Int32\"", "UnknownType" },
        { "\"default\", \"keys\": [3", "\"ordinal\", \"keys\": [3", "UnsupportedComparer" },
        { "[3, 7, 40]", "[3, 3, 40]", "RepeatedKey" },
        { "[3, 7, 40]", "[3, 40, 7]", "InvalidValue" },
        { "[3, 7, 40]", "[-3, 7, 40]", "InvalidValue" },
        { "[3, 7, 40]", "[3, 7, 2147483648]", "InvalidValue" },
        { "[3, 7, 40]", "[3, 7, 40.0]", "InvalidValue" },
        { "[3, 7, 40]", "[3, 7, 4e1]", "InvalidValue" },
        { "[3, 7, 40]", "[3, 7, \"40\"]", "InvalidValue" },
        { "[3, 7, 40]", "[3, 7, null]", "InvalidValue" },
        { "[3, 7, 40]", "[3, 7]", "DimensionMismatch" },
        { "[3, 7, 40]", "[3, 7, 40, 41]", "DimensionMismatch" },
        { "[3, 7, 40]", "[]", "InvalidValue" }, // The trees split on this column.
        { "[3, 7, 40]", "{}", "InvalidValue" },
        { "[3, 7, 40]", "[3, 7, 40], \"kept\": [0, 1, 2]", "InvalidValue" }, // A short list has no pool.
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public void AnInvalidFieldIsRefused(string field, string change, string word)
    {
        Assert.Contains(field, Content, StringComparison.Ordinal);
        AssertWord(word, () => Load("derived", Content.Replace(field, change, StringComparison.Ordinal), Arrays));
    }

    [Fact]
    public void AnInvalidListOfColumnsIsRefused()
    {
        foreach (var (value, word) in new[] { ("[]", "InvalidValue"), ("{}", "InvalidValue"), ("null", "InvalidValue"), ("[1]", "InvalidValue") })
        {
            var node = JsonNode.Parse(Content)!;
            node["categories"] = JsonNode.Parse(value);
            AssertWord(word, () => Load("derived", node.ToJsonString(), Arrays));
        }

        var missing = JsonNode.Parse(Content)!.AsObject();
        missing.Remove("categories");
        AssertWord("MissingField", () => Load("derived", missing.ToJsonString(), Arrays));
    }

    [Fact]
    public void AnInvalidSplitIsRefused()
    {
        // A set of keys that is too short or too long, and one with no split to use it.
        CheckArray("DimensionMismatch", Vector("keysLeft", true, false, true, false, false));
        CheckArray("DimensionMismatch", Vector("keysLeft", true, false, true, false, false, true, true));
        CheckArray("UnknownType", Vector("keysLeft", 1, 0, 1, 0, 0, 1));

        // A split on categories has no cut.
        CheckArray("InvalidValue", Vector("numbers", 1.5, -5, 0, 1, 2, 2.5, 0.25, 0.5));

        // A split on another column needs a set of another length, or no set. A column that does not exist is refused first.
        CheckArray("DimensionMismatch", Vector("columns", 2, 0, 0, 0, 0, 1, 0, 0));
        CheckArray("DimensionMismatch", Vector("columns", 1, 0, 0, 0, 0, 1, 0, 0));
        CheckArray("InvalidValue", Vector("columns", 3, 0, 0, 0, 0, 1, 0, 0));
        CheckArray("InvalidValue", Vector("columns", 1, 0, 1, 0, 0, 1, 0, 0));

        // The array is absent although a split needs it.
        var content = JsonNode.Parse(Content)!.AsObject();
        content.Remove("keysLeft");
        AssertWord("MissingField", () => Load("derived", content.ToJsonString(), Arrays[..^1]));

        // A model without trees has no array for them.
        AssertWord("InvalidValue", () => Load("none",
            NoTrees.Replace("\"gains\": {", "\"keysLeft\": { \"array\": \"keysLeft\" }, \"gains\": {", StringComparison.Ordinal),
            [Vector("gains", 0.0, 0), Vector("keysLeft", true)]));
        Assert.Empty(Load("none", NoTrees, [Vector("gains", 0.0, 0)]).Categories[0].Codes);
        AssertWord("InvalidValue", () => Load("none", Content, Arrays));

        void CheckArray(string word, SavedArray array)
        {
            var arrays = Arrays;
            arrays[Array.FindIndex(arrays, other => other.Name == array.Name)] = array;
            AssertWord(word, () => Load("derived", Content, arrays));
        }
    }

    [Fact]
    public void LimitsApplyToTheCategoriesInBothDirections()
    {
        // 5,000 keys of up to four digits need more than 16 KiB of text.
        var x = Column([.. Enumerable.Range(0, 5000)]);
        double[] y = [.. Enumerable.Range(0, 5000).Select(row => row % 3.0)];
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2, categories: new CategoryColumns([0], minRows: 1));
        var model = TreeRegressors.BoostedTrees(1, tree: tree).Fit(x, y, cancellationToken: Token);
        foreach (var limits in new[] { new SavedFileLimits { MaxManifestBytes = 16 << 10 }, new SavedFileLimits { MaxFileBytes = 16 << 10 } })
        {
            using var output = new MemoryStream();
            Assert.StartsWith("LimitExceeded. ", Assert.Throws<NotSupportedException>(() => model.Save(output, limits)).Message,
                StringComparison.Ordinal);
            Assert.Equal(0, output.Length);
            using var input = new MemoryStream(Save(model));
            AssertWord("LimitExceeded", () => BoostedTreesRegressionModel.Load(input, limits));
        }
    }

    [Fact]
    public void AFileOverTheLimitNeedsNoArrayOfKeys()
    {
        // Each tree has one split on 254 kept keys, so the array of keys would take 1,040,384 bytes.
        const int Trees = 4096;
        var content = JsonNode.Parse(Pool([.. Enumerable.Range(0, 254)]))!;
        content["nodes"] = 3 * Trees;
        content["trees"] = Trees;
        var model = Load("derived", content.ToJsonString(),
        [
            Vector("gains", 1.0), Vector("roots", [.. Enumerable.Range(0, Trees).Select(tree => 3 * tree)]),
            Vector("numbers", Repeat(0.0, 1, 2)),
            Vector("children", [.. Enumerable.Range(0, 3 * Trees).Select(node => node % 3 == 0 ? node + 1 : 0)]),
            Vector("columns", new int[3 * Trees]), Vector("missingLeft", new bool[3 * Trees]),
            Vector("keysLeft", [.. Enumerable.Range(0, 254 * Trees).Select(i => i % 254 == 0)]),
        ]);
        var limits = new SavedFileLimits { MaxFileBytes = 16 << 10 };
        using var output = new MemoryStream();
        var before = AllocationCounter.Start();
        var error = Record.Exception(() => model.Save(output, limits));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 1, 1_000_000);
        Assert.StartsWith("LimitExceeded. ", Assert.IsType<NotSupportedException>(error).Message, StringComparison.Ordinal);
        Assert.Equal(0, output.Length);

        static double[] Repeat(params double[] values) => [.. Enumerable.Repeat(values, Trees).SelectMany(value => value)];
    }

    [Fact]
    public void AModelOfNumbersNeedsNoListOfItsColumns()
    {
        // A count for each feature would take 4 more bytes for each.
        const int Features = 100_000;
        const string Tree = """
            {
                "format": "axiotypic.boosted-trees", "version": 1, "features": 100000, "nodes": 3, "trees": 1, "start": 0,
                "gains": { "array": "gains" }, "roots": { "array": "roots" }, "numbers": { "array": "numbers" },
                "children": { "array": "children" }, "columns": { "array": "columns" },
                "missingLeft": { "array": "missingLeft" }
            }
            """;
        const string None = """
            {
                "format": "axiotypic.boosted-trees", "version": 1, "features": 100000, "nodes": 0, "trees": 0, "start": 0,
                "gains": { "array": "gains" }
            }
            """;
        var gains = Vector("gains", new double[Features]);
        var tree = Wrap("derived", Tree, [gains, Vector("roots", 0), Vector("numbers", 0.0, 1, 2), Vector("children", 1, 0, 0),
            Vector("columns", 0, 0, 0), Vector("missingLeft", false, false, false)]);
        var none = Wrap("none", None, [gains]);
        Load(tree);
        Load(none);
        Assert.InRange(Measure(tree) - Measure(none), 0, 100_000);

        static long Measure(byte[] bytes)
        {
            var before = AllocationCounter.Start();
            Load(bytes);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Fact]
    public void AShortListWithALargeKeyNeedsLittleMemory()
    {
        // A table up to the key would need 64 KiB for each column, or 65 MB for all of them.
        const int Features = 1000;
        var content = JsonNode.Parse(NoTrees)!;
        content["features"] = Features;
        content["categories"] = new JsonArray([.. Enumerable.Range(0, Features).Select(column => new JsonObject
        {
            ["column"] = column, ["type"] = "int32", ["comparer"] = "default", ["keys"] = new JsonArray(65_535),
        })]);
        var bytes = Wrap("none", content.ToJsonString(), [Vector("gains", new double[Features])]);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var model = Load(bytes);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 1, 10_000_000);
        Assert.Equal(Features, model.Categories.Count);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedNumbersGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the manifest or of the arrays, then add a correct checksum.
        var random = new Philox(seed);
        var (x, y) = MakeCategories(600);
        var tree = TreeRegressors.RegressionTree(maxLeaves: 6, categories: new CategoryColumns([0, 2], minRows: 1));
        byte[][] files = [Save(LoadVersionTwo()), Save(TreeRegressors.BoostedTrees(4, 0.5, tree: tree).Fit(x, y, cancellationToken: Token))];
        int[] sizes = [.. files.Select(file => Parts(file).Arrays.Values.Sum(array => array.Count * array.Type.Size))];
        var loads = 0;
        for (var round = 0; round < 4000; round++)
        {
            var bytes = files[round % 2].ToArray();
            var arrays = bytes.Length - 32 - sizes[round % 2];
            var start = random.NextDouble() < 0.5 ? arrays : 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
            Change(bytes, start, 1 + (round % 3), random);
            BoostedTreesRegressionModel loaded;
            try
            {
                loaded = Load(bytes);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            var query = Tensor.Create<double>([.. Enumerable.Range(0, 5 * loaded.FeatureCount)
                .Select(i => i % 5 == 4 ? double.NaN : (i * 7) % 60)], [5, loaded.FeatureCount]);
            var error = Record.Exception(() =>
            {
                loaded.Predict(query);
                loaded.CountNewCategories(query);
            });
            Assert.True(error is null or OverflowException, error?.ToString());
        }

        // Many changes are refused, because a true or false value has only two valid bytes. Enough files must load to test the rest.
        Assert.InRange(loads, 200, 3600);
    }

    // The first column has some 330 categories far apart, more than a model can tell apart. The third has 6, and the second has
    // numbers. One value in 10 is missing.
    internal static (Tensor<double> X, double[] Y) MakeCategories(int rows)
    {
        var random = new Philox(452);
        var x = new double[rows * 3];
        var y = new double[rows];
        for (var row = 0; row < rows; row++)
        {
            var values = x.AsSpan(row * 3, 3);
            var draw = random.NextDouble();
            values[0] = 1001 * Math.Floor(330 * draw * draw);
            values[1] = random.NextDouble();
            values[2] = Math.Floor(6 * random.NextDouble());
            y[row] = (values[0] % 7 < 3 ? 2 : 0) + (values[2] is 1 or 4 ? 1 : 0) + values[1] + (0.3 * random.NextDouble());
            foreach (ref var value in values)
            {
                value = random.NextDouble() < 0.1 ? double.NaN : value;
            }
        }

        return (Tensor.Create(x, [rows, 3]), y);
    }

    private static string Pool(int[] kept)
    {
        var keys = string.Join(", ", Enumerable.Range(0, 256).Select(key => 10 * key));
        return $$"""
            {
                "format": "axiotypic.boosted-trees", "version": 2, "features": 1, "nodes": 3, "trees": 1, "start": 0,
                "categories": [
                    { "column": 0, "type": "int32", "comparer": "default", "keys": [{{keys}}], "kept": [{{string.Join(", ", kept)}}] }
                ],
                "gains": { "array": "gains" }, "roots": { "array": "roots" }, "numbers": { "array": "numbers" },
                "children": { "array": "children" }, "columns": { "array": "columns" },
                "missingLeft": { "array": "missingLeft" }, "keysLeft": { "array": "keysLeft" }
            }
            """;
    }

    // Only the first of the 254 kept keys goes to the left.
    private static SavedArray[] PoolArrays() =>
    [
        Vector("gains", 1.0), Vector("roots", 0), Vector("numbers", 0.0, 1, 2), Vector("children", 1, 0, 0),
        Vector("columns", 0, 0, 0), Vector("missingLeft", false, false, false),
        Vector("keysLeft", [.. Enumerable.Range(0, 254).Select(bin => bin == 0)]),
    ];

    internal static void AssertSameCategories(IReadOnlyList<TrainingCategories> expected, IReadOnlyList<TrainingCategories> actual)
    {
        Assert.Equal(expected.Select(column => column.Column), actual.Select(column => column.Column));
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].Codes, actual[i].Codes);
            Assert.Equal(expected[i].PooledCodes, actual[i].PooledCodes);
        }
    }

    internal static void AssertSameCounts(NewCategoryCounts expected, NewCategoryCounts actual)
    {
        Assert.Equal(expected.RowCount, actual.RowCount);
        Assert.Equal(expected.ByColumn, actual.ByColumn);
    }

    private static byte[] Save(BoostedTreesRegressionModel model)
    {
        using var stream = new MemoryStream();
        model.Save(stream);
        return stream.ToArray();
    }

    private static BoostedTreesRegressionModel Load(string trainingData, string content, SavedArray[] arrays) =>
        Load(Wrap(trainingData, content, arrays));

    private static BoostedTreesRegressionModel Load(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return BoostedTreesRegressionModel.Load(stream);
    }
}
