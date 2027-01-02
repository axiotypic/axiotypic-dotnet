// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Testing;

namespace Axiotypic.Plot.Tests;

public class SourceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AProjectedFrameKeepsRepeatedRowsPairedInThePlot()
    {
        var dose = Col.Named<double>("dose");
        var response = Col.Named<double>("response");
        var frame = MakeFrame().SelectColumns(response, dose).RenameColumn(dose, "amount").TakeRows([2, 0, 2]);
        var source = Source.FromFrame(frame);
        var figure = Figure.Single(Plots.Points(source.Column<double>("amount"), source.Column<double>("response")));

        var table = TableEmitter.Write(figure.Prepare(Token));
        Assert.Contains("x (Double, named \"amount\"): 10, 0, 10", table, StringComparison.Ordinal);
        Assert.Contains("y (Double, named \"response\"): 22, 10, 22", table, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFrameExampleDrawsItsColumnsUnderTheirNames()
    {
        var source = Source.FromFrame(MakeFrame());
        var dose = source.Column<double>("dose");
        var response = source.Column<double>("response");
        var figure = Figure.Single(Plots.Points(dose, response));

        // Written by hand from the values in the frame.
        const string Expected = """
            figure
            panel panel-1
              x: linear from -0.5 to 10.5, "dose" from a column
              y: linear from -8.45 to 23.45, "response" from a column
              layer layer-1: points
                source: the caller's rows
                rows 0 to 2
                x (Double, named "dose"): 0, 1, 10
                y (Double, named "response"): 10, -7, 22

            """;
        Assert.Equal(Expected.ReplaceLineEndings("\n"), TableEmitter.Write(figure.Prepare(Token)));
    }

    [Fact]
    public void ALaterChangeToTheFrameDoesNotChangeTheFigure()
    {
        var frame = MakeFrame();
        var source = Source.FromFrame(frame);
        var figure = Figure.Single(Plots.Points(source.Column<double>("dose"), source.Column<double>("response")));
        var before = TableEmitter.Write(figure.Prepare(Token));

        ((Series<double>)frame["dose"]!).AsSpan().Fill(99);
        ((Series<double>)frame["response"]!).AsSpan().Fill(99);

        Assert.Equal(before, TableEmitter.Write(figure.Prepare(Token)));
        Assert.Contains("0, 1, 10", before, StringComparison.Ordinal);

        // Another layer made later still agrees with the first.
        Assert.Same(source.Column<double>("dose"), source.Column<double>("dose"));
        Assert.Equal([0, 1, 10], source.Column<double>("dose").Values);
    }

    [Fact]
    public void AColumnIsCopiedWhenItIsFirstAskedFor()
    {
        var frame = MakeFrame();
        var source = Source.FromFrame(frame);

        ((Series<double>)frame["dose"]!)[0] = 5;

        Assert.Equal([5, 1, 10], source.Column<double>("dose").Values);
    }

    [Fact]
    public void FindingAColumnAgainAllocatesNothing()
    {
        // A caller can read thousands of columns by name, so a lookup must not search the frame or make anything.
        var source = Source.FromFrame(MakeFrame());
        var first = source.Column<double>("response");

        var before = AllocationCounter.Start();
        var again = source.Column<double>("response");
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Same(first, again);
    }

    [Fact]
    public void TheColumnsAreThoseThatTheFrameHadAtFirst()
    {
        var frame = MakeFrame();
        var source = Source.FromFrame(frame);

        frame.RemoveAt(0);
        frame["late"] = new Series<double>([1, 2, 3]);

        Assert.Equal([0, 1, 10], source.Column<double>("dose").Values);
        Assert.Throws<ArgumentException>("name", () => source.Column<double>("late"));
    }

    [Fact]
    public void ARenamedColumnKeepsTheNameThatItWasFoundBy()
    {
        var frame = MakeFrame();
        var source = Source.FromFrame(frame);

        (frame[0].Name, frame[1].Name) = ("response", "dose");
        var (dose, response) = (source.Column<double>("dose"), source.Column<double>("response"));

        Assert.Equal([0, 1, 10], dose.Values);
        Assert.Equal(("dose", "response"), (dose.Name, response.Name));
        var panel = Assert.Single(Figure.Single(Plots.Points(dose, response)).Prepare(Token).Panels);
        Assert.Equal(("dose", "response"), (panel.X.Title, panel.Y.Title));
    }

    [Fact]
    public void AnotherFrameThatRenamesASeriesDoesNotRenameTheColumn()
    {
        var frame = MakeFrame();
        var source = Source.FromFrame(frame);

        var dose = frame["dose"];
        Assert.NotNull(dose);
        _ = new DataFrame { ["amount"] = dose };

        Assert.Equal("dose", source.Column<double>("dose").Name);
        Assert.Throws<ArgumentException>("name", () => source.Column<double>("amount"));
    }

    [Fact]
    public void AnAbsentNameFailsWhenTheColumnIsBound()
    {
        var source = Source.FromFrame(MakeFrame());

        // Case matters, as it does in the frame.
        AssertError(
            "The frame has no column with the name 'Dose'. It has 'dose', 'response', 'site'.",
            "name",
            () => source.Column<double>("Dose"));
        AssertError(
            "The frame has no column with the name 'dose'. None of its columns has a name.",
            "name",
            () => Source.FromFrame(new ReadOnlyDataFrame([new ReadOnlySeries<double>([1])])).Column<double>("dose"));
        AssertError(
            "The frame has no column with the name 'dose'. None of its columns has a name.",
            "name",
            () => Source.FromFrame(ReadOnlyDataFrame.Empty).Column<double>("dose"));
    }

    [Fact]
    public void AMessageShowsAFewNamesAndShortensLongOnes()
    {
        var columns = Enumerable.Range(0, 1000)
            .Select(ReadOnlySeries (i) => new ReadOnlySeries<int>([1], name: $"{i:0000}{new string('n', 500)}"));
        var source = Source.FromFrame(new ReadOnlyDataFrame([.. columns]));

        var error = Assert.Throws<ArgumentException>("name", () => source.Column<int>(new string('m', 5000)));

        Assert.InRange(error.Message.Length, 1, 1000);
        Assert.Contains("'0009nn", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("'0010", error.Message, StringComparison.Ordinal);
        Assert.Contains(" and 990 more.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANameThatTwoColumnsHaveFailsAndThePositionWorks()
    {
        var source = Source.FromFrame(new ReadOnlyDataFrame(
        [
            new ReadOnlySeries<double>([1], name: "dose"),
            new ReadOnlySeries<int>([2], name: "day"),
            new ReadOnlySeries<double>([3], name: "dose"),
        ]));

        // The frame itself returns the first one.
        AssertError(
            "Columns 0 and 2 of the frame both have the name 'dose'. Ask for one of them by its position.",
            "name",
            () => source.Column<double>("dose"));

        Assert.Equal([2], source.Column<int>("day").Values);
        Assert.Equal([1.0], source.Column<double>(0).Values);
        Assert.Equal([3.0], source.Column<double>(2).Values);
        Assert.Equal("dose", source.Column<double>(2).Name);
        Assert.Same(source.Column<int>("day"), source.Column<int>(1));
        Assert.Throws<ArgumentOutOfRangeException>("index", () => source.Column<double>(3));
        Assert.Throws<ArgumentOutOfRangeException>("index", () => source.Column<double>(-1));
    }

    [Fact]
    public void AMessageNamesTheFirstTwoOfManyColumnsThatShareAName()
    {
        string?[] names = [null, "dose", "day", "dose", null, "dose", "dose"];
        var source = Source.FromFrame(
            new ReadOnlyDataFrame([.. names.Select(ReadOnlySeries (name, i) => new ReadOnlySeries<int>([i], name: name))]));

        AssertError(
            "Columns 1 and 3 of the frame both have the name 'dose'. Ask for one of them by its position.",
            "name",
            () => source.Column<int>("dose"));
        AssertError(
            "The frame has no column with the name 'week'. It has 'dose', 'day'.", "name", () => source.Column<int>("week"));
        Assert.Equal([2], source.Column<int>("day").Values);
    }

    [Fact]
    public void AGeneratedNameIsNotAPosition()
    {
        // The second column already has the name "0", so the frame gives the first one the next free number.
        var frame = new DataFrame([new Series<int>([7]), new Series<int>([8]).WithName("0")]);
        var source = Source.FromFrame(frame);

        Assert.Equal([7], source.Column<int>(0).Values);
        Assert.Equal([8], source.Column<int>("0").Values);
        Assert.Equal([7], source.Column<int>("1").Values);
    }

    [Fact]
    public void AnotherTypeFailsWhenTheColumnIsBound()
    {
        var source = Source.FromFrame(MakeFrame());
        _ = source.Column<double>("dose");

        // The answer is the same before and after the column was copied.
        AssertError(
            "Column 0 of the frame, 'dose', holds Double values and not Decimal values.",
            "name",
            () => source.Column<decimal>("dose"));
        AssertError(
            "Column 1 of the frame, 'response', holds Double values and not NaInt<Int32> values.",
            "index",
            () => source.Column<NaInt<int>>(1));
        AssertError(
            "Column 0 of the frame holds Int32 values and not Int64 values.",
            "index",
            () => Source.FromFrame(new ReadOnlyDataFrame([new ReadOnlySeries<int>([1])])).Column<long>(0));
    }

    [Fact]
    public void AColumnMustSupplyTheTypeItReports()
    {
        var frame = ReadOnlyDataFrame.Create(new MislabeledSeries());
        var source = Source.FromFrame(frame);
        AssertError(
            "Column 0 of the frame, 'dose', holds Double values and not Int32 values.",
            "name", () => source.Column<int>("dose"));
        AssertError(
            "Column 0 of the frame, 'dose', reports Double values but does not supply a typed series for them.",
            "index", () => source.Column<double>(0));
    }

    [Fact]
    public void AColumnKeepsItsCategoriesAndLabels()
    {
        var stages = new Series<int>([70, 40])
            .WithName("stage")
            .WithCategories(CategorySet.CreateOrdered(40, 10, 70))
            .WithValueLabels([new(40, "Started")]);

        Assert.Equal(Column.FromSeries(stages), Source.FromFrame(new DataFrame([stages])).Column<int>("stage"));
    }

    [Fact]
    public void CategoriesThatACopyWouldLoseNameTheArgumentOfTheCaller()
    {
        var hidden = new System.Collections.ObjectModel.ReadOnlySet<string>(
            new HashSet<string>(["low"], StringComparer.OrdinalIgnoreCase));
        var series = new ReadOnlySeries<string>(["LOW"], name: "dose", categories: ReadOnlyCategorySet.Create(hidden));
        var source = Source.FromFrame(new ReadOnlyDataFrame([series]));

        Assert.Throws<ArgumentException>("name", () => source.Column<string>("dose"));
        Assert.Throws<ArgumentException>("index", () => source.Column<string>(0));
    }

    [Fact]
    public async Task ThreadsThatAskAtOnceGetTheSameColumn()
    {
        // A long column takes long enough to copy for the threads to overlap.
        var frame = new ReadOnlyDataFrame([new ReadOnlySeries<double>(new double[1_000_000], name: "dose")]);
        var cancellation = TestContext.Current.CancellationToken;
        for (var round = 0; round < 10; round++)
        {
            var source = Source.FromFrame(frame);
            using var barrier = new Barrier(4);
            var columns = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Factory.StartNew(
                () =>
                {
                    // If the run stops before every thread has started, the others must not wait for it.
                    barrier.SignalAndWait(cancellation);
                    return source.Column<double>("dose");
                },
                cancellation,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default)));

            Assert.All(columns, column => Assert.Same(columns[0], column));
        }
    }

    [Fact]
    public void AMissingArgumentIsRejected()
    {
        Assert.Throws<ArgumentNullException>("frame", () => Source.FromFrame(null!));
        Assert.Throws<ArgumentNullException>("name", () => Source.FromFrame(MakeFrame()).Column<double>(null!));
    }

    [Fact]
    public void AnAxisTakesTheNameOfItsColumnsOnlyWhenNothingElseNamesIt()
    {
        var source = Source.FromFrame(MakeFrame());
        var (dose, response) = (source.Column<double>("dose"), source.Column<double>("response"));
        var panel = Plots.Points(dose, response);

        AssertTitles("dose", "response", panel);
        AssertTitles("Dose (mg)", "response", panel.WithX(Axis.Linear().WithTitle("Dose (mg)")));
        AssertTitles("dose", "", panel.WithY(Axis.Linear().WithTitle("")));

        // Limits do not name an axis, and neither does a layer with no names.
        AssertTitles("dose", "response", panel.WithX(Axis.Linear(new Range<int>(0, 20))));
        AssertTitles("dose", "response", panel.Add(Mark.Line(Column.Copy([0, 10]), Column.Copy([1, 21]))));
        AssertTitles("dose", "response", Panel.Create(Mark.Line(Column.Copy([0, 10]), Column.Copy([1, 21]))).Add(Mark.Points(dose, response)));

        // The vertical axis shows both columns, so neither name is right for it.
        AssertTitles("dose", null, panel.Add(Mark.Points(dose, dose)));
        AssertTitles("dose", null, panel.Add(Mark.Points(dose, dose)).Add(Mark.Points(dose, response)));

        // A histogram takes its horizontal title from the observations, even when none falls in a bin.
        var histogram = Mark.Histogram(dose, Bins.Edges<int>([0, 10]), HistogramScale.Count);
        AssertTitles("dose", null, Panel.Create(histogram));
        AssertTitles("Dose (mg)", null, Panel.Create(histogram).WithX(Axis.Linear().WithTitle("Dose (mg)")));
        AssertTitles(null, "dose", Plots.Points(response, dose).Add(histogram));
        AssertTitles("dose", null, Panel.Create(Mark.Histogram(dose, Bins.Edges<int>([11, 12]), HistogramScale.Density)));

        // A column with no text in its name does not name an axis.
        AssertTitles(null, null, Plots.Line(new Series<int>([1]).WithName(" "), new Series<int>([1])));

        static void AssertTitles(string? x, string? y, Panel panel)
        {
            var prepared = Assert.Single(Figure.Single(panel).Prepare().Panels);
            Assert.Equal((x, y), (prepared.X.Title, prepared.Y.Title));
        }
    }

    private sealed class MislabeledSeries() : ReadOnlySeries<int>([1], name: "dose"), IReadOnlySeries
    {
        Type IReadOnlySeries.ItemType => typeof(double);
    }

    private static DataFrame MakeFrame()
    {
        return new(
        [
            new Series<double>([0, 1, 10]).WithName("dose"),
            new Series<double>([10, -7, 22]).WithName("response"),
            new Series<string>(["a", "b", "b"]).WithName("site"),
        ]);
    }

    private static void AssertError(string expected, string parameter, Func<object> bind)
    {
        Assert.StartsWith(expected, Assert.Throws<ArgumentException>(parameter, bind).Message, StringComparison.Ordinal);
    }
}
