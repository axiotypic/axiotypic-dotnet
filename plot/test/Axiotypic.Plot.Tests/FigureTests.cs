// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics;

namespace Axiotypic.Plot.Tests;

public class FigureTests
{
    private static readonly int[] _x = [0, 1, 10];
    private static readonly double[] _y = [10, -7, 22];

    [Fact]
    public void ReplacingALayerLeavesTheFirstFigureUnchanged()
    {
        var first = ResponsePlot();

        var second = first.ReplaceLayer("fit", Mark.Line(Column.Copy([0, 10]), Column.Copy([0, 20])).WithTitle("By eye"));

        Assert.Equal(ResponsePlot(), first);
        Assert.NotEqual(first, second);
        Assert.Equal(["layer-1", "fit"], second.Panels[0].Layers.Select(layer => layer.Key));
        Assert.Equal("Response by dose", second.Title);

        // The two figures share what did not change.
        Assert.Same(first.Panels[0].Layers[0], second.Panels[0].Layers[0]);
        Assert.Same(first.Panels[0].X, second.Panels[0].X);

        // Putting the layer back gives an equal figure.
        Assert.Equal(first, second.ReplaceLayer("fit", first.Panels[0].Layers[1]));
    }

    [Fact]
    public void ATitleDoesNotChangeTheFirstFigure()
    {
        var first = Figure.Single(Plots.Points(_x, _y));

        var second = first.WithTitle("Response");

        Assert.Null(first.Title);
        Assert.Equal("Response", second.Title);
        Assert.Same(first.Panels[0], second.Panels[0]);
    }

    [Fact]
    public void AMissingArgumentIsRejected()
    {
        var figure = ResponsePlot();

        Assert.Throws<ArgumentNullException>("panel", () => Figure.Single((Panel)null!));
        Assert.Throws<ArgumentNullException>("title", () => figure.WithTitle(null!));
        Assert.Throws<ArgumentNullException>("key", () => figure.ReplaceLayer(null!, figure.Panels[0].Layers[0]));
        Assert.Throws<ArgumentNullException>("layer", () => figure.ReplaceLayer("fit", null!));
        Assert.Throws<ArgumentException>("key", () => figure.ReplaceLayer("line", figure.Panels[0].Layers[0]));
    }

    [Fact]
    public void AMessageAboutAnUnknownKeyStaysShortAndOnOneLine()
    {
        // Keys can come from data. A caller may write the message to a log.
        var key = "first\nsecond" + new string('k', 10_000);
        var rules = Enumerable.Range(0, 1_000).Select(i => Mark.RuleY(i).WithKey($"rule {i} {key}")).ToArray();
        var panel = Panel.Create(rules);
        var figure = Figure.Single(panel);
        var grid = Figure.Grid(1, 2, panel, panel);
        var table = Figure.Single(Plots.Ecdf([1, 2])).Prepare(TestContext.Current.CancellationToken).GetTable("layer-1");

        AssertShort(() => figure.ReplaceLayer(key, rules[0]));
        AssertShort(() => grid.ReplaceLayer(key, rules[0]));
        AssertShort(() => grid.ReplaceLayer(key, key, rules[0]));
        AssertShort(() => grid.ReplaceLayer(rules[0].Key!, rules[0]));
        AssertShort(() => figure.Prepare().GetTable(key));
        AssertShort(() => figure.Prepare().GetTable(rules[0].Key!));
        AssertShort(() => table.Values<int>(key));
        AssertShort(() => Panel.Create(rules[0], rules[0]));

        static void AssertShort(Func<object> action)
        {
            var message = Assert.ThrowsAny<ArgumentException>(action).Message;
            Assert.InRange(message.Length, 1, 1_200);
            Assert.DoesNotContain('\n', message);
        }
    }

    [Fact]
    public void AFigureFromFSharpWorksInCSharp()
    {
        // The F# functions return the C# types, so nothing converts the figure.
        Figure figure = FSharp.Figure.single(FSharp.Plots.points(_x, _y));

        Assert.Equal(Figure.Single(Plots.Points(_x, _y)), figure);
        Assert.Equal(Figure.Single(Plots.Points(_x, _y)).WithTitle("Response"), figure.WithTitle("Response"));

        var named = figure.ReplaceLayer("layer-1", figure.Panels[0].Layers[0].WithKey("observations"));
        Assert.Equal("observations", named.Panels[0].Layers[0].Key);
    }

    [Fact]
    public void AFigureFromCSharpWorksInFSharp()
    {
        var fit = LinearRegression.Fit<int, double>(_x, _y);
        var line = FSharp.Mark.withTitle("Least squares", FSharp.Mark.fittedLine(fit, new Range<int>(0, 5)));

        var figure = FSharp.Figure.replaceLayer("fit", line, ResponsePlot());

        Assert.Equal(
            ResponsePlot().ReplaceLayer("fit", Mark.FittedLine(fit, new Range<int>(0, 5)).WithTitle("Least squares")),
            figure);
        Assert.Equal(ResponsePlot().WithTitle("New"), FSharp.Figure.withTitle("New", ResponsePlot()));
    }

    private static Figure ResponsePlot()
    {
        var domain = new Range<int>(0, 10);
        var fit = LinearRegression.Fit<int, double>(_x, _y);
        var panel = Plots.Points(_x, _y)
            .Add(Mark.FittedLine(fit, domain).WithTitle("Least squares").WithKey("fit"))
            .WithX(Axis.Linear(domain).WithTitle("Dose"))
            .WithY(Axis.Linear().WithTitle("Response"));
        return Figure.Single(panel).WithTitle("Response by dose");
    }
}
