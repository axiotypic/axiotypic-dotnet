// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.CompilerServices;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SummaryTableTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ATableOfSelectedQuantitiesDoesNotKeepTheDrawsAlive()
    {
        var (table, draws) = Summarize();
        GC.Collect();
        Assert.False(draws.TryGetTarget(out _));
        Assert.Contains("With one chain", table.ToString(), StringComparison.Ordinal);

        // Leave the scope of the draw set before collecting, even when the JIT extends a local's lifetime.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static (SummaryTable Table, WeakReference<DrawSet> Draws) Summarize()
        {
            var model = new Model();
            model.Parameter("x", new Normal(0, 1));
            var draws = model.SamplePrior(50, 1, Token);
            return (draws.Quantities.Summary(Token), new(draws));
        }
    }

    [Fact]
    public void AnIndexOutsideTheTableNamesTheParameterOfTheIndexer()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1), new Dimension("site", ["A", "B"]));
        var table = model.SamplePrior(5, 1, Token).Summary(Token);
        Assert.Equal("x[A]", table[0].Name);
        Assert.Equal("x[B]", table[^1].Name);
        foreach (var index in new[] { -1, 2, int.MinValue, int.MaxValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>("index", () => table[index]);
            Assert.Throws<ArgumentOutOfRangeException>("index", () => ((IReadOnlyList<ElementSummary>)table)[index]);
        }

        var empty = Array.Empty<ElementDraws>().Summary(Token);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => empty[0]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => empty[^1]);
    }

    [Theory]
    [InlineData(1, 50, true)]
    [InlineData(1, 3, false)] // R-hat is undefined, so the table shows a dash.
    [InlineData(2, 50, false)]
    public void ANoteSaysWhenRHatComparesTheHalvesOfOneChain(int chains, int draws, bool hasNote)
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var fit = model.Sample(new NutsOptions(3) { Chains = chains, Warmup = 50, Draws = draws }, cancellationToken: Token);
        foreach (var table in new[] { fit.Summary(0.9, Token), fit["x"].Summaries(new SummaryOptions(), Token), fit.Quantities.Summary(Token) })
        {
            var notes = Assert.IsType<TableBlock>(Assert.Single(table.ToContent(ContentOptions.Default).Blocks)).Notes.Select(note => note.ToString());
            Assert.Equal(hasNote, notes.Contains("With one chain, rank R-hat compares only its two halves."));
        }
    }

    // Both fits have the same parameter, so only a mark can show which R-hat compares the halves of one chain.
    [Theory]
    [InlineData(1, 50, 2, 50, true, "* means one chain, so rank R-hat compares only its two halves.")]
    [InlineData(1, 3, 2, 50, false, null)] // The only R-hat comes from two chains.
    [InlineData(1, 50, 2, 3, false, "With one chain, rank R-hat compares only its two halves.")]
    [InlineData(1, 50, 1, 50, false, "With one chain, rank R-hat compares only its two halves.")]
    [InlineData(2, 50, 2, 50, false, null)]
    public void ATableOfSeveralFitsMarksEachRHatFromOneChain(int chains, int draws, int otherChains, int otherDraws, bool hasMark, string? note)
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        ElementDraws[] quantities = [.. Fit(chains, draws).Quantities, .. Fit(otherChains, otherDraws).Quantities];
        foreach (var order in new[] { quantities, [.. quantities.Reverse()] })
        {
            var table = order.Summary(Token);
            var block = Assert.IsType<TableBlock>(Assert.Single(table.ToContent(ContentOptions.Default).Blocks));
            var unmarked = table.Select(row => double.IsNaN(row.RankNormalizedRHat) ? "-" : row.RankNormalizedRHat.ToString("F3", CultureInfo.InvariantCulture));
            Assert.Equal(unmarked.Zip(order, (value, quantity) => hasMark && quantity.Variable.Chains == 1 ? value + "*" : value),
                block.Rows.Select(row => row[^1].ToString()));
            Assert.Equal(note, block.Notes.Select(text => text.ToString()).SingleOrDefault(text => text.Contains("one chain", StringComparison.Ordinal)));
        }

        Posterior Fit(int count, int length) =>
            model.Sample(new NutsOptions(3) { Chains = count, Warmup = 50, Draws = length }, cancellationToken: Token);
    }

    // All the half chains have mean zero, so the classic R-hat accepts these chains. Their spreads differ, so the rank R-hat does
    // not. A report that showed one under the name of the other would change the decision. The reference comes from R's posterior.
    [Fact]
    public void EveryReportGivesTheSameRankRHatForChainsWithUnequalSpreads()
    {
        var reference = ChainCase.Load("scales");
        var chains = reference.ReadChains();
        var fit = Fit(chains);
        var table = fit.Summary(Token);
        var row = Assert.Single(table);
        reference.AssertMatches(new RankDiagnostics(row.RankNormalizedRHat, row.BulkEffectiveSampleSize, row.TailEffectiveSampleSize));
        Assert.Equal(Math.Sqrt(39.0 / 40), row.ClassicSplitRHat, 12);
        Assert.Equal(ChainDiagnostics.MeanEffectiveSampleSize(chains), row.MeanEffectiveSampleSize);

        var frame = table.ToDataFrame();
        Assert.Equal(row.RankNormalizedRHat, Number("rankNormalizedRHat"));
        Assert.Equal(row.ClassicSplitRHat, Number("rHat"));
        Assert.Equal(row.MeanEffectiveSampleSize, Number("effectiveSampleSize"));
        Assert.Equal(row.BulkEffectiveSampleSize, Number("bulkEffectiveSampleSize"));
        Assert.Equal(row.TailEffectiveSampleSize, Number("tailEffectiveSampleSize"));

        var block = Assert.IsType<TableBlock>(Assert.Single(table.ToContent(ContentOptions.Default).Blocks));
        var printed = block.Columns.Zip(block.Rows[0]).ToDictionary(cell => cell.First.Text.ToString(), cell => cell.Second.ToString());
        Assert.Equal("1.871", printed["rank R-hat"]);
        Assert.Equal(row.BulkEffectiveSampleSize.ToString("F0", CultureInfo.InvariantCulture), printed["ess bulk"]);
        Assert.Equal(row.TailEffectiveSampleSize.ToString("F0", CultureInfo.InvariantCulture), printed["ess tail"]);

        var check = fit.CheckSampling(new SamplingCheckOptions(minEssPerChain: 0), Token);
        var finding = Assert.Single(check.Findings);
        Assert.Equal(SamplingDiagnostic.RankNormalizedRHat, finding.Diagnostic);
        Assert.Equal(row.RankNormalizedRHat, finding.Value);
        Assert.True(row.ClassicSplitRHat <= finding.Limit);
        Assert.StartsWith("x  rank R-hat 1.871 (maximum 1.01). ", finding.ToString(), StringComparison.Ordinal);

        double Number(string column) => ((Series<double>)frame[column]!)[0];

        // The energies alternate, so that the check has nothing to report about them.
        static Posterior Fit(double[][] chains)
        {
            var draws = chains[0].Length;
            var variable = new VariableDraws(chains.Length, draws, "x", 1, null, null, derived: false);
            var records = new ReadOnlyMemory<NutsDrawDiagnostics>[chains.Length];
            for (var chain = 0; chain < chains.Length; chain++)
            {
                for (var draw = 0; draw < draws; draw++)
                {
                    variable.Store(chain, draw, [chains[chain][draw]], ParameterTransform.Identity);
                }

                records[chain] = Enumerable.Range(0, draws)
                    .Select(draw => new NutsDrawDiagnostics(-1, draw % 2, NutsTermination.Turning, 1, 1, 0.9, 0)).ToArray();
            }

            var options = new NutsOptions(1) { Draws = draws, Chains = chains.Length };
            return new Posterior(new SavedDraws(options.Seed, [variable], [], 0, Sampler: new SamplerDiagnostics(options, records)));
        }
    }

    [Fact]
    public void WeightsDetermineMomentsAndBothIntervals()
    {
        // The positive draws have the same masses as the four values 0, 0, 2, 4.
        var variable = new VariableDraws(1, 4, "x", 1, null, null, derived: false);
        variable.MarkExcluded(0, 0);
        variable.Store(0, 1, [4], ParameterTransform.Identity);
        variable.Store(0, 2, [0], ParameterTransform.Identity);
        variable.Store(0, 3, [2], ParameterTransform.Identity);
        var weighted = variable.WithEstimation([0, 0.25, 0.5, 0.25], RowOrder.Steps);

        var token = TestContext.Current.CancellationToken;
        var central = weighted.Summaries(0.5, token);
        var row = Assert.Single(central);
        Assert.Equal(1.5, row.Mean);
        Assert.Equal(Math.Sqrt(2.75), row.StandardDeviation, 14);
        Assert.Equal((0.0, 2.0), (row.Lower, row.Upper));
        Assert.True(double.IsNaN(row.RankNormalizedRHat));
        Assert.True(double.IsNaN(row.BulkEffectiveSampleSize));
        Assert.True(double.IsNaN(row.TailEffectiveSampleSize));
        Assert.Contains("- means unavailable", central.ToString(), StringComparison.Ordinal);
        var columns = central.ToString().Split('\n')[4].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["-", "-", "-"], columns[^3..]);

        var shortest = weighted.Summaries(new SummaryOptions(0.5, SummaryInterval.Shortest), token);
        Assert.Equal(row with { Upper = 0, IntervalKind = SummaryInterval.Shortest, QuantileMethod = null }, Assert.Single(shortest));
        Assert.StartsWith("50% shortest interval", shortest.ToString(), StringComparison.Ordinal);
        Assert.Contains("lower  upper", shortest.ToString(), StringComparison.Ordinal);
        Assert.Equal(row, Assert.Single(weighted.Summaries(0.5, token)));
    }

    [Fact]
    public void ASelectionCanReturnToTheOriginalChainsAfterAWeightedQuantity()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var first = model.SamplePrior(31, 17, Token);
        var weighted = model.SamplePrior(9, 12, Token).Reweight(d => d["x"] / 2, cancellationToken: Token);
        var weights = weighted.Weights();
        var values = first["x"].Draws();
        ElementDraws[] items = [first.Quantities[0], weighted.Quantities[0], first.Quantities[0]];
        Func<SummaryOptions, SummaryTable> original = items.Summary;
        foreach (var interval in new[] { SummaryInterval.Central, SummaryInterval.Shortest })
        {
            var options = new SummaryOptions(0.8, interval);
            var table = items.Summary(options: options, cancellationToken: Token);
            var row = Assert.Single(first.Summary(options, Token));
            Assert.Equal([row, Assert.Single(weighted.Summary(options, Token)), row], table);
            Assert.Equal<ElementSummary>(original(options), table);
            Assert.Same(options, table.Options);
        }

        Assert.Equal(values, first["x"].Draws());
        Assert.Equal(weights, weighted.Weights());
    }

    [Fact]
    public void SelectionKeepsOrderAndRepetitionsAcrossFits()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1), new Dimension("site", ["A", "B"]));
        var first = model.SamplePrior(24, 1, TestContext.Current.CancellationToken);
        var second = model.SamplePrior(9, 2, TestContext.Current.CancellationToken);
        var quantities = new[] { first.Quantities[1], second.Quantities[0], first.Quantities[1] };
        var table = quantities.Summary(new SummaryOptions(0.8), Token);
        Assert.Equal(quantities.Select(q => q.Variable.Summary(q.Element, 0.8)), table);
        Assert.Equal(0.8, table.Options.Level);
        Assert.Equal(SummaryInterval.Central, table.Options.Interval);
        Assert.Contains("80% central interval", table.ToString(), StringComparison.Ordinal);
        var empty = Array.Empty<ElementDraws>().Summary(Token);
        Assert.Empty(empty);
        Assert.Equal(0, empty.ToDataFrame().RowCount);
        Assert.StartsWith("90% central interval", empty.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(12345.67, 1000, "1.2E+04")]
    [InlineData(0.000000123456, 0.000000001, "1.23E-07")]
    [InlineData(1.25, 0, "1.25")]
    [InlineData(-1.25, double.NaN, "-1.25")]
    public void TheMeanStaysReadableAtDifferentScales(double mean, double error, string expected)
    {
        var row = new ElementSummary("x", mean, error, mean, mean, 1, double.NaN);
        var table = new SummaryTable([row], new SummaryOptions(Math.BitDecrement(1)));
        var lines = table.ToString().Split('\n');
        Assert.DoesNotContain("100% central interval", lines[0], StringComparison.Ordinal);
        Assert.Equal(expected, lines[4].Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]);
    }

    [Theory]
    [InlineData(0.00001, "0.001%")]
    [InlineData(0.07, "7%")]
    [InlineData(0.12345678, "12.345678%")]
    [InlineData(0.975, "97.5%")]
    [InlineData(0.99999, "99.999%")]
    public void TheTitleKeepsTheDigitsOfTheLevel(double level, string expected)
    {
        var row = new ElementSummary("x", 0, 1, -1, 1, 100, 1);
        Assert.StartsWith($"{expected} central interval", new SummaryTable([row], new SummaryOptions(level)).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AFrameIsAnIndependentCopyOfAllTheUnroundedNumbers()
    {
        var row = new ElementSummary("x", Math.PI, 1.2, -9, 10, 40.2, 1.01)
        {
            RankNormalizedRHat = 1.001,
            BulkEffectiveSampleSize = 34.5,
        };
        var table = new SummaryTable([row], new SummaryOptions());
        var frame = table.ToDataFrame();
        Assert.Equal(["name", "mean", "standardDeviation", "lower", "upper", "monteCarloStandardError",
            "effectiveSampleSize", "rHat", "bulkEffectiveSampleSize", "tailEffectiveSampleSize", "rankNormalizedRHat",
            "intervalLevel", "intervalKind", "quantileMethod"],
            frame.Select(column => column.Name));
        Assert.Equal("x", ((Series<string>)frame[0])[0]);
        Assert.Equal([Math.PI, 1.2, -9, 10, 1.2 / Math.Sqrt(40.2), 40.2, 1.01, 34.5, double.NaN, 1.001],
            frame.Skip(1).Take(10).Cast<Series<double>>().Select(column => column[0]));

        // No one said how the limits of this row were chosen.
        Assert.True(double.IsNaN(((Series<double>)frame["intervalLevel"]!)[0]));
        Assert.True(((Series<NaValue<string>>)frame["intervalKind"]!)[0].IsNa);
        Assert.True(((Series<NaValue<string>>)frame["quantileMethod"]!)[0].IsNa);
        ((Series<double>)frame["mean"]!)[0] = 0;
        Assert.Equal(Math.PI, table[0].Mean);
    }

    [Fact]
    public void TheErrorSetsThePrecisionOfTheMeanInEveryCulture()
    {
        var first = new ElementSummary("a", -4.4321, 3, -10, 1, 3600, 1);
        var second = first with { Name = "b\nc", StandardDeviation = 0.3 };
        var table = new SummaryTable([first, second], new SummaryOptions());
        var saved = CultureInfo.CurrentCulture;
        try
        {
            var invariant = table.ToString();
            CultureInfo.CurrentCulture = new CultureInfo("")
            {
                NumberFormat = new NumberFormatInfo { NumberDecimalSeparator = ",", NegativeSign = "minus " },
            };
            Assert.Equal(invariant, table.ToString());
            var lines = invariant.Split('\n');
            // The rows come after a title, a blank line, the headings and a line. The note on dashes and a line end follow them.
            Assert.Equal(9, lines.Length);
            Assert.Empty(lines[^1]);
            Assert.StartsWith("90% central interval", lines[0], StringComparison.Ordinal);
            Assert.Contains("5%", lines[2], StringComparison.Ordinal);
            Assert.Contains("95%", lines[2], StringComparison.Ordinal);
            Assert.Equal("-4.43", lines[4].Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]);
            Assert.Equal("-4.432", lines[5].Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]);
            Assert.StartsWith(@"b\nc", lines[5], StringComparison.Ordinal);
            Assert.Equal(lines[2].Length, lines[4].Length);
            Assert.Equal(lines[4].Length, lines[5].Length);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void TheContentHoldsEveryNumberWhateverTheLimitsSay()
    {
        var first = new ElementSummary("mu", -1234.5678, 3.14159, -1240.123, 1.5E-07, 3600, 1)
        {
            BulkEffectiveSampleSize = 3500.4,
            TailEffectiveSampleSize = 2999.6,
            RankNormalizedRHat = 1.00149,
        };
        var second = new ElementSummary("-", 0.25, 1, 0, 1, double.NaN, double.NaN);
        var table = new SummaryTable([first, second], new SummaryOptions(0.95));

        // The mean stops at the first digit of its error, and the lower limit at a tenth of the deviation.
        string[][] expected =
        [
            ["mu", "-1234.57", "3.142", "-1240.1", "1.5E-07", "0.052", "3500", "3000", "1.001"],
            ["-", "0.25", "1", "0", "1", "-", "-", "-", "-"],
        ];
        foreach (var options in new[] { ContentOptions.Default, new() { MaxDigits = 1, MaxRows = 1 }, new() { MaxDigits = null } })
        {
            var block = Block(options);
            Assert.Equal("95% central interval", block.Title!.ToString());
            Assert.Equal(["name", "mean", "sd", "2.5%", "97.5%", "mcse", "ess bulk", "ess tail", "rank R-hat"],
                block.Columns.Select(column => column.Text.ToString()));
            Assert.Equal(expected, block.Rows.Select(row => row.Select(cell => cell.ToString()).ToArray()));
            Assert.Equal("- means unavailable.", Assert.Single(block.Notes).ToString());
            Assert.Null(block.RoundedDigits);
            Assert.Null(block.OmittedRows);
            Assert.Equal(CellAlignment.Start, block.Columns[0].Alignment);
            Assert.All(block.Columns.Skip(1), column => Assert.Equal(CellAlignment.End, column.Alignment));
        }

        var german = Block(new() { FormatProvider = CultureInfo.GetCultureInfo("de-DE") });
        Assert.Equal("-1234,57", german.Rows[0][1].ToString());
        Assert.Equal("2,5%", german.Columns[3].Text.ToString());
        // A name that is a dash needs no note.
        Assert.Empty(Assert.IsType<TableBlock>(Assert.Single(new SummaryTable([first with { Name = "-" }], new SummaryOptions())
            .ToContent(ContentOptions.Default).Blocks)).Notes);
        Assert.Throws<ArgumentNullException>("options", () => table.ToContent(null!));

        // A table is also a list, so check that a writer finds its content.
        TableBlock Block(ContentOptions options) => Assert.IsType<TableBlock>(Assert.Single(options.GetContent(table).Blocks));
    }

    [Fact]
    public void AProviderWithoutNumbersDoesNotBringInTheCultureOfTheMachine()
    {
        var table = new SummaryTable([new ElementSummary("x", 0.25, 1.5, 0, 1, double.NaN, 1)], new SummaryOptions());
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal(table.ToString(), TextContentWriter.Render(table, new() { FormatProvider = DateTimeFormatInfo.InvariantInfo }));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // All rows share one set of buffers of about 200 KB. Buffers of its own would take each row 270 KB.
    [Theory]
    [InlineData(SummaryInterval.Central)]
    [InlineData(SummaryInterval.Shortest)]
    public void TheRowsOfATableShareTheirBuffersButNotTheirValues(SummaryInterval interval)
    {
        const int rows = 40;
        var random = new Philox(17);
        var variable = new VariableDraws(4, 1000, "x", rows, null, null, derived: false);
        var values = new double[rows];
        for (var i = 0; i < 4000; i++)
        {
            foreach (ref var value in values.AsSpan())
            {
                value = random.NextDouble();
            }

            // The undefined diagnostics of a constant must leave no trace in the next row.
            values[3] = 1;
            variable.Store(i / 1000, i % 1000, values, ParameterTransform.Identity);
        }

        var options = new SummaryOptions(0.9, interval);
        var token = TestContext.Current.CancellationToken;
        var table = variable.Summaries(options, token);
        for (var i = 0; i < rows; i++)
        {
            var alone = variable.Summary(i, options.Level, variable.CreateRankWorkspace(), interval,
                new SummaryCancellation(token));
            Assert.Equal(alone, table[i]);
        }

        Assert.InRange(AllocationCounter.Allocated(() => variable.Summaries(options, token)), 0, 1_000_000);
    }

    // Four digits would print both limits of the first row as 8849, and leave its mean outside them.
    [Theory]
    [InlineData(8848.86, 0.21, 8848.5145, 8849.2054, "8848.51", "8849.21")]
    [InlineData(-8848.86, 0.21, -8849.2054, -8848.5145, "-8849.21", "-8848.51")]
    [InlineData(101325.4, 0.9, 101323.92, 101326.88, "101323.92", "101326.88")]
    [InlineData(101325.4, 1.2, 101323.42, 101327.38, "101323.4", "101327.4")]
    [InlineData(2.5, 1.3, 0.36172, 4.63828, "0.3617", "4.638")]
    [InlineData(52345, 1200, 50371.2, 54318.8, "5.037E+04", "5.432E+04")]
    [InlineData(5, 0, 5, 5, "5", "5")]
    public void TheDeviationSetsThePrecisionOfTheLimits(double mean, double deviation, double lower, double upper,
        string first, string second)
    {
        var table = new SummaryTable([new ElementSummary("x", mean, deviation, lower, upper, 1000, 1)], new SummaryOptions());
        var cells = table.ToString().Split('\n')[4].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal([first, second], cells[3..5]);
    }

    [Fact]
    public void InvalidIntervalsAndMissingQuantitiesAreRefusedEvenForEmptySelections()
    {
        foreach (var level in new[] { 0, 1, -0.1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => Array.Empty<ElementDraws>().Summary(level, Token));
        }

        Assert.Throws<ArgumentOutOfRangeException>("interval", () => new SummaryOptions(interval: (SummaryInterval)42));
        Assert.Throws<ArgumentNullException>("options", () => Array.Empty<ElementDraws>().Summary(null!, Token));
        Assert.Throws<ArgumentNullException>("quantities", () => SummaryExtensions.Summary(null!, Token));
        Assert.Throws<ArgumentException>("quantities", () => new ElementDraws[] { null! }.Summary(Token));
    }
}
