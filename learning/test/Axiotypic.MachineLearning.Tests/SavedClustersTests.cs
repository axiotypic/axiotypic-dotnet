// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics.Tensors;
using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

public sealed class SavedClustersTests
{
    // Version 1 of the format, written out by hand. Every later version of the library must still read it.
    private const string Start =
        """{"format":"axiotypic.clusters","version":1,"features":2,"elementType":"float64","steps":[""";

    private const string ComponentsStep =
        """{"kind":"principalComponents","components":2,"rank":2,"totalVariance":5,"means":{"array":"means"}""" +
        ""","meanRemainders":{"array":"meanRemainders"},"axes":{"array":"axes"},"variances":{"array":"variances"}},""";

    private const string KMeansStep =
        """{"kind":"kMeans","clusters":3,"sumOfSquaredDistances":1.5,"iterations":4,"centers":{"array":"centers"}}]}""";

    private static readonly SavedArray s_centers = Matrix<double>("centers", 2, 0, 0, 4, 0, 0, 2);

    private static readonly JsonElement s_components = ReferenceFile.Load("principal_components.json").GetProperty("problems");

    private static readonly JsonElement s_clusters = ReferenceFile.Load("kmeans.json").GetProperty("problems");

    public static TheoryData<string> ComponentProblems => ReferenceFile.Names(s_components);

    public static TheoryData<string> ClusterProblems => ReferenceFile.Names(s_clusters);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("pipeline")]
    [InlineData("alone")]
    public void TheStartOfAFileSaysWhatItHolds(string name)
    {
        var bytes = File(name);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.clusters", 1, SavedTrainingData.None, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Fact]
    public void APipelineHasTheDocumentedText()
    {
        var expected = Wrap("none", Start + ComponentsStep + KMeansStep,
        [
            Vector<double>("means", 10, 20), Vector("meanRemainders", 0.5, -0.25), Matrix<double>("axes", 2, 0, 1, 1, 0),
            Vector<double>("variances", 3, 2), s_centers,
        ]);
        var pipeline = SmallPipeline();
        Assert.Equal(expected, Save(pipeline.Save));
        Assert.Equal(SavedTrainingData.None, pipeline.TrainingData);

        var loaded = LoadPipeline(expected);
        var components = loaded.Components;
        Assert.Equal((2, 2, 2, 5, SavedTrainingData.None),
            (loaded.FeatureCount, components.ComponentCount, components.Rank, components.TotalVariance, loaded.TrainingData));
        Assert.Equal([10, 20], components.Means.ToArray());
        Assert.Equal([0.5, -0.25], components.State.MeanRemainders);
        Assert.Equal([0, 1], components.GetAxis(0).ToArray());
        Assert.Equal([1, 0], components.GetAxis(1).ToArray());
        Assert.Equal([3, 2], components.ExplainedVariances.ToArray());
        AssertSmallModel(loaded.Model);

        // The axes swap the columns, so a row (a, b) has the components b − 19.75 and a − 10.5. The comments give those.
        // The squared distances to the three centers follow.
        var rows = Rows(
            12.5, 22.75, // (3, 2): 13, 5 and 9.
            10.5, 21.75, // (2, 0): 4, 4 and 8.
            13.5, 22.75, // (3, 3): 18, 10 and 10.
            11.5, 19.75, // (0, 1): 1, 17 and 1.
            10.5, 19.75); // (0, 0): 0, 16 and 4.
        Assert.Equal([3, 2, 2, 0, 3, 3, 0, 1, 0, 0], Flat(components.Transform(rows)));
        Assert.Equal([1, 0, 1, 0, 0], loaded.Assign(rows, Token));
        Assert.Throws<ArgumentException>("features", () => loaded.Assign(Tensor.Create<double>([1, 2, 3], [1, 3]), Token));
    }

    [Fact]
    public void AFileOfCentersAloneHasTheDocumentedText()
    {
        var expected = Wrap("none", Start + KMeansStep, [s_centers]);
        var model = SmallModel();
        Assert.Equal(expected, Save(model.Save));
        Assert.Equal(SavedTrainingData.None, model.TrainingData);

        var loaded = LoadAlone(expected);
        AssertSmallModel(loaded);
        Assert.Equal(SavedTrainingData.None, loaded.TrainingData);

        // These are the components of the test above, so the clusters are the same.
        Assert.Equal([1, 0, 1, 0, 0], loaded.Assign(Rows(3, 2, 2, 0, 3, 3, 0, 1, 0, 0), Token));
        Assert.Throws<ArgumentException>("features", () => loaded.Assign(Tensor.Create<double>([1, 2, 3], [1, 3]), Token));
    }

    [Fact]
    public void TheOrderOfTheCentersDecidesTheNumbersAndTheTies()
    {
        // The second file has the first two centers in the other order. The components (2, 0) are 2 away from both.
        foreach (var (centers, expected) in new[]
        {
            (Matrix<double>("centers", 2, 0, 0, 4, 0, 0, 2), new[] { 0, 0, 1 }),
            (Matrix<double>("centers", 2, 4, 0, 0, 0, 0, 2), [1, 0, 0]),
        })
        {
            var (manifest, arrays) = Parts(File("pipeline"));
            arrays["centers"] = centers;
            var pipeline = LoadPipeline(Raw(manifest.ToJsonString(), [.. arrays.Values]));
            Assert.Equal(expected, pipeline.Assign(Rows(10.5, 20.75, 10.5, 21.75, 10.5, 22.75), Token));
            var model = LoadAlone(Wrap("none", Start + KMeansStep, [centers]));
            Assert.Equal(expected, model.Assign(Rows(1, 0, 2, 0, 3, 0), Token));
        }
    }

    // The squared distance from the origin to both centers is 2⁵⁴ + 3. Adding the ones first gives 2⁵⁴ + 4, and adding them
    // to 2⁵⁴ gives 2⁵⁴.
    [Fact]
    public void RoundingDecidesBetweenEquallyCloseCenters()
    {
        var large = Math.ScaleB(1, 27);
        var rows = Tensor.Create([1, 1, 1, large, large, 1, 1, 1], [2, 4]);
        var model = Clusterers.KMeansFrom(rows).Fit(rows, cancellationToken: Token);
        var origin = Tensor.Create(new double[4], [1, 4]);
        Assert.Equal([1], model.Assign(origin, Token));
        Assert.Equal([1], LoadAlone(Save(model.Save)).Assign(origin, Token));
        Assert.Equal([1], DocumentedClusters([0, 0, 0, 0], [1, 1, 1, large, large, 1, 1, 1], 4));
    }

    // Each center has the same values in another order, so all are equally far from the origin. Rounding alone decides, and
    // the order of the additions must be the one in docs/saved-files.md. The last scale needs its third step.
    [Theory]
    [InlineData(3, 1)]
    [InlineData(15, 1)]
    [InlineData(16, 1)]
    [InlineData(18, 1)]
    [InlineData(41, 1)]
    [InlineData(3, 1e-150)]
    [InlineData(18, 1e-150)]
    public void DistancesAddUpInTheDocumentedOrder(int columns, double scale)
    {
        const int Clusters = 12;
        var random = new Philox(17);
        var chosen = new HashSet<int>();
        for (var file = 0; file < 40; file++)
        {
            double[] values = [.. Enumerable.Range(0, columns).Select(_ => (random.NextDouble() - 0.5) * scale)];
            double[] centers = [.. Enumerable.Range(0, Clusters).SelectMany(_ => values.OrderBy(_ => random.NextDouble()))];
            var model = LoadAlone(Save(new KMeansModel(centers, columns, 1.5, 4).Save));

            // One row and many rows take different paths through the distances.
            var expected = DocumentedClusters(new double[columns], centers, columns)[0];
            Assert.Equal([expected], model.Assign(Tensor.Create(new double[columns], [1, columns]), Token));
            Assert.Equal(Enumerable.Repeat(expected, 40), model.Assign(Tensor.Create(new double[40 * columns], [40, columns]), Token));
            chosen.Add(expected);
        }

        Assert.True(chosen.Count > 1, "Rounding must make the choice, or the order of the additions has no effect.");
    }

    // The last iteration moves a row after the solver took the means. A center can therefore be a training row in a cluster
    // of two rows, or be none in a cluster of one.
    [Fact]
    public void TheFinalSizeOfAClusterDoesNotShowWhetherItsCenterIsATrainingRow()
    {
        var rows = Rows(0, 1000, 2, -1000, 3, 0, 4, 0);
        var model = LoadAlone(Save(Clusterers.KMeansFrom(Rows(2, 0, 4, 0)).Fit(rows, cancellationToken: Token).Save));
        Assert.Equal([0, 0, 1, 1], model.Assign(rows, Token));
        Assert.Equal([5.0 / 3, 0, 4, 0], Centers(model));

        var line = Tensor.Create<double>([0, 1, 2, 3, 7], [5, 1]);
        var plan = Clusterers.KMeansFrom(Tensor.Create<double>([0, 4], [2, 1]), tolerance: 0.5);
        var second = LoadAlone(Save(plan.Fit(line, cancellationToken: Token).Save));
        Assert.Equal([0, 0, 0, 0, 1], second.Assign(line, Token));
        Assert.Equal([1, 5], Centers(second));
    }

    [Fact]
    public void TheRemaindersOfTheMeansDecideACloseRow()
    {
        // Relative to 2⁵³ the rows are 0, 10 and 12, and their mean is 22/3. Only even numbers fit in a double there, so the
        // mean rounds to 8 and the remainder is −2/3. The centers are 0 and 11, so the new row 6 belongs to the second one.
        var origin = Math.ScaleB(1, 53);
        var fitted = ProjectionPipeline.Start(Transforms.PrincipalComponents(1)).Then(Clusterers.KMeansFrom(Column(-7, 4)))
            .Fit(Column(origin, origin + 10, origin + 12), cancellationToken: Token);
        var next = Column(origin + 6);
        Assert.Equal([1], fitted.Assign(next, Token));
        var bytes = Save(fitted.Save);
        Assert.Equal([1], LoadPipeline(bytes).Assign(next, Token));

        var (manifest, arrays) = Parts(bytes);
        Assert.Equal(-2.0 / 3, fitted.Components.State.MeanRemainders[0], 1e-15);
        arrays["meanRemainders"] = Vector<double>("meanRemainders", 0);
        Assert.Equal([0], LoadPipeline(Raw(manifest.ToJsonString(), [.. arrays.Values])).Assign(next, Token));

        static Tensor<double> Column(params double[] values) => Tensor.Create(values, [values.Length, 1]);
    }

    [Theory]
    [MemberData(nameof(ComponentProblems))]
    public void AReferenceProjectionSurvivesTheRoundTrip(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_components, name);
        var (rows, queries) = (Read(problem, "features"), Read(problem, "new_rows"));
        for (var count = 1; count <= problem.GetProperty("components").GetInt32(); count++)
        {
            CheckPipeline(ProjectionPipeline.Start(Transforms.PrincipalComponents(count)).Then(Clusterers.KMeans(2)), rows, queries);
        }
    }

    [Theory]
    [MemberData(nameof(ClusterProblems))]
    public void AReferenceModelSurvivesTheRoundTrip(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_clusters, name);
        var rows = Read(problem, "values");
        CheckModel(Clusterers.KMeansFrom(Read(problem, "first_centers")), rows);
        CheckModel(Clusterers.KMeans(2), rows);
    }

    [Theory]
    [InlineData(1e-145)]
    [InlineData(1)]
    [InlineData(1e150)]
    public void EveryFitCanBeReadBack(double scale)
    {
        // Each fit must pass the checks of the reader, whatever the rounding of its axes and variances.
        var random = new Philox(11);
        for (var round = 0; round < 40; round++)
        {
            int rows = 3 + (round % 17), columns = 1 + (round % 7);
            var values = new double[rows * columns];
            for (var i = 0; i < values.Length; i++)
            {
                // Columns of very different sizes, far from zero.
                values[i] = (random.NextDouble() * Math.Pow(10, -(i % columns))) + 3;
                values[i] *= scale;
            }

            var most = Math.Min(columns, rows - 1);
            var plan = ProjectionPipeline.Start(Transforms.PrincipalComponents(1 + (round % most))).Then(Clusterers.KMeans(2));
            var training = Tensor.Create(values, [rows, columns]);
            CheckPipeline(plan, training, training);
        }
    }

    [Fact]
    public void ClustersOfOneRowEachSurviveTheRoundTrip()
    {
        // Each center is then a training row, or its components, and the sum of the squared distances is 0.
        var rows = Rows(0, 0, 2, 1, 5, 9);
        var model = LoadAlone(Save(Clusterers.KMeansFrom(rows).Fit(rows, cancellationToken: Token).Save));
        Assert.Equal((0, 2), (model.SumOfSquaredDistances, model.Iterations));
        Assert.Equal([0, 0, 2, 1, 5, 9], model.State);
        CheckPipeline(ProjectionPipeline.Start(Transforms.PrincipalComponents(1)).Then(Clusterers.KMeans(3)), rows, rows);
    }

    [Fact]
    public void LoadChecksWhatTheFileHolds()
    {
        byte[] pipeline = File("pipeline"), alone = File("alone");
        AssertUnsupported(" FittedKMeansPipeline.Load.", () => LoadAlone(pipeline));
        AssertUnsupported(" KMeansModel.Load.", () => LoadPipeline(alone));

        // Each of the other formats rejects this one, and this one rejects them.
        AssertWord("UnknownFormat", () => Pipeline.Load<IRegressionModel>(new MemoryStream(pipeline)));
        AssertWord("UnknownFormat", () => Pipeline.LoadClassifier<IBinaryClassificationModel>(new MemoryStream(alone)));
        var ridge = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(1))
            .Fit(Rows(1, 2, 3, 5), [1, 2], cancellationToken: Token);
        AssertWord("UnknownFormat", () => LoadPipeline(Save(ridge.Save)));
        AssertWord("UnknownFormat", () => LoadAlone(Save(ridge.Save)));

        static void AssertUnsupported(string method, Action action)
        {
            var error = Assert.Throws<FormatException>(action);
            Assert.StartsWith("UnsupportedContent. ", error.Message, StringComparison.Ordinal);
            Assert.EndsWith(method, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SaveAndLoadApplyTheLimitsAndLeaveTheStreamOpen()
    {
        Check(SmallPipeline().Save, (stream, limits) => FittedKMeansPipeline.Load(stream, limits));
        Check(SmallModel().Save, (stream, limits) => KMeansModel.Load(stream, limits));

        static void Check(Action<Stream, SavedFileLimits?> save, Action<Stream, SavedFileLimits?> load)
        {
            var bytes = Save(save);
            var limits = new SavedFileLimits { MaxFileBytes = bytes.Length - 1 };
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => save(stream, limits));
            Assert.StartsWith("LimitExceeded. ", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
            AssertWord("LimitExceeded", () => load(new MemoryStream(bytes), limits));
            Assert.Throws<ArgumentNullException>("destination", () => save(null!, null));
            Assert.Throws<ArgumentNullException>("source", () => load(null!, null));

            save(stream, null);
            stream.Position = 0;
            load(stream, null);
            Assert.Equal(bytes.Length, stream.Position);
        }
    }

    [Theory]
    [InlineData("pipeline")]
    [InlineData("alone")]
    public void ACutOrChangedFileFails(string file)
    {
        var bytes = File(file);
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", () => Load(file, bytes[..length]));
        }

        AssertWord("TrailingData", () => Load(file, [.. bytes, 0]));
        for (var i = 0; i < bytes.Length; i++)
        {
            var changed = bytes.ToArray();
            changed[i] ^= 1;
            Assert.Throws<FormatException>(() => Load(file, changed));
        }
    }

    // The word, the file, the step or nothing, the field and its new value. No value removes the field.
    public static TheoryData<string, string, string, string, string> ManifestChanges => new()
    {
        { "UnknownFormat", "pipeline", "", "format", "\"axiotypic.pipeline\"" },
        { "UnknownVersion", "pipeline", "", "version", "2" },
        { "UnknownVersion", "alone", "", "version", "0" },
        { "InvalidValue", "alone", "", "version", "\"1\"" },
        { "UnknownField", "pipeline", "", "extra", "1" },
        { "MissingField", "pipeline", "", "elementType", "" },
        { "UnknownType", "pipeline", "", "elementType", "\"float32\"" },
        { "MissingField", "alone", "", "features", "" },
        { "InvalidValue", "alone", "", "features", "0" },
        { "InvalidValue", "alone", "", "features", "-2" },
        { "InvalidValue", "alone", "", "features", "1.5" },
        { "DimensionMismatch", "alone", "", "features", "1" },
        { "DimensionMismatch", "alone", "", "features", "3" },
        { "DimensionMismatch", "alone", "", "features", "2147483647" },
        { "DimensionMismatch", "pipeline", "", "features", "3" },
        { "InvalidValue", "pipeline", "", "features", "1" },
        { "UnknownStep", "pipeline", "0", "kind", "\"standardizer\"" },
        { "UnknownStep", "pipeline", "1", "kind", "\"ridge\"" },
        { "UnsupportedContent", "pipeline", "0", "kind", "\"kMeans\"" },
        { "UnsupportedContent", "alone", "0", "kind", "\"principalComponents\"" },
        { "UnknownField", "pipeline", "0", "extra", "1" },
        { "MissingField", "pipeline", "0", "components", "" },
        { "InvalidValue", "pipeline", "0", "components", "0" },
        { "InvalidValue", "pipeline", "0", "components", "3" },
        { "DimensionMismatch", "pipeline", "0", "components", "1" },
        { "MissingField", "pipeline", "0", "rank", "" },
        { "InvalidValue", "pipeline", "0", "rank", "1" },
        { "InvalidValue", "pipeline", "0", "rank", "3" },
        { "MissingField", "pipeline", "0", "totalVariance", "" },
        { "InvalidValue", "pipeline", "0", "totalVariance", "4.9" },
        { "InvalidValue", "pipeline", "0", "totalVariance", "1e999" },
        { "InvalidReference", "pipeline", "0", "means", "" },
        { "InvalidReference", "pipeline", "0", "meanRemainders", "" },
        { "InvalidReference", "pipeline", "0", "axes", "{\"array\":\"other\"}" },
        { "InvalidReference", "pipeline", "0", "variances", "" },
        { "UnknownField", "pipeline", "1", "extra", "1" },
        { "UnknownField", "alone", "0", "extra", "1" },
        { "MissingField", "alone", "0", "clusters", "" },
        { "InvalidValue", "alone", "0", "clusters", "0" },
        { "InvalidValue", "alone", "0", "clusters", "-3" },
        { "DimensionMismatch", "alone", "0", "clusters", "2" },
        { "DimensionMismatch", "pipeline", "1", "clusters", "2147483647" },
        { "MissingField", "alone", "0", "sumOfSquaredDistances", "" },
        { "InvalidValue", "alone", "0", "sumOfSquaredDistances", "-1" },
        { "InvalidValue", "alone", "0", "sumOfSquaredDistances", "\"NaN\"" },
        { "MissingField", "alone", "0", "iterations", "" },
        { "InvalidValue", "alone", "0", "iterations", "0" },
        { "InvalidReference", "alone", "0", "centers", "" },
    };

    [Theory]
    [MemberData(nameof(ManifestChanges))]
    public void AChangedManifestFailsWithItsWord(string word, string file, string step, string field, string json)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(json);
        var (manifest, arrays) = Parts(File(file));
        var node = manifest["content"]!;
        if (step.Length > 0)
        {
            node = node["steps"]![int.Parse(step, CultureInfo.InvariantCulture)]!;
        }

        if (json.Length == 0)
        {
            Assert.True(node.AsObject().Remove(field));
        }
        else
        {
            node[field] = JsonNode.Parse(json);
        }

        AssertWord(word, () => Load(file, Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    [Theory]
    [InlineData("""[]""")]
    [InlineData("""[{"kind":"principalComponents"}]""")]
    [InlineData("""[{"kind":"kMeans"},{"kind":"principalComponents"}]""")]
    [InlineData("""[{"kind":"kMeans"},{"kind":"kMeans"}]""")]
    [InlineData("""[{"kind":"principalComponents"},{"kind":"principalComponents"}]""")]
    [InlineData("""[{"kind":"principalComponents"},{"kind":"principalComponents"},{"kind":"kMeans"}]""")]
    public void OtherOrdersOfTheStepsFail(string steps)
    {
        var bytes = Wrap("none", Start[..^1] + steps + "}", []);
        foreach (var file in new[] { "pipeline", "alone" })
        {
            AssertWord("UnsupportedContent", () => Load(file, bytes));
        }
    }

    [Theory]
    [InlineData("derived")]
    [InlineData("rows")]
    public void TheTrainingDataValueMustMatchTheContent(string value)
    {
        foreach (var file in new[] { "pipeline", "alone" })
        {
            var (manifest, arrays) = Parts(File(file));
            manifest["trainingData"] = value;
            AssertWord("InvalidValue", () => Load(file, Raw(manifest.ToJsonString(), [.. arrays.Values])));
        }
    }

    [Fact]
    public void AnArrayWithBadValuesFailsWithItsWord()
    {
        foreach (var file in new[] { "pipeline", "alone" })
        {
            foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                Check("InvalidValue", file, Matrix("centers", 2, 0, 0, 4, value, 0, 2));
            }

            // One column too few or too many, the shape of the other order, a flat array and another type.
            Check("DimensionMismatch", file, Matrix<double>("centers", 1, 0, 4, 0));
            Check("DimensionMismatch", file, Matrix<double>("centers", 3, 0, 0, 0, 4, 0, 0, 0, 2, 0));
            Check("DimensionMismatch", file, Matrix<double>("centers", 3, 0, 0, 4, 0, 0, 2));
            Check("DimensionMismatch", file, Vector<double>("centers", 0, 0, 4, 0, 0, 2));
            Check("UnknownType", file, Matrix("centers", 2, 0, 0, 4, 0, 0, 2));
        }

        Check("InvalidValue", "pipeline", Vector("means", 1, double.NaN));
        Check("InvalidValue", "pipeline", Vector("meanRemainders", double.PositiveInfinity, 0));
        Check("DimensionMismatch", "pipeline", Vector<double>("means", 1, 2, 3));
        Check("DimensionMismatch", "pipeline", Vector<double>("meanRemainders", 1));
        Check("InvalidValue", "pipeline", Matrix("axes", 2, 0, double.NaN, 1, 0));
        Check("DimensionMismatch", "pipeline", Vector<double>("axes", 0, 1, 1, 0));

        // Axes that are too short or too long, one of them so long that its square overflows.
        Check("InvalidValue", "pipeline", Matrix<double>("axes", 2, 0, 0, 1, 0));
        Check("InvalidValue", "pipeline", Matrix("axes", 2, 0, 1, 1.00001, 0));
        Check("InvalidValue", "pipeline", Matrix("axes", 2, 0, 1e200, 1, 0));

        // Variances out of order, equal to zero, below zero, too small for all their digits, and above the total.
        Check("InvalidValue", "pipeline", Vector<double>("variances", 2, 3));
        Check("InvalidValue", "pipeline", Vector<double>("variances", 3, 0));
        Check("InvalidValue", "pipeline", Vector<double>("variances", 3, -1));
        Check("InvalidValue", "pipeline", Vector("variances", 3, double.Epsilon));
        Check("InvalidValue", "pipeline", Vector("variances", double.NaN, 1));
        Check("InvalidValue", "pipeline", Vector("variances", 3, 2.5));

        static void Check(string word, string file, SavedArray array)
        {
            var (manifest, arrays) = Parts(File(file));
            arrays[array.Name] = array;
            AssertWord(word, () => Load(file, Raw(manifest.ToJsonString(), [.. arrays.Values])));
        }
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedNumbersGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the manifest or of the arrays, then add a correct checksum.
        var random = new Philox(seed);
        var files = new[] { ("pipeline", 16), ("alone", 6) }
            .Select(file => (Name: file.Item1, Bytes: File(file.Item1), Numbers: file.Item2)).ToArray();
        Tensor<double>[] queries = [Rows(1e200, -3), Rows(0, 0), Rows(1.7e308, -1.7e308)];
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var (name, original, numbers) = files[round % files.Length];
            var bytes = original.ToArray();
            var arrays = bytes.Length - 32 - (numbers * sizeof(double));
            var start = random.NextDouble() < 0.5 ? arrays : 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
            Change(bytes, start, 1 + (round % 3), random);
            object loaded;
            try
            {
                loaded = Load(name, bytes);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            foreach (var query in queries)
            {
                var error = Record.Exception(() => loaded is FittedKMeansPipeline pipeline
                    ? pipeline.Assign(query, Token) : ((KMeansModel)loaded).Assign(query, Token));
                Assert.True(error is null or OverflowException, error?.ToString());
            }
        }

        // Most changes to the manifest or to an axis make it invalid, and most changes to a center do not.
        Assert.InRange(loads, 500, 2500);
    }

    private static void CheckPipeline(KMeansPipeline plan, Tensor<double> rows, Tensor<double> queries)
    {
        var fitted = plan.Fit(rows, new FitOptions { Seed = 2 }, Token);
        var bytes = Save(fitted.Save);
        var loaded = LoadPipeline(bytes);
        var (expected, actual) = (fitted.Components, loaded.Components);
        Assert.Equal((expected.FeatureCount, expected.ComponentCount, expected.Rank),
            (actual.FeatureCount, actual.ComponentCount, actual.Rank));
        AssertSameBits(Numbers(expected), Numbers(actual));
        AssertSameModel(fitted.Model, loaded.Model);
        Assert.Equal(fitted.Assign(queries, Token), loaded.Assign(queries, Token));
        AssertSameBits(Flat(expected.Transform(queries)), Flat(actual.Transform(queries)));

        // Extreme new rows leave the state unchanged, before and after a load.
        var extremes = Tensor.CreateFromShape<double>([1, fitted.FeatureCount]);
        foreach (var value in new[] { 1e140, -1e140, 0 })
        {
            extremes.Fill(value);
            Assert.Equal(fitted.Assign(extremes, Token), loaded.Assign(extremes, Token));
        }

        Assert.Equal(bytes, Save(fitted.Save));
        Assert.Equal(bytes, Save(loaded.Save));

        static double[] Numbers(FittedPrincipalComponents components)
        {
            var (means, meanRemainders, axes, variances) = components.State;
            return [.. means, .. meanRemainders, .. axes, .. variances, components.TotalVariance];
        }
    }

    private static void CheckModel(KMeansClusterer plan, Tensor<double> rows)
    {
        var fitted = plan.Fit(rows, new FitOptions { Seed = 2 }, Token);
        var bytes = Save(fitted.Save);
        var loaded = LoadAlone(bytes);
        AssertSameModel(fitted, loaded);
        Assert.Equal(fitted.Assign(rows, Token), loaded.Assign(rows, Token));
        var extremes = Tensor.CreateFromShape<double>([1, fitted.FeatureCount]);
        foreach (var value in new[] { 1e150, -1e150, 0 })
        {
            extremes.Fill(value);
            Assert.Equal(fitted.Assign(extremes, Token), loaded.Assign(extremes, Token));
        }

        Assert.Equal(bytes, Save(fitted.Save));
        Assert.Equal(bytes, Save(loaded.Save));
    }

    private static void AssertSameModel(KMeansModel expected, KMeansModel actual)
    {
        Assert.Equal((expected.ClusterCount, expected.FeatureCount, expected.Iterations),
            (actual.ClusterCount, actual.FeatureCount, actual.Iterations));
        AssertSameBits([.. expected.State, expected.SumOfSquaredDistances], [.. actual.State, actual.SumOfSquaredDistances]);
    }

    private static void AssertSmallModel(KMeansModel model)
    {
        Assert.Equal((3, 2, 1.5, 4), (model.ClusterCount, model.FeatureCount, model.SumOfSquaredDistances, model.Iterations));
        Assert.Equal([0, 0, 4, 0, 0, 2], model.State);
    }

    private static KMeansModel SmallModel() => new([0, 0, 4, 0, 0, 2], 2, 1.5, 4);

    private static FittedKMeansPipeline SmallPipeline() =>
        new(new FittedPrincipalComponents([10, 20], [0.5, -0.25], [0, 1, 1, 0], [3, 2], 5, 2), SmallModel());

    private static byte[] File(string name) => name == "pipeline" ? Save(SmallPipeline().Save) : Save(SmallModel().Save);

    private static object Load(string name, byte[] bytes) => name == "pipeline" ? LoadPipeline(bytes) : LoadAlone(bytes);

    private static byte[] Save(Action<Stream, SavedFileLimits?> save)
    {
        using var stream = new MemoryStream();
        save(stream, null);
        return stream.ToArray();
    }

    private static FittedKMeansPipeline LoadPipeline(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return FittedKMeansPipeline.Load(stream);
    }

    private static KMeansModel LoadAlone(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return KMeansModel.Load(stream);
    }

    private static SavedArray Matrix<T>(string name, int columns, params T[] values) where T : unmanaged =>
        SavedArray.Create<T>(name, values, values.Length / columns, columns);

    // Two columns.
    private static Tensor<double> Rows(params double[] values) => Tensor.Create(values, [values.Length / 2, 2]);

    private static Tensor<double> Read(JsonElement problem, string field)
    {
        var values = ReferenceFile.Doubles(problem.GetProperty(field));
        var columns = problem.GetProperty("columns").GetInt32();
        return Tensor.Create(values, [values.Length / columns, columns]);
    }

    // Follows the steps in "The fields of clusters" of docs/saved-files.md, one operation at a time.
    private static int[] DocumentedClusters(double[] rows, double[] centers, int columns) =>
        [.. rows.Chunk(columns).Select(row =>
        {
            var squares = centers.Chunk(columns).Select(center => DocumentedSquare(row, center)).ToArray();
            return Array.IndexOf(squares, squares.Min());
        })];

    private static double DocumentedSquare(double[] row, double[] center)
    {
        double[] differences = [.. row.Zip(center, (x, y) => x - y)];
        double[] squares = [.. differences.Select(difference => difference * difference)];
        double sum = 0;
        var inTotals = squares.Length < 16 ? 0 : squares.Length / 4 * 4;
        if (inTotals > 0)
        {
            var totals = new double[4];
            for (var j = 0; j < inTotals; j++)
            {
                totals[j % 4] += squares[j];
            }

            var even = totals[0] + totals[2];
            var odd = totals[1] + totals[3];
            sum = even + odd;
        }

        foreach (var square in squares[inTotals..])
        {
            sum += square;
        }

        if (sum > 1e-290 && double.IsFinite(sum))
        {
            return sum;
        }

        var largest = differences.Max(Math.Abs);
        if (largest == 0 || !double.IsFinite(largest))
        {
            return largest;
        }

        double scaled = 0;
        foreach (var difference in differences)
        {
            var ratio = difference / largest;
            var square = ratio * ratio;
            scaled += square;
        }

        var product = scaled * largest;
        return product * largest;
    }

    private static double[] Centers(KMeansModel model)
    {
        var values = new double[model.ClusterCount * model.FeatureCount];
        model.Centers.FlattenTo(values);
        return values;
    }

    private static double[] Flat(Tensor<double> values)
    {
        var flat = new double[(int)values.FlattenedLength];
        values.FlattenTo(flat);
        return flat;
    }
}
