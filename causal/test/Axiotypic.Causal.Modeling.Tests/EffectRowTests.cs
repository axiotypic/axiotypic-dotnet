// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Causal.Modeling;

public sealed partial class EffectRowTests
{
    private static readonly EffectLabels Labels = new() { Treated = "A", Control = "B", Target = "Training rows" };

    [Theory]
    [InlineData(EffectMeasure.ControlMean)]
    [InlineData(EffectMeasure.TreatedMean)]
    [InlineData(EffectMeasure.MeanDifference)]
    public void OutcomeUnitsAllowAnyFiniteValue(EffectMeasure measure)
    {
        Assert.Equal(-32.5, Row(-32.5).Value);
        Assert.Equal(180, Row(180).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(double.NegativeInfinity));

        EffectRow Row(double value) => new(measure, value, "A", "B", "Training rows");
    }

    [Theory]
    [InlineData(EffectInterval.Confidence)]
    [InlineData(EffectInterval.Credible)]
    public void AnIntervalKeepsItsMeaningAndItsUnroundedLimits(EffectInterval kind)
    {
        var row = new EffectRow(EffectMeasure.ProbabilityDifference, -0.9, "A", "B", "Training rows", kind, -1.1, -0.7);
        Assert.Equal(kind, row.Interval);
        Assert.Equal(-1.1, row.Lower);
        Assert.Equal(-0.7, row.Upper);
        Assert.Equal(-0.9, row.Value);
        // These arguments cannot say what the level is, so the row must not claim one.
        Assert.Equal(UncertaintyInterval.WithUnknownLevel(kind, -1.1, -0.7), row.Uncertainty);
        Assert.Null(row.Uncertainty!.Level);
    }

    [Fact]
    public void ARowKeepsItsNamedLabelsAndItsInterval()
    {
        var interval = UncertaintyInterval.Credible(level: 0.9, lower: -1.1, upper: -0.7);
        var row = new EffectRow(EffectMeasure.ProbabilityDifference, -0.9, Labels, interval);
        Assert.Equal((EffectMeasure.ProbabilityDifference, -0.9), (row.Measure, row.Value));
        Assert.Equal(("A", "B", "Training rows"), (row.Treated, row.Control, row.Target));
        Assert.Same(interval, row.Uncertainty);
        Assert.Equal((EffectInterval.Credible, -1.1, -0.7), (row.Interval, row.Lower, row.Upper));
    }

    [Fact]
    public void ARowWithoutAnIntervalHasNoKindLevelOrLimits()
    {
        EffectRow[] rows = [
            new(EffectMeasure.MeanDifference, 1, Labels),
            new(EffectMeasure.MeanDifference, 1, Labels, null),
            new(EffectMeasure.MeanDifference, 1, "A", "B", "Training rows")
        ];
        Assert.All(rows, row =>
        {
            Assert.Null(row.Uncertainty);
            Assert.Equal((EffectInterval.None, null, null), (row.Interval, row.Lower, row.Upper));
            Assert.Equal(("A", "B", "Training rows"), (row.Treated, row.Control, row.Target));
        });
    }

    [Fact]
    public void ARowWithNamedLabelsChecksItsEstimate()
    {
        Assert.Throws<ArgumentNullException>("labels", () => new EffectRow(EffectMeasure.MeanDifference, 1, null!));
        Assert.Throws<ArgumentOutOfRangeException>("measure", () => new EffectRow((EffectMeasure)99, 1, Labels));
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new EffectRow(EffectMeasure.TreatedProbability, 1.1, Labels));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void ALabelCannotBeBlank(string? label)
    {
        Assert.ThrowsAny<ArgumentException>(() => Labels with { Treated = label! });
        Assert.ThrowsAny<ArgumentException>(() => Labels with { Control = label! });
        Assert.ThrowsAny<ArgumentException>(() => Labels with { Target = label! });
    }

    [Fact]
    public void AnEstimateMustBeOnItsScaleAndAnIntervalNeedsTwoOrderedLimits()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(1.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(double.NaN));
        Assert.Throws<ArgumentException>(() => Row(0.5, EffectInterval.Confidence, 0.1));
        Assert.Throws<ArgumentException>(() => Row(0.5, EffectInterval.Credible, 0.9, 0.1));
        Assert.Throws<ArgumentException>(() => Row(0.5, EffectInterval.Credible, double.NegativeInfinity, 0.9));
        Assert.Throws<ArgumentException>(() => Row(0.5, EffectInterval.None, 0.1, 0.9));

        static EffectRow Row(double estimate, EffectInterval interval = EffectInterval.None,
            double? lower = null, double? upper = null) =>
            new(EffectMeasure.TreatedProbability, estimate, "A", "B", "Training rows", interval, lower, upper);
    }

    [Fact]
    public void AnIntervalCanHaveNoWidth()
    {
        var row = new EffectRow(EffectMeasure.MeanDifference, 1, "A", "B", "Training rows", EffectInterval.Confidence, 1, 1);
        Assert.Equal(row.Lower, row.Upper);
    }

    // System.Text.Json wrote these rows when EffectRow had one constructor and no level.
    [Theory]
    [InlineData("""
        {"Measure":2,"Value":0.15,"Treated":"A","Control":"B","Target":"Training rows","Interval":1,"Lower":0.08,"Upper":0.22}
        """, EffectInterval.Confidence, 0.08, 0.22)]
    [InlineData("""
        {"Measure":2,"Value":0.15,"Treated":"A","Control":"B","Target":"Training rows","Interval":0,"Lower":null,"Upper":null}
        """, EffectInterval.None, null, null)]
    public void AnEarlierSavedRowHasNoLevel(string json, EffectInterval kind, double? lower, double? upper)
    {
        EffectRow[] rows = [
            JsonSerializer.Deserialize<EffectRow>(json)!, JsonSerializer.Deserialize(json, RowJson.Default.EffectRow)!
        ];
        Assert.All(rows, row =>
        {
            Assert.Equal((EffectMeasure.ProbabilityDifference, 0.15), (row.Measure, row.Value));
            Assert.Equal(("A", "B", "Training rows"), (row.Treated, row.Control, row.Target));
            Assert.Equal((kind, lower, upper), (row.Interval, row.Lower, row.Upper));
            Assert.Null(row.IntervalLevel);
        });
    }

    [Fact]
    public void JsonKeepsTheKindLevelAndLimits()
    {
        UncertaintyInterval?[] intervals = [
            UncertaintyInterval.Confidence(level: 0.95, lower: 0.08, upper: 0.22),
            UncertaintyInterval.Credible(level: 0.9, lower: -1.1, upper: 0.3),
            UncertaintyInterval.WithUnknownLevel(EffectInterval.Credible, lower: 0.15, upper: 0.15),
            null
        ];
        foreach (var interval in intervals)
        {
            var row = new EffectRow(EffectMeasure.ProbabilityDifference, 0.15, Labels, interval);
            string json = JsonSerializer.Serialize(row);
            Assert.Equal(json, JsonSerializer.Serialize(row, RowJson.Default.EffectRow));
            Assert.Equal(interval, JsonSerializer.Deserialize<EffectRow>(json)!.Uncertainty);
            Assert.Equal(interval, JsonSerializer.Deserialize(json, RowJson.Default.EffectRow)!.Uncertainty);
        }
    }

    [Fact]
    public void AKnownLevelCanBeAddedToAnEarlierCall()
    {
        Assert.Equal(UncertaintyInterval.Confidence(level: 0.9, lower: 0, upper: 2), Row(EffectInterval.Confidence, 0.9).Uncertainty);
        Assert.Null(Row(EffectInterval.Confidence, null).IntervalLevel);
        Assert.Null(Row(EffectInterval.None, null).Uncertainty);
        Assert.Throws<ArgumentOutOfRangeException>(() => Row(EffectInterval.Credible, 95));
        Assert.Throws<ArgumentException>(() => Row(EffectInterval.None, 0.95));

        static EffectRow Row(EffectInterval kind, double? level) => new(EffectMeasure.MeanDifference, 1, "A", "B", "Training rows",
            kind, kind == EffectInterval.None ? null : 0, kind == EffectInterval.None ? null : 2)
        { IntervalLevel = level };
    }

    // Where two arguments disagree, the error names the later one.
    [Theory]
    [InlineData(EffectInterval.Confidence, 0d, double.NaN, "upper")]
    [InlineData(EffectInterval.Credible, 0d, double.PositiveInfinity, "upper")]
    [InlineData(EffectInterval.Confidence, double.NaN, 1d, "lower")]
    [InlineData(EffectInterval.Credible, double.NegativeInfinity, 1d, "lower")]
    [InlineData(EffectInterval.Confidence, double.NaN, double.NaN, "lower")]
    [InlineData(EffectInterval.Confidence, null, 1d, "lower")]
    [InlineData(EffectInterval.Confidence, 0d, null, "upper")]
    [InlineData(EffectInterval.Confidence, null, null, "lower")]
    [InlineData(EffectInterval.Confidence, 1d, 0d, "upper")]
    [InlineData(EffectInterval.None, 0d, null, "lower")]
    [InlineData(EffectInterval.None, null, 1d, "upper")]
    [InlineData(EffectInterval.None, 0d, 1d, "lower")]
    public void AnErrorNamesTheLimitAtFault(EffectInterval interval, double? lower, double? upper, string name) =>
        Assert.Throws<ArgumentException>(name, () =>
            new EffectRow(EffectMeasure.MeanDifference, 1, "A", "B", "Training rows", interval, lower, upper));

    [JsonSerializable(typeof(EffectRow))]
    private sealed partial class RowJson : JsonSerializerContext;
}
