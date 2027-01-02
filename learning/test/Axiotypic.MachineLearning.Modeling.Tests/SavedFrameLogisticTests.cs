// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class SavedFrameLogisticTests
{
    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<string> Site = Col.Named<string>("site");
    private static readonly ColumnRef<double> Outcome = Col.Named<double>("returned");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyDataFrame Query =>
    [
        ReadOnlySeries.Create([" C ", "A", " B "], "site"),
        ReadOnlySeries.Create([double.NaN, 0d, 2], "hours"),
        ReadOnlySeries.Create([90, double.NaN, 30], "age"),
    ];

    private static FittedFrameLogistic Fit(string? unknown = "Other", LabelRule? rule = null)
    {
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([0d, 2, double.NaN, 2], "hours"),
            ReadOnlySeries.Create(["A", " B ", " A", "B"], "site"),
            ReadOnlySeries.Create([0d, 1, 1, 0], "returned"),
            ReadOnlySeries.Create(["id01", "id02", "id03", "id04"], "person"),
        ];
        var features = Features.Combine(Hours.ImputeMean().Standardize(),
            Site.Trim().Treatment("A", unknownLevel: unknown));
        return features.Then(Classifiers.Logistic(1, rule)).Fit(data, Outcome, splitKey: Col.Named<string>("person"),
            cancellationToken: Token);
    }

    [Fact]
    public void VersionOneUsesTheSavedCenterAndOriginalLabels()
    {
        // This fixture is independent of the writer. The log odds are (hours - 2) / 2.
        const string Content = """
            {
              "format":"axiotypic.frame-logistic","version":1,"features":1,"elementType":"float64","pipelineVersion":2,
              "schema":{
                "format":"axiotypic.design-schema","version":1,"intercept":false,
                "inputs":[{"name":"hours","kind":"continuous","type":"float64","center":0,"divisor":1}],
                "terms":[[0]],"columns":["hours"]
              },
              "labelRule":{"positiveLabel":4,"negativeLabel":-3,"threshold":0.5,"tieIsPositive":false},
              "steps":[
                {"input":"hours","version":1,"kind":"imputeMean","fill":2},
                {"kind":"logistic","penalty":1,"centerLogOdds":0,"centers":{"array":"centers"},
                 "slopes":{"array":"slopes"},"iterations":3,"errorBound":0.000001}
              ]
            }
            """;
        var bytes = Wrap("none", Content, [Vector<double>("centers", 2), Vector<double>("slopes", 0.5)]);
        var loaded = Load(bytes);
        ReadOnlyDataFrame query = [ReadOnlySeries.Create([0d, 2, double.NaN, 4], "hours")];
        Assert.Equal([-1d, 0, 0, 1], loaded.PredictLogOdds(query));
        Assert.Equal([-3d, -3, -3, 4], loaded.PredictLabels(query));
        AssertSameBits(loaded.PredictProbabilities(query), Load(Save(loaded)).PredictProbabilities(query));
    }

    [Fact]
    public void TheFileKeepsTheFittedRulesAndNoOutcomeOrSplitColumn()
    {
        var original = Fit();
        var bytes = Save(original);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.frame-logistic", 2, SavedTrainingData.None, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
        var (manifest, arrays) = Parts(bytes);
        var fields = manifest.ToJsonString();
        Assert.DoesNotContain("returned", fields, StringComparison.Ordinal);
        Assert.DoesNotContain("person", fields, StringComparison.Ordinal);
        Assert.DoesNotContain("id01", fields, StringComparison.Ordinal);
        Assert.Contains("slopes", arrays.Keys);
        Assert.Contains("centers", arrays.Keys);

        stream.Position = 0;
        var loaded = FittedFrameLogistic.Load(stream);
        Assert.True(stream.CanRead);
        Assert.Equal(stream.Length, stream.Position);
        Assert.Equal(SavedTrainingData.None, loaded.TrainingData);
        Assert.Equal(original.LabelRule, loaded.LabelRule);
        Assert.Equal(original.Model.Penalty, loaded.Model.Penalty);
        Assert.Equal(original.Model.Iterations, loaded.Model.Iterations);
        Assert.Equal(original.Model.ErrorBound, loaded.Model.ErrorBound);
        Assert.Equal(original.Model.Intercept, loaded.Model.Intercept);
        AssertSameBits(original.Model.Slopes.ToArray(), loaded.Model.Slopes.ToArray());

        var hours = Assert.IsType<FittedNumericFeature>(loaded.Encoder.Features[0]);
        Assert.Equal(4d / 3, hours.FillValue, 1e-14);
        Assert.NotNull(hours.Standardizer);
        Assert.Equal(4d / 3, hours.Standardizer.Means[0], 1e-14);
        Assert.Equal(Math.Sqrt(2d / 3), hours.Standardizer.Scales[0], 1e-14);
        var site = Assert.IsType<FittedTreatmentFeature>(loaded.Encoder.Features[1]);
        Assert.Equal(["A", "B", "Other"], site.Levels.Keys);
        Assert.Equal("Other", site.UnknownLevel);
        Assert.Equal("A", site.ReferenceLevel);
        Assert.Equal(["hours", "site[B]", "site[Other]"], loaded.Encoder.Columns.Select(column => column.DisplayName));
        Assert.Equal(1, loaded.Encoder.Transform(Query)[0, 2]);
        Assert.Equal(0.516550, loaded.PredictProbabilities(Query)[0], 1e-6);
        AssertSameBits(original.PredictLogOdds(Query), loaded.PredictLogOdds(Query));
        AssertSameBits(original.PredictProbabilities(Query), loaded.PredictProbabilities(Query));
        AssertSameBits(original.PredictLabels(Query), loaded.PredictLabels(Query));
        Assert.Equal(bytes, Save(loaded));
    }

    [Fact]
    public void TheSharedPredictorReturnsThePositiveLabelProbability()
    {
        var model = Load(Save(Fit(rule: new LabelRule(0, 1, 0.4, false))));
        IFramePredictor predictor = model;
        Assert.Equal(["hours", "site"], predictor.Inputs.Select(input => input.Name));
        Assert.Equal([typeof(double), typeof(string)], predictor.Inputs.Select(input => input.ItemType));
        Assert.All(predictor.Inputs, input => Assert.Equal(PredictorInputRoles.Predictor, input.Roles));
        var expected = model.PredictProbabilities(Query);
        Assert.Equal(1 - 0.516550, expected[0], 1e-6);
        AssertSameBits(expected, predictor.Predict(Query));
        var buffer = new double[Query.RowCount];
        predictor.PredictInto(Query, buffer);
        AssertSameBits(expected, buffer);
        Assert.Empty(predictor.Predict(Query.SliceRows(0, 0)));
    }

    [Fact]
    public void WithoutAReservedLevelAnUnseenSiteStillFails()
    {
        var loaded = Load(Save(Fit(unknown: null)));
        var destination = new double[] { 3, 2, 1 };
        var error = Assert.Throws<ArgumentException>(() => loaded.PredictProbabilitiesInto(Query, destination));
        Assert.Contains("site", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 0", error.Message, StringComparison.Ordinal);
        Assert.Equal([3d, 2, 1], destination);
    }

    [Theory]
    [InlineData(0.5, true, 0)]
    [InlineData(0.5, false, 1)]
    [InlineData(0.4, false, 0)]
    [InlineData(0.6, true, 1)]
    public void AReversedRuleKeepsTheThresholdAndDecisionAtATie(double threshold, bool tieIsPositive, double label)
    {
        var rule = new LabelRule(0, 1, threshold, tieIsPositive);
        ReadOnlyDataFrame rows =
        [
            ReadOnlySeries.Create([3d, 3], "hours"),
            ReadOnlySeries.Create([1d, 0], "returned"),
        ];
        var plan = Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(1, rule));
        var loaded = Load(Save(plan.Fit(rows, Outcome, cancellationToken: Token)));
        Assert.Equal(rule, loaded.LabelRule);
        Assert.All(loaded.PredictProbabilities(Query), p => Assert.Equal(0.5, p));
        Assert.All(loaded.PredictLabels(Query), actual => Assert.Equal(label, actual));
    }

    [Fact]
    public void TheRidgeAndLogisticReadersRejectEachOthersFiles()
    {
        using var logistic = new MemoryStream(Save(Fit()));
        AssertWord("UnknownFormat", () => FittedFrameRidge.Load(logistic));
        var data = Query.WithColumn(ReadOnlySeries.Create([0d, 1, 0], "returned"));
        var plan = Features.Combine(Hours.ImputeMean()).Then(Regressors.Ridge(1));
        using var ridge = new MemoryStream();
        plan.Fit(data, Outcome, cancellationToken: Token).Save(ridge);
        ridge.Position = 0;
        AssertWord("UnknownFormat", () => FittedFrameLogistic.Load(ridge));
    }

    [Fact]
    public void TheLastStepAndRuleAgreeWithTheStandaloneClassifier()
    {
        var fit = Fit(rule: new LabelRule(0, 1, 0.6, false));
        var (frame, _) = Parts(Save(fit));
        using var stream = new MemoryStream();
        fit.Model.Save(stream);
        var (classifier, _) = Parts(stream.ToArray());
        var content = frame["content"]!;
        var reference = classifier["content"]!;
        Assert.True(JsonNode.DeepEquals(reference["labelRule"], content["labelRule"]));
        Assert.True(JsonNode.DeepEquals(reference["steps"]![0], content["steps"]![2]));
    }

    [Theory]
    [InlineData("\"kind\":\"logistic\"", "\"kind\":\"ridge\"", "UnknownStep")]
    [InlineData("\"version\":1,", "\"version\":5,", "UnknownVersion")]
    [InlineData("\"input\":\"site\"", "\"input\":\"hours\"", "InvalidValue")]
    [InlineData("\"name\":\"site\"", "\"name\":\"hours\"", "InvalidValue")]
    [InlineData("site[B]", "hours", "RepeatedKey")]
    [InlineData("site[B]", "site[A]", "InvalidValue")]
    [InlineData("\"A\",\"B\",\"Other\"", "\"B\",\"A\",\"Other\"", "InvalidValue")]
    [InlineData("\"reference\":0", "\"reference\":2", "InvalidValue")]
    [InlineData("\"negativeLabel\":0", "\"negativeLabel\":1", "InvalidValue")]
    [InlineData("\"threshold\":0.5", "\"threshold\":-0.1", "InvalidValue")]
    [InlineData("\"threshold\":0.5", "\"threshold\":1.1", "InvalidValue")]
    [InlineData("\"threshold\":0.5,", "", "MissingField")]
    [InlineData("\"tieIsPositive\":true", "\"tieIsPositive\":0", "InvalidValue")]
    [InlineData("\"features\":3", "\"features\":2147483647", "LimitExceeded")]
    [InlineData("\"features\":3", "\"features\":4", "DimensionMismatch")]
    [InlineData("\"trainingData\":\"none\"", "\"trainingData\":\"rows\"", "InvalidValue")]
    public void InvalidFieldsAreRejectedEvenWithAValidChecksum(string from, string to, string word)
    {
        var (manifest, arrays) = Parts(Save(Fit()));
        var json = manifest.ToJsonString();
        Assert.Contains(from, json, StringComparison.Ordinal);
        var bytes = Raw(json.Replace(from, to, StringComparison.Ordinal), [.. arrays.Values]);
        AssertWord(word, () => Load(bytes));
    }

    [Fact]
    public void BothCoefficientArraysMustBeFiniteAndMatchTheEncodedWidth()
    {
        foreach (var key in new[] { "centers", "slopes" })
        {
            var (manifest, arrays) = Parts(Save(Fit()));
            var fields = manifest.ToJsonString();
            arrays[key] = Vector<double>(key, 1, 2, 3, 4);
            AssertWord("DimensionMismatch", () => Load(Raw(fields, [.. arrays.Values])));
            arrays[key] = Vector<double>(key, 1, double.NaN, 3);
            AssertWord("InvalidValue", () => Load(Raw(fields, [.. arrays.Values])));
        }
    }

    [Fact]
    public void LimitsApplyToEveryIndicatorAndArrayBeforeWritingOrPredicting()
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

        AssertWord("Truncated", () => Load(bytes[..^1]));
        AssertWord("TrailingData", () => Load([.. bytes, 1]));
        bytes[^1] ^= 1;
        AssertWord("Damaged", () => Load(bytes));
    }

    // The F# project runs this test as either writer or reader in a fresh process.
    // Run on its own, the same test checks an in-memory round trip.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Exchange(bool tieIsPositive)
    {
        var name = tieIsPositive ? ".positive" : ".negative";
        if (Environment.GetEnvironmentVariable("AXIOTYPIC_FRAME_READ") is { } input)
        {
            CheckTie(File.ReadAllBytes(input + name), File.ReadAllBytes(input + name + ".bits"));
            return;
        }

        // The rule does not change the fit, so the first row then lies exactly on the threshold.
        var threshold = Fit(rule: new LabelRule(0, 1, 0.4)).PredictProbabilities(Query)[0];
        var fitted = Fit(rule: new LabelRule(0, 1, threshold, tieIsPositive));
        var expected = Outputs(fitted);
        var bytes = Save(fitted);
        if (Environment.GetEnvironmentVariable("AXIOTYPIC_FRAME_WRITE") is { } output)
        {
            File.WriteAllBytes(output + name, bytes);
            File.WriteAllBytes(output + name + ".bits", expected);
        }

        CheckTie(bytes, expected);

        void CheckTie(byte[] file, byte[] outputs)
        {
            var loaded = Load(file);
            var tied = loaded.PredictProbabilities(Query)[0];
            Assert.Equal(1 - 0.516550, tied, 1e-6);
            Assert.Equal(new LabelRule(0, 1, tied, tieIsPositive), loaded.LabelRule);
            Assert.Equal(tieIsPositive ? 0 : 1, loaded.PredictLabels(Query)[0]);
            Assert.Equal(outputs, Outputs(loaded));
        }
    }

    // The same exchange for a model with the rules that use a median, a range and quartiles.
    [Fact]
    public void ExchangeScaled()
    {
        const string Name = ".scaled";
        var rule = new LabelRule(0, 1, 0.4, false);
        if (Environment.GetEnvironmentVariable("AXIOTYPIC_FRAME_READ") is { } input)
        {
            var loaded = Load(File.ReadAllBytes(input + Name));
            Assert.Equal(rule, loaded.LabelRule);
            Assert.Equal(File.ReadAllBytes(input + Name + ".bits"), Outputs(loaded));
            return;
        }

        var fitted = FitScaled(rule);
        var expected = Outputs(fitted);
        var bytes = Save(fitted);
        if (Environment.GetEnvironmentVariable("AXIOTYPIC_FRAME_WRITE") is { } output)
        {
            File.WriteAllBytes(output + Name, bytes);
            File.WriteAllBytes(output + Name + ".bits", expected);
        }

        Assert.Equal(expected, Outputs(Load(bytes)));
    }

    private static FittedFrameLogistic FitScaled(LabelRule rule)
    {
        ReadOnlyDataFrame data =
        [
            ReadOnlySeries.Create([1d, 3, double.NaN, 5, 7, 900], "hours"),
            ReadOnlySeries.Create([20d, 80, double.NaN, 40, 60, 50], "age"),
            ReadOnlySeries.Create([0d, 1, 1, 0, 1, 0], "returned"),
        ];
        var inputs = Features.Combine(Hours.ImputeMedian().ScaleByInterquartileRange(),
            Col.Named<double>("age").ImputeMedian().ScaleByRange());
        return inputs.Then(Classifiers.Logistic(1, rule)).Fit(data, Outcome, cancellationToken: Token);
    }

    private static byte[] Outputs(FittedFrameLogistic fit)
    {
        var query = Query;
        double[] values =
        [
            .. fit.PredictLogOdds(query), .. fit.PredictProbabilities(query), .. fit.PredictLabels(query),
        ];
        return [.. values.SelectMany(BitConverter.GetBytes)];
    }

    private static byte[] Save(FittedFrameLogistic model)
    {
        using var stream = new MemoryStream();
        model.Save(stream);
        Assert.True(stream.CanWrite);
        return stream.ToArray();
    }

    private static FittedFrameLogistic Load(byte[] bytes, SavedFileLimits? limits = null)
    {
        using var stream = new MemoryStream(bytes);
        return FittedFrameLogistic.Load(stream, limits);
    }
}
