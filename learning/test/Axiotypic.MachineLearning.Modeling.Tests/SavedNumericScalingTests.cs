// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class SavedNumericScalingTests
{
    // Written by hand. The log odds are 1 + 2 × (hours - 5) / 4 - 3 × (age - 20) / 60 + 0.5 × (visits - 2).
    private const string VersionTwo =
        """{"format":"axiotypic.frame-logistic","version":2,"features":3,"elementType":"float64","pipelineVersion":2""" +
        ""","schema":{"format":"axiotypic.design-schema","version":1,"intercept":false,"inputs":[""" +
        """{"name":"hours","kind":"continuous","type":"float64","center":0,"divisor":1},""" +
        """{"name":"age","kind":"continuous","type":"float64","center":0,"divisor":1},""" +
        """{"name":"visits","kind":"continuous","type":"float64","center":0,"divisor":1}]""" +
        ""","terms":[[0],[1],[2]],"columns":["hours","age","visits"]}""" +
        ""","labelRule":{"positiveLabel":1,"negativeLabel":0,"threshold":0.5,"tieIsPositive":true},"steps":[""" +
        """{"input":"hours","version":1,"kind":"imputeMedian","fill":5,"scaler":{"kind":"interquartileRangeScaler","center":5,"scale":4}},""" +
        """{"input":"age","version":1,"kind":"imputeMean","fill":50,"scaler":{"kind":"rangeScaler","center":20,"scale":60}},""" +
        """{"input":"visits","version":1,"kind":"imputeMedian","fill":2},""" +
        """{"kind":"logistic","penalty":1,"centerLogOdds":1,"centers":{"array":"centers"},"slopes":{"array":"slopes"}""" +
        ""","iterations":3,"errorBound":0.000001}]}""";

    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<double> Age = Col.Named<double>("age");
    private static readonly ColumnRef<double> Visits = Col.Named<double>("visits");
    private static readonly ColumnRef<double> Outcome = Col.Named<double>("outcome");

    // The same rule for hours in half units, with part of the median in a remainder.
    private static string WithCorrections => VersionTwo.Replace("\"center\":5,\"scale\":4",
        "\"center\":10,\"scale\":8,\"centerRemainder\":2,\"multiplier\":2", StringComparison.Ordinal);

    private static SavedArray[] Arrays => [Vector<double>("centers", 0, 0, 2), Vector<double>("slopes", 2, -3, 0.5)];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static FeaturePlan Plan => Features.Combine(Hours.ImputeMedian().ScaleByInterquartileRange(),
        Age.ImputeMean().ScaleByRange(), Visits.ImputeMedian());

    private static ReadOnlyDataFrame Train =>
    [
        ReadOnlySeries.Create([1d, 3, 5, 7, 900, double.NaN], "hours"),
        ReadOnlySeries.Create([20d, 80, double.NaN, 40, 60, 50], "age"),
        ReadOnlySeries.Create([1d, 2, double.NaN, 2, 3, 40], "visits"),
        ReadOnlySeries.Create([0d, 1, 0, 1, 1, 0], "outcome"),
    ];

    private static ReadOnlyDataFrame Query =>
    [
        ReadOnlySeries.Create([double.NaN, 2, 1], "visits"),
        ReadOnlySeries.Create([80, double.NaN, 1e6], "age"),
        ReadOnlySeries.Create([9, double.NaN, 1e6], "hours"),
    ];

    [Fact]
    public void VersionTwoReadsTheFillAndScaleOfEachColumn()
    {
        var loaded = LoadLogistic(Wrap("none", VersionTwo, Arrays));
        var numeric = loaded.Encoder.Features.Cast<FittedNumericFeature>()
            .Select(feature => (feature.FillValue, feature.Scaling, feature.Center, feature.Scale));
        Assert.Equal([(5, NumericScaling.InterquartileRange, 5, 4), (50, NumericScaling.Range, 20, 60), (2, NumericScaling.None, 0, 1)],
            numeric);
        Assert.Equal([1 + 2 - 3, 1 - 1.5, 1 + 499997.5 - 49999 - 0.5], loaded.PredictLogOdds(Query));
        var (manifest, _) = Parts(Save(loaded.Save));
        Assert.Equal(VersionTwo.Replace("0.000001", "1E-06", StringComparison.Ordinal), manifest["content"]!.ToJsonString());
    }

    [Fact]
    public void BothPredictorsGiveTheSameBitsAfterLoading()
    {
        var ridge = Plan.Then(Regressors.Ridge(0.7)).Fit(Train, Outcome, cancellationToken: Token);
        var loadedRidge = LoadRidge(Save(ridge.Save));
        AssertSameBits(ridge.Predict(Query), loadedRidge.Predict(Query));

        var logistic = Plan.Then(Classifiers.Logistic(0.7)).Fit(Train, Outcome, cancellationToken: Token);
        var loadedLogistic = LoadLogistic(Save(logistic.Save));
        AssertSameBits(logistic.PredictLogOdds(Query), loadedLogistic.PredictLogOdds(Query));

        foreach (var encoder in new[] { ridge.Encoder, loadedRidge.Encoder, loadedLogistic.Encoder })
        {
            // Filled hours are 1, 3, 5, 5, 7 and 900, with quartiles 3.5 and 6.5. The mean age is 50.
            Assert.Equal([(5, 5, 3), (50, 20, 60), (2, 0, 1)], encoder.Features.Cast<FittedNumericFeature>()
                .Select(feature => (feature.FillValue, feature.Center, feature.Scale)));
        }
    }

    [Fact]
    public void AScalerAppliesItsMultiplierThenItsCenterAndRemainder()
    {
        // Nine hours become (2 × 9 - 10 - 2) / 8 = 0.75. The summaries are 10 / 2 and 8 / 2.
        var loaded = LoadLogistic(Wrap("none", WithCorrections, Arrays));
        var feature = Assert.IsType<FittedNumericFeature>(loaded.Encoder.Features[0]);
        Assert.Equal((5, 4), (feature.Center, feature.Scale));
        Assert.Equal(0.75, loaded.Encoder.Transform(Query)[0, 0]);
        var (manifest, _) = Parts(Save(loaded.Save));
        Assert.Equal(WithCorrections.Replace("0.000001", "1E-06", StringComparison.Ordinal), manifest["content"]!.ToJsonString());
    }

    [Fact]
    public void ALoadedScalerKeepsTheDigitsThatItsSummariesLose()
    {
        // Moving both values by 2^53 rounds the median, but must not change a prediction.
        double[]? expected = null;
        foreach (var start in new[] { 0, Math.ScaleB(1, 53) })
        {
            var (fitted, loaded) = SaveAndLoad(start, start + 2);
            ReadOnlyDataFrame query = [ReadOnlySeries.Create([start, start + 2], "hours")];
            expected ??= fitted.Predict(query);
            AssertSameBits(expected, fitted.Predict(query));
            AssertSameBits(expected, loaded.Predict(query));
        }

        Assert.Equal(4d / 3, expected![1], 1e-12);

        // A multiplier keeps a tiny scale, and with it the overflow check.
        var (tiny, tinyLoaded) = SaveAndLoad(0, 3 * double.Epsilon);
        ReadOnlyDataFrame train = [ReadOnlySeries.Create([0, 3 * double.Epsilon], "hours")];
        ReadOnlyDataFrame large = [ReadOnlySeries.Create([Math.ScaleB(7, -52)], "hours")];
        AssertSameBits(tiny.Predict(train), tinyLoaded.Predict(train));
        AssertSameBits(expected, tinyLoaded.Predict(train));
        Assert.Throws<OverflowException>(() => tiny.Encoder.Transform(large));
        Assert.Throws<OverflowException>(() => tinyLoaded.Encoder.Transform(large));

        static (FittedFrameRidge Fitted, FittedFrameRidge Loaded) SaveAndLoad(double low, double high)
        {
            ReadOnlyDataFrame data = [ReadOnlySeries.Create([low, high], "hours"), ReadOnlySeries.Create([0d, 2], "outcome")];
            var fitted = Features.Combine(Hours.ImputeMedian().ScaleByInterquartileRange())
                .Then(Regressors.Ridge(1, penalizeIntercept: true)).Fit(data, Outcome, cancellationToken: Token);
            return (fitted, LoadRidge(Save(fitted.Save)));
        }
    }

    [Theory]
    [InlineData("\"version\":2,\"features\"", "\"version\":3,\"features\"", "UnknownVersion")]
    [InlineData("imputeMedian", "imputeMode", "UnknownStep")]
    [InlineData("rangeScaler\"", "powerScaler\"", "UnknownStep")]
    [InlineData("\"center\":5,", "", "MissingField")]
    [InlineData("\"center\":5,", "\"center\":5,\"median\":5,", "UnknownField")]
    [InlineData("\"center\":5,", "\"center\":\"NaN\",", "InvalidValue")]
    [InlineData("\"scale\":4", "\"scale\":0", "InvalidValue")]
    [InlineData("\"scale\":4", "\"scale\":-4", "InvalidValue")]
    [InlineData("\"scale\":60", "\"scale\":1e999", "InvalidValue")]
    [InlineData("\"fill\":5,", "\"fill\":null,", "InvalidValue")]
    [InlineData("\"fill\":5,\"scaler\":{\"kind\":\"interquartileRangeScaler\",\"center\":5,\"scale\":4}",
        "\"fill\":6,\"scaler\":{\"kind\":\"interquartileRangeScaler\",\"center\":5,\"scale\":5e-324}", "InvalidValue")]
    [InlineData("\"scale\":4", "\"scale\":4,\"centerRemainder\":\"0\"", "InvalidValue")]
    [InlineData("\"scale\":4", "\"scale\":4,\"multiplier\":0", "InvalidValue")]
    [InlineData("\"scale\":4", "\"scale\":4,\"multiplier\":-2", "InvalidValue")]
    [InlineData("\"scale\":4", "\"scale\":4,\"multiplier\":1e-308", "InvalidValue")] // The scale is infinite in hours.
    [InlineData("\"scale\":60", "\"scale\":60,\"centerRemainder\":1", "UnknownField")] // A range has no remainder.
    [InlineData("\"scale\":60", "\"scale\":60,\"multiplier\":2", "UnknownField")]
    public void RejectsInvalidRulesWithAValidChecksum(string from, string to, string word)
    {
        var changed = VersionTwo.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(VersionTwo, changed);
        AssertWord(word, () => LoadLogistic(Wrap("none", changed, Arrays)));
    }

    [Theory]
    [InlineData("\"imputeMean\",\"fill\":5}", "\"imputeMedian\",\"fill\":5}")]
    [InlineData("\"fill\":5}", "\"fill\":5,\"scaler\":{\"kind\":\"rangeScaler\",\"center\":1,\"scale\":8}}")]
    [InlineData("\"fill\":5}", "\"fill\":5,\"scaler\":{\"kind\":\"interquartileRangeScaler\",\"center\":5,\"scale\":4}}")]
    public void VersionOneHasNoneOfTheNewRules(string from, string to)
    {
        var older = VersionTwo.Replace("\"version\":2,\"features\"", "\"version\":1,\"features\"", StringComparison.Ordinal)
            .Replace("imputeMedian", "imputeMean", StringComparison.Ordinal)
            .Replace(""","scaler":{"kind":"interquartileRangeScaler","center":5,"scale":4}""", "", StringComparison.Ordinal)
            .Replace(""","scaler":{"kind":"rangeScaler","center":20,"scale":60}""", "", StringComparison.Ordinal);
        var loaded = LoadLogistic(Wrap("none", older, Arrays));
        Assert.Equal(1 + (2 * 5) - (3 * 80), loaded.PredictLogOdds(Query.WithColumn(
            ReadOnlySeries.Create([double.NaN, 0, 0], "hours")))[0]);

        var changed = older.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(older, changed);
        AssertWord("UnknownStep", () => LoadLogistic(Wrap("none", changed, Arrays)));
        var newer = changed.Replace("\"version\":1,\"features\"", "\"version\":2,\"features\"", StringComparison.Ordinal);
        Assert.Equal(3, LoadLogistic(Wrap("none", newer, Arrays)).Inputs.Count);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedBytesGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the manifest, then add a correct checksum.
        var random = new Philox(seed);
        var file = Wrap("none", WithCorrections, Arrays);
        var manifest = 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(file);
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var bytes = file.ToArray();
            Change(bytes, manifest, 1 + (round % 3), random);
            FittedFrameLogistic loaded;
            try
            {
                loaded = LoadLogistic(bytes);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            var error = Record.Exception(() => loaded.PredictLogOdds(Query));
            Assert.True(error is null or OverflowException or ArgumentException, error?.ToString());
        }

        Assert.InRange(loads, 1, 2999);
    }

    private static byte[] Save(Action<Stream, SavedFileLimits?> save)
    {
        using var output = new MemoryStream();
        save(output, null);
        return output.ToArray();
    }

    private static FittedFrameRidge LoadRidge(byte[] bytes)
    {
        using var input = new MemoryStream(bytes);
        return FittedFrameRidge.Load(input);
    }

    private static FittedFrameLogistic LoadLogistic(byte[] bytes)
    {
        using var input = new MemoryStream(bytes);
        return FittedFrameLogistic.Load(input);
    }
}
