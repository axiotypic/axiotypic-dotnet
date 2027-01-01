// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Each rule gives different limits for the same few draws, and each result says which rule it used.</summary>
/// <remarks>
/// The sorted draws are 1, 2, 3 and 10, and the level is 50%. All the limits here are worked out by hand.
/// Linear interpolation reads positions 1 + 3(0.25) = 1.75 and 1 + 3(0.75) = 3.25, which are 1.75 and 3 + 0.25(10 - 3) = 4.75.
/// The cumulative shares are 0.25, 0.5, 0.75 and 1, so the inverted CDF reaches 0.25 at 1 and 0.75 at 3.
/// The shortest pair is 1 to 2, which has the width of 2 to 3 and a lower start.
/// </remarks>
public sealed class IntervalMethodTests
{
    private const string LinearNote = "Limits interpolate between sorted draws (Linear).";
    private const string InvertedNote =
        "Each limit is the first draw where the cumulative weight reaches the percentile (InvertedCdf).";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OrdinaryDrawsInterpolateAndSaySo()
    {
        var table = Variable([3, 10, 1, 2]).Summaries(0.5, Token);
        Check(table, 1.75, 4.75, SummaryInterval.Central, QuantileMethod.Linear);
        Assert.Equal("50% central interval", Block(table).Title!.ToString());
        Assert.Equal(LinearNote, QuantileNote(table));
    }

    [Fact]
    public void EqualWeightsAndAZeroWeightUseTheInvertedCdfAndSaySo()
    {
        foreach (var variable in new[]
        {
            Variable([3, 10, 1, 2], [0.25, 0.25, 0.25, 0.25]),
            Variable([3, -500, 10, 1, 2], [0.25, 0, 0.25, 0.25, 0.25]),
        })
        {
            var table = variable.Summaries(0.5, Token);
            Check(table, 1, 3, SummaryInterval.Central, QuantileMethod.InvertedCdf);
            Assert.Equal("50% central interval", Block(table).Title!.ToString());
            Assert.Equal(InvertedNote, QuantileNote(table));
        }
    }

    [Fact]
    public void AShortestIntervalHasNoQuantileMethodWithOrWithoutWeights()
    {
        foreach (var weights in new double[]?[] { null, [0.25, 0.25, 0.25, 0.25] })
        {
            var variable = Variable([3, 10, 1, 2], weights);
            var table = variable.Summaries(new SummaryOptions(0.5, SummaryInterval.Shortest), Token);
            Check(table, 1, 2, SummaryInterval.Shortest, null);
            Assert.Equal("50% shortest interval", Block(table).Title!.ToString());
            Assert.DoesNotContain(Block(table).Notes, note => note.ToString().Contains("imit", StringComparison.Ordinal));
            Assert.Equal(new CredibleInterval(1, 2, 0.5) { Level = 0.5, Kind = SummaryInterval.Shortest },
                variable.ShortestInterval(0.5));
        }
    }

    [Fact]
    public void TiesCanMakeTheRulesAgreeButNotTheirRecords()
    {
        // Sorted, these are 2, 2, 2 and 9. The upper position 3.25 still interpolates toward 9.
        Check(Variable([2, 9, 2, 2]).Summaries(0.5, Token), 2, 3.75, SummaryInterval.Central, QuantileMethod.Linear);
        Check(Variable([2, 9, 2, 2], [0.25, 0.25, 0.25, 0.25]).Summaries(0.5, Token), 2, 2, SummaryInterval.Central,
            QuantileMethod.InvertedCdf);

        var linear = Assert.Single(Variable([7, 7]).Summaries(0.5, Token));
        var inverted = Assert.Single(Variable([7, 7], [0.5, 0.5]).Summaries(0.5, Token));
        Assert.Equal((linear.Lower, linear.Upper), (inverted.Lower, inverted.Upper));
        Assert.NotEqual(linear.QuantileMethod, inverted.QuantileMethod);
    }

    [Fact]
    public void ATableOfBothKindsOfDrawsNamesBothRules()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var plain = model.SamplePrior(9, 4, Token);
        var weighted = plain.Reweight(d => d["x"], smooth: false, cancellationToken: Token);
        var (x, w) = (plain.Quantities[0], weighted.Quantities[0]);
        var table = new[] { x, w }.Summary(0.5, Token);
        Assert.Equal([QuantileMethod.Linear, QuantileMethod.InvertedCdf], table.Select(row => row.QuantileMethod!.Value));

        // Every row has the name x, so the note needs the numbers.
        CheckNote("row 2", x, w);
        CheckNote("row 1", w, x);
        CheckNote("rows 1 and 2", w, w, x);
        CheckNote("rows 2 to 4", x, w, w, w);
        CheckNote("rows 1, 3, 4 and 6 to 8", w, x, w, w, x, w, w, w);
        var methods = (Series<NaValue<string>>)table.ToDataFrame()["quantileMethod"]!;
        Assert.Equal(["Linear", "InvertedCdf"], methods.Select(method => method.Value));

        static void CheckNote(string rows, params ElementDraws[] quantities) =>
            Assert.Equal($"{LinearNote} In {rows}, counting from 1, each limit is instead the first draw where the cumulative " +
                "weight reaches the percentile (InvertedCdf).", QuantileNote(quantities.Summary(0.5, Token)));
    }

    [Theory]
    [InlineData(SummaryInterval.Central, "Linear")]
    [InlineData(SummaryInterval.Shortest, null)]
    public void AFrameKeepsTheMeaningOfItsIntervalsThroughJson(SummaryInterval kind, string? method)
    {
        var frame = Variable([3, 10, 1, 2]).Summaries(new SummaryOptions(0.5, kind), Token).ToDataFrame();
        var options = DataFrameJsonSharedOptions.SourceGenerated;
        var copy = JsonSerializer.Deserialize<ReadOnlyDataFrame>(JsonSerializer.Serialize(frame, options), options)!;
        Assert.Equal(0.5, copy.Column<double>("intervalLevel")[0]);
        Assert.Equal(kind.ToString(), copy.Column<NaValue<string>>("intervalKind")[0].Value);
        var read = copy.Column<NaValue<string>>("quantileMethod")[0];
        Assert.Equal(method, read.HasValue ? read.Value : null);
    }

    [Fact]
    public void ARowKeepsTheMeaningOfItsIntervalWithoutTheTable()
    {
        var row = Variable([3, 10, 1, 2]).Summary(0, 0.5, Token);
        Assert.Equal(0.5, row.IntervalLevel);
        Assert.Equal(SummaryInterval.Central, row.IntervalKind);
        Assert.Equal(QuantileMethod.Linear, row.QuantileMethod);
        Assert.Contains($"IntervalLevel = {0.5}, IntervalKind = Central, QuantileMethod = Linear", row.ToString(), StringComparison.Ordinal);

        // A row made by hand does not guess.
        var own = new ElementSummary("x", 0, 1, -1, 1, 100, 1);
        Assert.Null(own.IntervalLevel);
        Assert.Null(own.IntervalKind);
        Assert.Null(own.QuantileMethod);
        Assert.Null(default(CredibleInterval).Level);
    }

    [Fact]
    public void PredictiveIntervalsInterpolateOnlyForUnweightedContinuousResponses()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        model.Observe("size", new Normal(rate, 1), [0d]);
        model.Observe("events", new Poisson(rate), Response.Poisson([0]));
        var prior = model.SamplePrior(4, 8, Token);
        var weighted = prior.Reweight(d => d.Draw == 0 ? double.NegativeInfinity : 0, smooth: false, cancellationToken: Token);

        // Four draws interpolate at 1.75 and 3.25. An inverted CDF gives the first and third of four, or of the three
        // that have weight.
        var sizes = Sorted(prior, "size", 0);
        CheckOne(prior, "size", QuantileMethod.Linear, sizes[0] + 0.75 * (sizes[1] - sizes[0]), sizes[2] + 0.25 * (sizes[3] - sizes[2]));
        var events = Sorted(prior, "events", 0);
        CheckOne(prior, "events", QuantileMethod.InvertedCdf, events[0], events[2]);
        foreach (var name in new[] { "size", "events" })
        {
            var kept = Sorted(weighted, name, 1);
            CheckOne(weighted, name, QuantileMethod.InvertedCdf, kept[0], kept[2]);
        }

        double[] Sorted(ParameterDraws draws, string name, int skip) =>
            [.. model.CheckPredictions(draws, name, 21, cancellationToken: Token).Simulations[name].Draws().Skip(skip).Order()];

        void CheckOne(ParameterDraws draws, string name, QuantileMethod method, double lower, double upper)
        {
            var interval = Assert.Single(model.CheckPredictions(draws, name, 21, cancellationToken: Token).Intervals(0.5, Token));
            Assert.Equal(lower, interval.Lower, 1e-12);
            Assert.Equal(upper, interval.Upper, 1e-12);
            Assert.Equal(0.5, interval.Level);
            Assert.Equal(SummaryInterval.Central, interval.Kind);
            Assert.Equal(method, interval.QuantileMethod);
        }
    }

    private static void Check(SummaryTable table, double lower, double upper, SummaryInterval kind, QuantileMethod? method)
    {
        var row = Assert.Single(table);
        Assert.Equal(lower, row.Lower, 1e-12);
        Assert.Equal(upper, row.Upper, 1e-12);
        Assert.Equal(table.Options.Level, row.IntervalLevel);
        Assert.Equal(kind, row.IntervalKind);
        Assert.Equal(method, row.QuantileMethod);

        var frame = table.ToDataFrame();
        Assert.Equal(table.Options.Level, ((Series<double>)frame["intervalLevel"]!)[0]);
        Assert.Equal(kind.ToString(), ((Series<NaValue<string>>)frame["intervalKind"]!)[0].Value);
        var text = ((Series<NaValue<string>>)frame["quantileMethod"]!)[0];
        Assert.Equal(method?.ToString(), text.HasValue ? text.Value : null);
    }

    // A table can have other notes, such as one about the R-hat of a single chain.
    private static string QuantileNote(SummaryTable table) =>
        Assert.Single(Block(table).Notes.Select(note => note.ToString()), note => note.Contains("imit", StringComparison.Ordinal));

    private static TableBlock Block(SummaryTable table) =>
        Assert.IsType<TableBlock>(Assert.Single(table.ToContent(ContentOptions.Default).Blocks));

    private static VariableDraws Variable(double[] values, double[]? weights = null)
    {
        var draws = new VariableDraws(1, values.Length, "x", 1, null, null, false);
        for (var i = 0; i < values.Length; i++)
        {
            draws.Store(0, i, values.AsSpan(i, 1), ParameterTransform.Identity);
        }

        return draws.WithEstimation(weights, RowOrder.Steps);
    }
}
