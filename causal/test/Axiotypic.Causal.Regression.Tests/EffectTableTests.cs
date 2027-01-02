// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Causal.Modeling;
using Axiotypic.Content;

namespace Axiotypic.Causal.Regression;

// The estimators fix their level at 95%. These rows check that the table reads the level from the row.
public sealed class EffectTableTests
{
    [Fact]
    public void TheNoteGivesTheLevelAndKindOfTheRow()
    {
        Assert.Equal("Lower and Upper give the 97.5% confidence interval for the difference.",
            Note(UncertaintyInterval.Confidence(level: 0.975, lower: 1, upper: 3)));
        Assert.Equal("Lower and Upper give the central 90% credible interval for the difference. " +
            "They interpolate between sorted draws (Linear).",
            Note(UncertaintyInterval.Credible(level: 0.9, lower: 1, upper: 3)));
    }

    [Fact]
    public void TheNoteSaysThatALevelIsUnknown()
    {
        Assert.Equal("Lower and Upper give the confidence interval for the difference. Its level is unknown.",
            Note(UncertaintyInterval.WithUnknownLevel(EffectInterval.Confidence, lower: 1, upper: 3)));
        Assert.Equal("Lower and Upper give the central credible interval for the difference. Its level is unknown. " +
            "They interpolate between sorted draws (Linear).",
            Note(UncertaintyInterval.WithUnknownLevel(EffectInterval.Credible, lower: 1, upper: 3)));
    }

    [Fact]
    public void TheLevelUsesTheCultureOfTheTable()
    {
        var culture = new CultureInfo("") { NumberFormat = { NumberDecimalSeparator = "," } };
        Assert.Equal("Lower and Upper give the 97,5% confidence interval for the difference.",
            Note(UncertaintyInterval.Confidence(level: 0.975, lower: 1, upper: 3), new() { FormatProvider = culture }));
    }

    [Fact]
    public void TheLevelUsesTheFormatterOfTheReport() =>
        Assert.Equal("Lower and Upper give the <97.5:G15>% confidence interval for the difference.",
            Note(UncertaintyInterval.Confidence(level: 0.975, lower: 1, upper: 3), new() { FormatProvider = new Brackets() }));

    private static string Note(UncertaintyInterval interval, ContentOptions? options = null)
    {
        var labels = new EffectLabels { Treated = "A", Control = "B", Target = "All rows" };
        EffectRow[] rows = [
            new(EffectMeasure.ControlMean, 1, labels),
            new(EffectMeasure.TreatedMean, 3, labels),
            new(EffectMeasure.MeanDifference, 2, labels, interval)
        ];
        return EffectTable.Create(options ?? ContentOptions.Default, rows).Notes[^1].ToString();
    }

    private sealed class Brackets : IFormatProvider, ICustomFormatter
    {
        public object? GetFormat(Type? formatType) => formatType == typeof(ICustomFormatter) ? this : null;

        public string Format(string? format, object? arg, IFormatProvider? formatProvider) => arg is double number
            ? string.Create(CultureInfo.InvariantCulture, $"<{number}:{format}>")
            : arg?.ToString() ?? "";
    }
}
