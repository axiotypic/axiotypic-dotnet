// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Statistics;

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

        Assert.Throws<ArgumentNullException>("panel", () => Figure.Single(null!));
        Assert.Throws<ArgumentNullException>("title", () => figure.WithTitle(null!));
        Assert.Throws<ArgumentNullException>("key", () => figure.ReplaceLayer(null!, figure.Panels[0].Layers[0]));
        Assert.Throws<ArgumentNullException>("layer", () => figure.ReplaceLayer("fit", null!));
        Assert.Throws<ArgumentException>("key", () => figure.ReplaceLayer("line", figure.Panels[0].Layers[0]));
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
