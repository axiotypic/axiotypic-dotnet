// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class SavedFrameRidgeTests
{
    // The five attendance visits, before the first prediction. Keep the layout independent of the current writer.
    private const string VersionOne =
        """{"format":"axiotypic.frame-ridge","version":1,"features":2,"elementType":"float64","pipelineVersion":2""" +
        ""","schema":{"format":"axiotypic.design-schema","version":1,"intercept":false,"inputs":[""" +
        """{"name":"hours","kind":"continuous","type":"float64","center":0,"divisor":1},""" +
        """{"name":"site","kind":"categorical","type":"string","comparer":"ordinal","keys":["A","B"],"coding":"treatment","reference":0}]""" +
        ""","terms":[[0],[1]],"columns":["hours","site[B]"]},"steps":[""" +
        """{"input":"hours","version":1,"kind":"imputeMean","fill":1,"scaler":{"kind":"standardizer","means":{"array":"input0.means"},"scales":{"array":"input0.scales"}}},""" +
        """{"input":"site","version":1,"kind":"trimTreatment","unknownLast":false},""" +
        """{"kind":"ridge","penalty":1,"penalizeIntercept":false,"coefficients":{"array":"coefficients"}""" +
        ""","fastPath":true,"interceptResolved":false,"sums":{"observations":5,"values":""" +
        """{"starts":{"array":"sums.values.starts"},"bytes":{"array":"sums.values"}},"exponents":{"array":"sums.exponents"}}}]}""";

    // Version 2 has more preparation rules and otherwise the same fields.
    private static readonly string s_versionTwo = VersionOne.Replace("frame-ridge\",\"version\":1", "frame-ridge\",\"version\":2",
        StringComparison.Ordinal);

    private static SavedArray[] Arrays =>
    [
        Vector<double>("input0.means", 1),
        Vector<double>("input0.scales", 0.8944271909999159),
        Vector<double>("coefficients", 6.181818181818182, 0.7453559924999299, 0.5454545454545454),
        Vector<long>("sums.values.starts", 0, 1, 2, 3, 10, 11, 24, 25),
        Vector<int>("sums.exponents", 5, 0, 1, -47, 1, -96, 0, 1),
        Vector<byte>("sums.values", 1, 0, 1, 233, 248, 62, 193, 42, 46, 11, 3, 185, 2, 224, 151, 2, 35, 0, 0, 0, 0, 0, 0, 5, 0, 1),
    ];

    private static ColumnRef<double> Hours => Col.Named<double>("hours");
    private static ColumnRef<string> Site => Col.Named<string>("site");
    private static ColumnRef<double> Score => Col.Named<double>("score");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Visits =>
    [
        ReadOnlySeries.Create([" A ", "B"], "site"),
        ReadOnlySeries.Create([double.NaN, 2d], "hours"),
    ];

    [Fact]
    public void TheStartOfAFileSaysWhatItHolds()
    {
        var bytes = Wrap("derived", VersionOne, Arrays);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.frame-ridge", 1, SavedTrainingData.Derived, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Fact]
    public void VersionOnePredictsWithoutTheSourceOrTarget()
    {
        var bytes = Wrap("derived", VersionOne, Arrays);
        using var stream = new MemoryStream(bytes);
        var fitted = FittedFrameRidge.Load(stream);
        Assert.Equal(stream.Length, stream.Position);
        Assert.Equal(Wrap("derived", s_versionTwo, Arrays), Save(fitted));
        Assert.Equal(SavedTrainingData.Derived, fitted.TrainingData);
        Assert.Equal(["hours", "site[B]"], fitted.Encoder.Columns.Select(c => c.DisplayName));
        Assert.Equal("A", Assert.IsType<FittedTreatmentFeature>(fitted.Encoder.Features[1]).ReferenceLevel);
        AssertSameBits([6.181818181818182, 7.5606060606060606], fitted.Predict(Visits));
        var error = Assert.Throws<ArgumentException>(() => fitted.Predict(Visits.SelectColumns(Site)));
        Assert.Contains("hours", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => fitted.Predict(Visits.WithColumn(ReadOnlySeries.Create(["C", "A"], "site"))));
    }

    [Fact]
    public void ACallerNeedsOnlyTheSharedInterface()
    {
        // The scores of the second model are exactly 2 + 3 hours.
        ReadOnlyDataFrame line = [ReadOnlySeries.Create([0d, 1, 2], "hours"), ReadOnlySeries.Create([2d, 5, 8], "score")];
        var regression = GeneralizedLinearModel.Fit(Formula.Gaussian("score").On(Formula.Intercept + Formula.Continuous<double>("hours"))
            .Bind(line), cancellationToken: Token).GetFitOrThrow();
        IFramePredictor[] models = [FittedFrameRidge.Load(new MemoryStream(Wrap("derived", VersionOne, Arrays))), regression.ToPredictor()];
        double[][] expected = [[6.181818181818182, 7.5606060606060606], [double.NaN, 8]];
        string[][] names = [["hours", "site"], ["hours"]];
        Type[] types = [typeof(double), typeof(string)];
        for (var i = 0; i < models.Length; i++)
        {
            var model = models[i];
            Assert.Equal(names[i].Select((name, input) => (name, types[input], PredictorInputRoles.Predictor)),
                model.Inputs.Select(input => (input.Name, input.ItemType, input.Roles)));
            Assert.Same(model.Inputs, model.Inputs);
            Assert.Empty(Visits.Check(FrameSchema.Create([.. model.Inputs])).Issues);

            Assert.Equal(expected[i], model.Predict(Visits), (a, b) => a.Equals(b) || Math.Abs(a - b) < 1e-12);
            double[] destination = [-1, -1];
            model.PredictInto(Visits, destination);
            AssertSameBits(model.Predict(Visits), destination);
            destination = [-1, -1, -1];
            Assert.Throws<ArgumentException>("destination", () => model.PredictInto(Visits, destination));
            Assert.Equal([-1d, -1, -1], destination);
        }
    }

    [Fact]
    public void OnlyTheFittedStateEntersTheFile()
    {
        double[] hours = [0, 2, 0, 2, double.NaN];
        string[] sites = [" A ", " B ", "B", "A", "A"];
        double[] response = [5, 8, 6, 7, 6];
        ReadOnlyDataFrame train =
        [
            ReadOnlySeries.Create(hours, "hours"),
            ReadOnlySeries.Create(sites, "site"),
            ReadOnlySeries.Create(response, "privateResponse"),
            ReadOnlySeries.Create(["id001", "id002", "id003", "id004", "id005"], "privateId"),
        ];
        var fit = Features.Combine(Hours.ImputeMean().Standardize(), Site.Trim().Treatment("A"))
            .Then(Regressors.Ridge(1)).Fit(train, Col.Named<double>("privateResponse"), cancellationToken: Token);
        var bytes = Save(fit);
        Array.Clear(hours);
        Array.Clear(response);
        Array.Clear(sites);

        var (manifest, arrays) = Parts(bytes);
        Assert.Equal("derived", (string?)manifest["trainingData"]);
        Assert.Equal(s_versionTwo, manifest["content"]!.ToJsonString());
        Assert.Equal(Arrays.Select(a => a.Name), arrays.Keys);
        var expected = fit.Predict(Visits);
        AssertSameBits(expected, Load(bytes).Predict(Visits));
        AssertSameBits(expected, Load(Save(fit)).Predict(Visits));
    }

    [Fact]
    public void EachScalerRetainsItsOwnRoundingCorrectionsAndInputUnits()
    {
        const double a = 9007199254740992;
        const double b = 5 * double.Epsilon;
        ReadOnlyDataFrame train =
        [
            ReadOnlySeries.Create([a, a + 2, a, a + 2], "hours"),
            ReadOnlySeries.Create([0d, 0, b, b], "tiny"),
            ReadOnlySeries.Create([0d, double.NaN, 1, 2], "raw"),
            ReadOnlySeries.Create([1d, 2, 3, 4], "score"),
        ];
        var fitted = Features.Combine(Hours.ImputeMean().Standardize(),
            Col.Named<double>("tiny").ImputeMean().Standardize(), Col.Named<double>("raw").ImputeMean())
            .Then(Regressors.Ridge(0.5, penalizeIntercept: true)).Fit(train, Score, cancellationToken: Token);
        var loaded = Load(Save(fitted));
        Assert.True(loaded.Model.PenalizeIntercept);
        Assert.Equal(0.5, loaded.Model.Penalty);
        var raw = Assert.IsType<FittedNumericFeature>(loaded.Encoder.Features[2]);
        Assert.Equal(1, raw.FillValue);
        Assert.Null(raw.Standardizer);
        ReadOnlyDataFrame query =
        [
            ReadOnlySeries.Create([double.NaN, 3d, 1], "raw"),
            ReadOnlySeries.Create([b, 0, double.NaN], "tiny"),
            ReadOnlySeries.Create([a, a + 2, double.NaN], "hours"),
        ];
        var before = fitted.Encoder.Transform(query);
        var after = loaded.Encoder.Transform(query);
        for (var i = 0; i < query.RowCount; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                Assert.Equal(BitConverter.DoubleToInt64Bits(before[i, j]), BitConverter.DoubleToInt64Bits(after[i, j]));
            }
        }

        AssertSameBits(fitted.Predict(query), loaded.Predict(query));
    }

    [Fact]
    public void TreatmentKeepsTheComparerReferenceAndReservedIndicator()
    {
        var levels = new HashSet<string>(["X", "a", "B"], StringComparer.OrdinalIgnoreCase);
        ReadOnlyDataFrame training =
        [
            ReadOnlySeries.Create(["X", "a", "x", "A"], "site", ReadOnlyCategorySet.Create(levels)),
            ReadOnlySeries.Create([1d, 2, 3, 4], "score"),
        ];
        var fit = Features.Combine(Site.Trim().Treatment("A", ["X", "a", "B"], unknownLevel: "other"))
            .Then(Regressors.Ridge(1)).Fit(training, Score, cancellationToken: Token);
        var loaded = Load(Save(fit));
        var query = Categories(["x", " A ", "new", "b"], StringComparer.OrdinalIgnoreCase);
        AssertSameBits(fit.Predict(query), loaded.Predict(query));
        var feature = Assert.IsType<FittedTreatmentFeature>(Assert.Single(loaded.Encoder.Features));
        Assert.Equal(["X", "a", "B", "other"], feature.Levels.Keys);
        Assert.Equal("other", feature.UnknownLevel);
        Assert.Equal("a", feature.ReferenceLevel);
        Assert.Equal(["site[X]", "site[B]", "site[other]"], loaded.Encoder.Columns.Select(column => column.DisplayName));
        Assert.Equal(fit.Encoder.Columns.Select(column => column.Index), loaded.Encoder.Columns.Select(column => column.Index));
        var design = loaded.Encoder.Transform(query);
        Assert.Equal(1, design[0, 0]);
        Assert.Equal(1, design[2, 2]);
        Assert.Equal(1, design[3, 1]);
        Assert.Throws<ArgumentException>(() => loaded.Predict(Categories(["x"], StringComparer.Ordinal)));
    }

    [Fact]
    public void AConstantPredictorNeedsNoSums()
    {
        ReadOnlyDataFrame data = [ReadOnlySeries.Create([2d, 2], "hours"), ReadOnlySeries.Create([1d, 5], "score")];
        var fit = Features.Combine(Hours.ImputeMean()).Then(Regressors.Ridge(1)).Fit(data, Score, cancellationToken: Token);
        Assert.Equal(SavedTrainingData.None, fit.TrainingData);
        var loaded = Load(Save(fit));
        Assert.Equal(SavedTrainingData.None, loaded.TrainingData);
        AssertSameBits([3, 3], loaded.Predict(Visits));
    }

    [Theory]
    [InlineData("frame-ridge", "not-a-frame", "UnknownFormat")]
    [InlineData("version\":1,", "version\":3,", "UnknownVersion")]
    [InlineData("pipelineVersion\":2", "pipelineVersion\":3", "UnknownVersion")]
    [InlineData("design-schema\",\"version\":1", "design-schema\",\"version\":4", "UnknownVersion")]
    [InlineData("hours\",\"version\":1", "hours\",\"version\":2", "UnknownVersion")]
    [InlineData("imputeMean", "custom", "UnknownStep")]
    [InlineData("standardizer", "custom", "UnknownStep")]
    [InlineData("trimTreatment", "custom", "UnknownStep")]
    [InlineData("kind\":\"ridge", "kind\":\"classifier", "UnknownStep")]
    [InlineData("features\":2", "features\":2147483647", "LimitExceeded")]
    [InlineData("features\":2", "features\":3", "DimensionMismatch")]
    [InlineData("site[B]", "hours", "RepeatedKey")]
    [InlineData("site[B]", "site[A]", "InvalidValue")]
    [InlineData("keys\":[\"A\",\"B\"]", "keys\":[\"B\",\"A\"]", "InvalidValue")]
    [InlineData("type\":\"string", "type\":\"custom", "UnknownType")]
    [InlineData("keys\":[\"A\",\"B\"]", "keys\":[\" A \",\"B\"]", "InvalidValue")]
    [InlineData("terms\":[[0],[1]]", "terms\":[[0],[1],[0,1]]", "DimensionMismatch")]
    [InlineData("intercept\":false", "intercept\":true", "DimensionMismatch")]
    [InlineData("{\"input\":\"site\",\"version\":1,\"kind\":\"trimTreatment\",\"unknownLast\":false},", "", "DimensionMismatch")]
    [InlineData("name\":\"site", "name\":\"hours", "InvalidValue")]
    [InlineData("input\":\"site", "input\":\"hours", "InvalidValue")]
    [InlineData("[[0],[1]]", "[[1],[0]]", "InvalidValue")]
    [InlineData("center\":0", "center\":2", "InvalidValue")]
    [InlineData("ordinal", "custom", "UnsupportedComparer")]
    [InlineData("keys\":[\"A\",\"B\"]", "keys\":[\"A\",\"A\"]", "RepeatedKey")]
    [InlineData("unknownLast\":false", "unknownLast\":true,\"extra\":1", "UnknownField")]
    public void RejectsInconsistentContentWithAValidChecksum(string original, string replacement, string word)
    {
        var changed = VersionOne.Replace(original, replacement, StringComparison.Ordinal);
        Assert.NotEqual(VersionOne, changed);
        AssertWord(word, () => Load(Wrap("derived", changed, Arrays)));
    }

    [Fact]
    public void AReservedIndicatorCannotBeTheReference()
    {
        var changed = VersionOne.Replace("unknownLast\":false", "unknownLast\":true", StringComparison.Ordinal)
            .Replace("reference\":0", "reference\":1", StringComparison.Ordinal)
            .Replace("site[B]", "site[A]", StringComparison.Ordinal);
        AssertWord("InvalidValue", () => Load(Wrap("derived", changed, Arrays)));
    }

    [Fact]
    public void AContinuousNameCanCollideWithAnEncodedName()
    {
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create(["A", "B"], "site"),
            ReadOnlySeries.Create([0d, 1], "site[B]"),
            ReadOnlySeries.Create([1d, 2], "score"),
        ];
        var fit = Features.Combine(Site.Trim().Treatment("A"), Col.Named<double>("site[B]").ImputeMean())
            .Then(Regressors.Ridge(1)).Fit(data, Score, cancellationToken: Token);
        using var output = new MemoryStream();
        var error = Assert.Throws<NotSupportedException>(() => fit.Save(output));
        Assert.StartsWith("RepeatedKey.", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void RejectsMissingOrInconsistentArraysAndIncorrectTrainingDeclarations()
    {
        var arrays = Arrays;
        arrays[0] = Vector<double>("input0.means", 0, 1);
        AssertWord("DimensionMismatch", () => Load(Wrap("derived", VersionOne, arrays)));
        arrays[0] = Vector<double>("input0.means", double.NaN);
        AssertWord("InvalidValue", () => Load(Wrap("derived", VersionOne, arrays)));
        arrays = Arrays;
        arrays[1] = Vector<double>("input0.scales", 0);
        AssertWord("InvalidValue", () => Load(Wrap("derived", VersionOne, arrays)));
        arrays = Arrays;
        arrays[2] = Vector<double>("coefficients", 1, 2);
        AssertWord("DimensionMismatch", () => Load(Wrap("derived", VersionOne, arrays)));
        AssertWord("InvalidValue", () => Load(Wrap("none", VersionOne, Arrays)));
        AssertWord("InvalidReference", () => Load(Wrap("derived", VersionOne, Arrays[1..])));
    }

    [Theory]
    [InlineData(1, double.Epsilon, double.Epsilon)]
    [InlineData(0, 1, double.Epsilon)]
    [InlineData(0, double.Epsilon, 2)]
    public void ConvertedMeansAndScalesMustBeRepresentable(double mean, double scale, double multiplier)
    {
        // Each number is finite. Changing units makes the mean or scale infinite, or rounds the scale to zero.
        var content = VersionOne.Replace("""{"kind":"standardizer",""",
            """{"kind":"standardizer","multipliers":{"array":"units"},""", StringComparison.Ordinal);
        var arrays = Arrays;
        arrays[0] = Vector("input0.means", mean);
        arrays[1] = Vector("input0.scales", scale);
        var bytes = Wrap("derived", content, [.. arrays, Vector("units", multiplier)]);
        AssertWord("InvalidValue", () => Load(bytes));
    }

    [Fact]
    public void TheSavedScalerMustBeAbleToTransformItsOwnFill()
    {
        // The replacement for a missing observation is a fitted mean. It must be usable at prediction time.
        var content = VersionOne.Replace("\"fill\":1", "\"fill\":1.7976931348623157e308", StringComparison.Ordinal);
        AssertWord("InvalidValue", () => Load(Wrap("derived", content, Arrays)));
    }

    [Fact]
    public void RejectsTruncationCorruptionAndTrailingBytes()
    {
        var bytes = Wrap("derived", VersionOne, Arrays);
        foreach (var length in new[] { 0, 7, 128, bytes.Length - 1 })
        {
            AssertWord("Truncated", () => Load(bytes[..length]));
        }

        AssertWord("TrailingData", () => Load([.. bytes, 0]));
        bytes[^1] ^= 1;
        AssertWord("Damaged", () => Load(bytes));
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedBytesGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the manifest or of the arrays, then add a correct checksum.
        var random = new Philox(seed);
        var file = Wrap("derived", VersionOne, Arrays);
        var manifest = 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(file);
        var arrays = file.Length - 32 - (int)Arrays.Sum(array => array.ByteLength);
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var bytes = file.ToArray();
            Change(bytes, random.NextDouble() < 0.5 ? arrays : manifest, 1 + (round % 3), random);
            FittedFrameRidge loaded;
            try
            {
                using var stream = new MemoryStream(bytes);
                loaded = FittedFrameRidge.Load(stream);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            // The name of a column or a category can change, and the frame then does not fit the model.
            var error = Record.Exception(() => loaded.Predict(Visits));
            Assert.True(error is null or OverflowException or FormatException or ArgumentException, error?.ToString());
        }

        Assert.InRange(loads, 100, 2900);
    }

    [Fact]
    public void LimitsApplyInBothDirectionsBeforeWriting()
    {
        var bytes = Wrap("derived", VersionOne, Arrays);
        var model = Load(bytes);
        SavedFileLimits[] limits =
        [
            new() { MaxColumns = 1 }, new() { MaxArrays = 3 }, new() { MaxDepth = 2 },
            new() { MaxHeaderBytes = 64 }, new() { MaxFileBytes = bytes.Length - 1 }, new() { MaxManifestBytes = 50 },
        ];
        foreach (var limit in limits)
        {
            using var output = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => model.Save(output, limit));
            Assert.StartsWith("LimitExceeded.", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, output.Length);
            AssertWord("LimitExceeded", () => Load(bytes, limit));
        }
    }

    [Fact]
    public void AnUnsupportedComparerLeavesTheDestinationUntouched()
    {
        var data = Categories(["A", "B"], StringComparer.InvariantCulture)
            .WithColumn(ReadOnlySeries.Create([1d, 2], "score"));
        var fit = Features.Combine(Site.Trim().Treatment("A")).Then(Regressors.Ridge(1))
            .Fit(data, Score, cancellationToken: Token);
        using var destination = new MemoryStream();
        destination.WriteByte(123);
        var error = Assert.Throws<NotSupportedException>(() => fit.Save(destination));
        Assert.StartsWith("UnsupportedComparer.", error.Message, StringComparison.Ordinal);
        Assert.Equal([123], destination.ToArray());
    }

    private static ReadOnlyDataFrame Categories(string[] values, StringComparer comparer) =>
        [ReadOnlySeries.Create(values, "site", ReadOnlyCategorySet.Create(new HashSet<string>(values, comparer)))];

    private static byte[] Save(FittedFrameRidge model)
    {
        using var output = new MemoryStream();
        model.Save(output);
        Assert.Equal(output.Length, output.Position);
        return output.ToArray();
    }

    private static FittedFrameRidge Load(byte[] bytes, SavedFileLimits? limits = null)
    {
        using var input = new MemoryStream(bytes);
        return FittedFrameRidge.Load(input, limits);
    }
}
