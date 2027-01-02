// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class SavedFrameMultinomialLogisticTests
{
    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<string> Site = Col.Named<string>("site");
    private static readonly ColumnRef<string> Outcome = Col.Named<string>("arrival");
    // The order is not alphabetical, so a reader that sorts the classes fails.
    private static readonly ClassLabels s_classes = new("on time", "late", "missed");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Query =>
    [
        ReadOnlySeries.Create([" C ", "A", " B "], "site"),
        ReadOnlySeries.Create([double.NaN, 0d, 2], "hours"),
    ];

    private static FittedFrameMultinomialLogistic Fit(string? unknown = "Other")
    {
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([0d, 2, double.NaN, 2, 1, 3], "hours"),
            ReadOnlySeries.Create(["A", " B ", " A", "B", "A", "B"], "site"),
            ReadOnlySeries.Create(["late", "on time", "missed", "on time", "late", "missed"], "arrival"),
            ReadOnlySeries.Create(["id01", "id02", "id03", "id04", "id05", "id06"], "person"),
        ];
        var features = Features.Combine(Hours.ImputeMean().Standardize(),
            Site.Trim().Treatment("A", unknownLevel: unknown));
        return features.Then(Classifiers.MultinomialLogistic(s_classes, penalty: 1))
            .Fit(data, Outcome, splitKey: Col.Named<string>("person"), cancellationToken: Token);
    }

    // Every site has each outcome once, so the scores stay zero and every probability is exactly a third.
    private static FittedFrameMultinomialLogistic FitTie()
    {
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([1d, 1, 1, 3, 3, 3], "hours"),
            ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B"], "site"),
            ReadOnlySeries.Create(["late", "missed", "on time", "on time", "late", "missed"], "arrival"),
        ];
        var features = Features.Combine(Hours.ImputeMean().Standardize(),
            Site.Trim().Treatment("A", unknownLevel: "Other"));
        return features.Then(Classifiers.MultinomialLogistic(s_classes, penalty: 1))
            .Fit(data, Outcome, cancellationToken: Token);
    }

    private static double[] Values(FittedFrameMultinomialLogistic model, ReadOnlyDataFrame data)
    {
        var values = new double[data.RowCount * model.Classes.Count];
        model.PredictProbabilitiesInto(data, values);
        return values;
    }

    [Fact]
    public void VersionOneUsesTheSavedCentersAndTheDeclaredOrder()
    {
        // This fixture is independent of the writer. The scores are 0, d ln 2 and -d ln 2 for d = hours - 2.
        const string Content = """
            {
              "format":"axiotypic.frame-multinomial-logistic","version":1,"features":1,"elementType":"float64",
              "pipelineVersion":2,
              "schema":{
                "format":"axiotypic.design-schema","version":1,"intercept":false,
                "inputs":[{"name":"hours","kind":"continuous","type":"float64","center":0,"divisor":1}],
                "terms":[[0]],"columns":["hours"]
              },
              "classes":["on time","late","missed"],"tieRule":"firstDeclared",
              "steps":[
                {"input":"hours","version":1,"kind":"imputeMean","fill":2},
                {"kind":"multinomialLogistic","penalty":1,"centerScores":{"array":"centerScores"},
                 "centers":{"array":"centers"},"slopes":{"array":"slopes"},"iterations":3,"errorBound":0.000001}
              ]
            }
            """;
        var slope = Math.Log(2);
        var bytes = Wrap("none", Content,
        [
            Vector<double>("centerScores", 0, 0, 0), Vector<double>("centers", 2),
            Matrix("slopes", 3, 1, 0, slope, -slope),
        ]);
        var loaded = Load(bytes);
        Assert.Equal(s_classes, loaded.Classes);
        ReadOnlyDataFrame query = [ReadOnlySeries.Create([3d, 2, double.NaN, 0], "hours")];
        double[] expected = [2d / 7, 4d / 7, 1d / 7, 1d / 3, 1d / 3, 1d / 3, 1d / 3, 1d / 3, 1d / 3, 4d / 21, 1d / 21, 16d / 21];
        Assert.All(expected.Zip(Values(loaded, query)), pair => Assert.Equal(pair.First, pair.Second, 1e-15));
        Assert.Equal(["late", "on time", "on time", "missed"], loaded.PredictLabels(query));
        AssertSameBits(Values(loaded, query), Values(Load(Save(loaded)), query));
    }

    [Fact]
    public void TheFileKeepsTheFittedRulesAndNoOutcomeOrSplitColumn()
    {
        var original = Fit();
        var bytes = Save(original);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.frame-multinomial-logistic", 1, SavedTrainingData.None, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
        var (manifest, arrays) = Parts(bytes);
        var fields = manifest.ToJsonString();
        foreach (var name in new[] { "arrival", "person", "id01" })
        {
            Assert.DoesNotContain(name, fields, StringComparison.Ordinal);
        }

        Assert.Equal(["centerScores", "centers", "input0.means", "input0.scales", "slopes"],
            arrays.Keys.Where(key => !key.EndsWith("Remainders", StringComparison.Ordinal)
                && !key.EndsWith("Multipliers", StringComparison.Ordinal)).Order(StringComparer.Ordinal));

        stream.Position = 0;
        var loaded = FittedFrameMultinomialLogistic.Load(stream);
        Assert.True(stream.CanRead);
        Assert.Equal(stream.Length, stream.Position);
        Assert.Equal(SavedTrainingData.None, loaded.TrainingData);
        Assert.Equal(["on time", "late", "missed"], loaded.Classes.Labels);
        Assert.Equal(["hours", "site"], loaded.Inputs.Select(input => input.Name));
        Assert.Equal(original.Model.Penalty, loaded.Model.Penalty);
        Assert.Equal(original.Model.Iterations, loaded.Model.Iterations);
        Assert.Equal(original.Model.ErrorBound, loaded.Model.ErrorBound);
        AssertSameBits([.. original.Model.Intercepts], [.. loaded.Model.Intercepts]);

        var hours = Assert.IsType<FittedNumericFeature>(loaded.Encoder.Features[0]);
        Assert.Equal(1.6, hours.FillValue, 1e-14);
        var site = Assert.IsType<FittedTreatmentFeature>(loaded.Encoder.Features[1]);
        Assert.Equal(["A", "B", "Other"], site.Levels.Keys);
        Assert.Equal("Other", site.UnknownLevel);
        Assert.Equal("A", site.ReferenceLevel);
        Assert.Equal(["hours", "site[B]", "site[Other]"], loaded.Encoder.Columns.Select(column => column.DisplayName));
        AssertSameBits(Values(original, Query), Values(loaded, Query));
        Assert.Equal(original.PredictLabels(Query), loaded.PredictLabels(Query));
        Assert.Equal(bytes, Save(loaded));
    }

    [Fact]
    public void VersionOneHoldsEveryRuleForANumericColumn()
    {
        // The formats for ridge and for two labels need version 2 for a median, a range or quartiles.
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([1d, 3, 5, 7, 900, double.NaN], "hours"),
            ReadOnlySeries.Create([20d, 80, double.NaN, 40, 60, 50], "age"),
            ReadOnlySeries.Create([1d, 2, double.NaN, 2, 3, 40], "visits"),
            ReadOnlySeries.Create(["late", "on time", "missed", "on time", "late", "missed"], "arrival"),
        ];
        var original = Features.Combine(Hours.ImputeMedian().ScaleByInterquartileRange(),
            Col.Named<double>("age").ImputeMean().ScaleByRange(), Col.Named<double>("visits").ImputeMedian())
            .Then(Classifiers.MultinomialLogistic(s_classes, penalty: 1)).Fit(data, Outcome, cancellationToken: Token);
        var loaded = Load(Save(original));

        // Filled hours are 1, 3, 5, 5, 7 and 900, with quartiles 3.5 and 6.5. The mean age is 50.
        Assert.Equal([(5, NumericScaling.InterquartileRange, 5, 3), (50, NumericScaling.Range, 20, 60), (2, NumericScaling.None, 0, 1)],
            loaded.Encoder.Features.Cast<FittedNumericFeature>()
                .Select(feature => (feature.FillValue, feature.Scaling, feature.Center, feature.Scale)));
        AssertSameBits(Values(original, data), Values(loaded, data));
    }

    [Fact]
    public void WithoutAReservedLevelAnUnseenSiteStillFails()
    {
        var loaded = Load(Save(Fit(unknown: null)));
        var destination = new double[9];
        var error = Assert.Throws<ArgumentException>(() => loaded.PredictProbabilitiesInto(Query, destination));
        Assert.Contains("site", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 0", error.Message, StringComparison.Ordinal);
        Assert.All(destination, value => Assert.Equal(0, value));
    }

    [Fact]
    public void ReadersRejectTheFilesOfOtherModels()
    {
        var several = Save(Fit());
        AssertWord("UnknownFormat", () => FittedFrameLogistic.Load(new MemoryStream(several)));
        AssertWord("UnknownFormat", () => FittedFrameRidge.Load(new MemoryStream(several)));
        AssertWord("UnknownFormat", () => MultinomialLogisticClassificationModel.Load(new MemoryStream(several)));

        var data = Query.WithColumn(ReadOnlySeries.Create([0d, 1, 0], "returned"));
        using var binary = new MemoryStream();
        Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(1))
            .Fit(data, Col.Named<double>("returned"), cancellationToken: Token).Save(binary);
        AssertWord("UnknownFormat", () => Load(binary.ToArray()));
        using var alone = new MemoryStream();
        Fit().Model.Save(alone);
        AssertWord("UnknownFormat", () => Load(alone.ToArray()));
    }

    [Fact]
    public void TheLastStepAndTheClassesAgreeWithTheStandaloneClassifier()
    {
        var fit = Fit();
        using var stream = new MemoryStream();
        fit.Model.Save(stream);
        var reference = Parts(stream.ToArray()).Manifest["content"]!;
        var content = Parts(Save(fit)).Manifest["content"]!;
        Assert.True(JsonNode.DeepEquals(reference["classes"], content["classes"]));
        Assert.True(JsonNode.DeepEquals(reference["tieRule"], content["tieRule"]));
        Assert.True(JsonNode.DeepEquals(reference["steps"]![0], content["steps"]![2]));
    }

    [Theory]
    [InlineData("\"on time\",\"late\",\"missed\"", "\"on time\",\"late\",\"on time\"", "RepeatedKey")]
    [InlineData("\"on time\",\"late\",\"missed\"", "\"on time\",\"late\"", "DimensionMismatch")]
    [InlineData("\"on time\",\"late\",\"missed\"", "\"on time\",\"late\",\"missed\",\"other\"", "DimensionMismatch")]
    [InlineData("\"on time\",\"late\",\"missed\"", "\"on time\"", "InvalidValue")]
    [InlineData("\"on time\",\"late\",\"missed\"", "\"on time\",\"late\",\" \"", "InvalidValue")]
    [InlineData("\"on time\",\"late\",\"missed\"", "\"on time\",\"late\",3", "InvalidValue")]
    [InlineData("\"tieRule\":\"firstDeclared\"", "\"tieRule\":\"lastDeclared\"", "InvalidValue")]
    [InlineData("\"tieRule\":\"firstDeclared\",", "", "MissingField")]
    [InlineData("\"tieRule\":", "\"labelRule\":{},\"tieRule\":", "UnknownField")]
    [InlineData("\"kind\":\"multinomialLogistic\"", "\"kind\":\"logistic\"", "UnknownStep")]
    [InlineData("\"kind\":\"multinomialLogistic\"", "\"kind\":\"classShares\"", "UnknownStep")]
    [InlineData("-logistic\",\"version\":1", "-logistic\",\"version\":2", "UnknownVersion")]
    [InlineData("\"pipelineVersion\":2", "\"pipelineVersion\":3", "UnknownVersion")]
    [InlineData("\"input\":\"site\"", "\"input\":\"hours\"", "InvalidValue")]
    [InlineData("\"features\":3", "\"features\":4", "DimensionMismatch")]
    [InlineData("\"trainingData\":\"none\"", "\"trainingData\":\"rows\"", "InvalidValue")]
    [InlineData("\"trainingData\":\"none\"", "\"trainingData\":\"derived\"", "InvalidValue")]
    public void InvalidFieldsAreRejectedEvenWithAValidChecksum(string from, string to, string word)
    {
        var (manifest, arrays) = Parts(Save(Fit()));
        var json = manifest.ToJsonString();
        Assert.Contains(from, json, StringComparison.Ordinal);
        var bytes = Raw(json.Replace(from, to, StringComparison.Ordinal), [.. arrays.Values]);
        AssertWord(word, () => Load(bytes));
    }

    [Fact]
    public void ARepeatedClassIsRejectedWithoutItsLabel()
    {
        var (manifest, arrays) = Parts(Save(Fit()));
        var json = manifest.ToJsonString().Replace("\"on time\",\"late\",\"missed\"",
            "\"Sam Smith\",\"late\",\"Sam Smith\"", StringComparison.Ordinal);
        var error = Assert.Throws<FormatException>(() => Load(Raw(json, [.. arrays.Values])));
        Assert.StartsWith("RepeatedKey. ", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Sam", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryCoefficientArrayMustBeFiniteAndMatchTheClassesAndColumns()
    {
        var (manifest, arrays) = Parts(Save(Fit()));
        var fields = manifest.ToJsonString();
        void Check(string word, SavedArray array) => AssertWord(word, () => Load(Raw(fields,
            [.. arrays.Values.Where(other => other.Name != array.Name), array])));
        Check("DimensionMismatch", Vector<double>("centerScores", 1, 2));
        Check("DimensionMismatch", Vector<double>("centers", 1, 2, 3, 4));
        Check("DimensionMismatch", Vector<double>("slopes", 1, 2, 3, 4, 5, 6, 7, 8, 9));
        Check("DimensionMismatch", Matrix("slopes", 3, 4, new double[12]));
        Check("InvalidValue", Vector<double>("centerScores", 1, double.NaN, 3));
        Check("InvalidValue", Vector<double>("centers", 1, double.PositiveInfinity, 3));
        Check("InvalidValue", Matrix("slopes", 3, 3, 0, 0, 0, 0, double.NaN, 0, 0, 0, 0));
    }

    [Fact]
    public void LimitsApplyBeforeWritingOrPredicting()
    {
        var model = Fit();
        var bytes = Save(model);
        SavedFileLimits[] limits =
        [
            new() { MaxColumns = 2 }, new() { MaxArrays = 3 }, new() { MaxFileBytes = bytes.Length - 1 },
        ];
        foreach (var limit in limits)
        {
            using var destination = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => model.Save(destination, limit));
            Assert.StartsWith("LimitExceeded.", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, destination.Length);
            AssertWord("LimitExceeded", () => Load(bytes, limit));
        }

        Assert.Throws<ArgumentNullException>("destination", () => model.Save(null!));
        Assert.Throws<ArgumentNullException>("source", () => FittedFrameMultinomialLogistic.Load(null!));
        AssertWord("Truncated", () => Load(bytes[..^1]));
        AssertWord("TrailingData", () => Load([.. bytes, 1]));
        bytes[^1] ^= 1;
        AssertWord("Damaged", () => Load(bytes));
    }

    // The F# project runs this test as either writer or reader in a fresh process.
    // Run on its own, the same test checks an in-memory round trip.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Exchange(bool tie)
    {
        var name = tie ? ".tie" : ".fit";
        if (Environment.GetEnvironmentVariable("AXIOTYPIC_FRAME_READ") is { } input)
        {
            Check(File.ReadAllBytes(input + name), File.ReadAllBytes(input + name + ".bits"),
                File.ReadAllLines(input + name + ".labels"));
            return;
        }

        var fitted = tie ? FitTie() : Fit();
        var bytes = Save(fitted);
        var probabilities = Bits(fitted);
        var labels = fitted.PredictLabels(Query);
        if (Environment.GetEnvironmentVariable("AXIOTYPIC_FRAME_WRITE") is { } output)
        {
            File.WriteAllBytes(output + name, bytes);
            File.WriteAllBytes(output + name + ".bits", probabilities);
            File.WriteAllLines(output + name + ".labels", labels);
        }

        Check(bytes, probabilities, labels);

        void Check(byte[] file, byte[] expected, string[] expectedLabels)
        {
            var loaded = Load(file);
            Assert.Equal(["on time", "late", "missed"], loaded.Classes.Labels);
            Assert.Equal(["hours", "site"], loaded.Inputs.Select(column => column.Name));
            Assert.Equal(expected, Bits(loaded));
            Assert.Equal(expectedLabels, loaded.PredictLabels(Query));
            var values = Values(loaded, Query);
            if (tie)
            {
                Assert.All(values, value => Assert.Equal(1d / 3, value));
                Assert.All(expectedLabels, label => Assert.Equal("on time", label));
            }
            else
            {
                Assert.NotEqual(values[0], values[1]);
                Assert.True(expectedLabels.Distinct().Count() > 1);
            }
        }
    }

    private static SavedArray Matrix(string name, int rows, int columns, params double[] values) =>
        SavedArray.Create<double>(name, values, rows, columns);

    private static byte[] Bits(FittedFrameMultinomialLogistic model) =>
        [.. Values(model, Query).SelectMany(BitConverter.GetBytes)];

    private static byte[] Save(FittedFrameMultinomialLogistic model)
    {
        using var stream = new MemoryStream();
        model.Save(stream);
        Assert.True(stream.CanWrite);
        return stream.ToArray();
    }

    private static FittedFrameMultinomialLogistic Load(byte[] bytes, SavedFileLimits? limits = null)
    {
        using var stream = new MemoryStream(bytes);
        return FittedFrameMultinomialLogistic.Load(stream, limits);
    }
}
