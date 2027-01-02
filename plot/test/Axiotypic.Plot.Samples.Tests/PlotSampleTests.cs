// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Axiotypic.Plot.Raster;
using Gallery = Axiotypic.Plot.FSharp.Tests.Gallery;
using ModelGallery = Axiotypic.Plot.FSharp.Tests.ModelGallery;

namespace Axiotypic.Plot.Samples;

[Trait("Tier", "Functional")]
public sealed class PlotSampleTests
{
    [Fact]
    public Task BitmapLayers()
    {
        var figure = Gallery.dense();
        using var mixed = new MemoryStream();
        figure.WriteSvg(mixed, ["morning", "evening"], scale: 3.125, cancellationToken: TestContext.Current.CancellationToken);
        return CheckBothAsync("BitmapLayers", mixed.ToArray(), "Response by dose", "morning (Points), 20000 rows.");
    }

    [Fact]
    public Task FittedLine() =>
        CheckBothAsync("FittedLine", Gallery.fit(), "Response by dose", "Least squares (Line)");

    [Fact]
    public Task FunctionCurve() =>
        CheckBothAsync("FunctionCurve", Gallery.density(), "Observed and model densities", "Model (sampled function), 9 samples, 0 nonfinite.");

    [Fact]
    public Task Contours() =>
        CheckBothAsync(
            "Contours",
            Gallery.contours(),
            "Error of a line by slope and intercept",
            "Lowest value 0.7071 at Slope 0.5 and Intercept 0.");

    [Fact]
    public Task Surface() =>
        CheckBothAsync(
            "Surface",
            Gallery.surface(),
            "Error by slope and intercept",
            "Lowest value 0.7071 at Slope 0.5 and Intercept 0.");

    [Fact]
    public Task Histogram() =>
        CheckBothAsync("Histogram", Gallery.histogram(), "Plot", "Y from 0 to 0.28.");

    [Fact]
    public Task OrderedCounts() =>
        CheckBothAsync("OrderedCounts", Gallery.stages(), "Responses by stage", "stage categories include 40, 10, 70.");

    [Fact]
    public Task BoxPlots() =>
        CheckBothAsync("BoxPlots", Gallery.boxes(), "Waiting times by route", "2 boxes, 9 observations, 1 outlier, 0 omitted.");

    [Fact]
    public Task Violins() =>
        CheckBothAsync(
            "Violins",
            Gallery.violins(),
            "Distribution of waiting times by route",
            "waits (violin plot, equal areas, Silverman bandwidth 1.022 to 1.43, lower limit 0, linear quartiles), 2 shapes, 1 category as points, "
            + "27 observations, 0 omitted.");

    [Fact]
    public Task HeatMap() =>
        CheckBothAsync(
            "HeatMap",
            Gallery.heatMap(),
            "Change in reading score by school and term",
            "change (heat map), 3 rows and 3 columns of cells, 1 without a value.");

    [Fact]
    public Task UtcAxis() =>
        CheckBothAsync(
            "UtcAxis",
            Gallery.utc(),
            "Plot",
            "Date (UTC) from 2024-01-29T00:00:00.0000000Z to 2024-04-04T00:00:00.0000000Z.");

    [Fact]
    public Task GroupedBars() =>
        CheckBothAsync(
            "GroupedBars",
            Gallery.groupedBars(),
            "Orders by shift",
            "Morning (grouped bars, series 1 of 2), 3 bars, 0 omitted.");

    [Fact]
    public Task StackedBars() =>
        CheckBothAsync(
            "StackedBars",
            Gallery.stackedBars(),
            "Change in stock",
            "North (stacked bars), 3 segments, 0 omitted.");

    [Fact]
    public Task StepLine() =>
        CheckBothAsync(
            "StepLine",
            Gallery.step(),
            "Units in stock",
            "layer-1 (step line, changes at interval end), 4 observations, 0 omitted.");

    [Fact]
    public Task Residuals() =>
        CheckBothAsync(
            "Residuals",
            Gallery.residuals(),
            "Residuals against fitted values",
            "residuals (observed minus fitted), 3 observations, 0 omitted.");

    [Fact]
    public Task QqPlot() =>
        CheckBothAsync("QqPlot", Gallery.quantiles(), "Normal quantile comparison", "(Q–Q plot, midpoint probabilities), 4 observations, 0 omitted.");

    [Fact]
    public Task ResidualQuantiles() =>
        CheckBothAsync(
            "ResidualQuantiles",
            ModelGallery.residualQuantiles(),
            "Residuals of defects by machine and day",
            "cells (Q–Q plot, midpoint probabilities), 20 observations, 0 omitted.");

    [Fact]
    public Task DoseCurves() =>
        CheckBothAsync(
            "DoseCurves",
            ModelGallery.doseCurves(),
            "Two curves for the same responses",
            "Probit (sampled function), 121 samples, 0 nonfinite.");

    [Fact]
    public Task Ecdf() =>
        CheckBothAsync("Ecdf", Gallery.ecdf(), "Observed values", "Readings (empirical cumulative distribution), 6 observations, 3 jumps.");

    [Fact]
    public Task NonlinearAxes() =>
        CheckBothAsync(
            "NonlinearAxes",
            Gallery.nonlinear(),
            "Plot",
            "Dose (mg) (log10) from 0.794328 to 125.8925. Count (square root) from 0 to 9.");

    [Fact]
    public Task MinorTicks() =>
        CheckBothAsync(
            "MinorTicks",
            Gallery.minorTicks(),
            "Response by dose",
            "Dose (mg) (log10) from 1 to 100. Response (%) from 0 to 50. layer-1 (Points), 3 rows.");

    [Fact]
    public Task RulesAndRectangles() =>
        CheckBothAsync("RulesAndRectangles", Gallery.intervals(), "Plot", "(Rectangles), 2 rows.");

    [Fact]
    public Task EstimatesAndRanges() =>
        CheckBothAsync(
            "EstimatesAndRanges",
            Gallery.ranges(),
            "Estimates by stage",
            "limits (horizontal error bars), 3 intervals.");

    [Fact]
    public Task FilledArea() =>
        CheckBothAsync(
            "FilledArea",
            Gallery.area(),
            "Values around the target",
            "layer-1 (area to baseline 10), 4 observations, 0 omitted.");

    [Fact]
    public Task UncertaintyBand() =>
        CheckBothAsync(
            "UncertaintyBand",
            Gallery.uncertainty(),
            "Mean response with pointwise confidence limits",
            "limits (pointwise confidence band for the mean, level 0.95), 4 intervals, 0 omitted.");

    [Fact]
    public Task BandWithAMissingBound() =>
        CheckBothAsync("BandWithAMissingBound", Gallery.band(), "Range over time", "limits (band), 4 intervals.");

    [Fact]
    public Task IndependentPanels() =>
        CheckBothAsync("IndependentPanels", Gallery.grid(), "Measurements", "panel-4 (row 2, column 2).");

    [Fact]
    public Task SharedPanels() =>
        CheckBothAsync(
            "SharedPanels",
            Gallery.sharedGrid(),
            "Plot",
            "X shared across the grid. Y shared by row. Shared legend.");

    [Fact]
    public Task ColoredPoints() =>
        CheckBothAsync(
            "ColoredPoints",
            Gallery.coloredPoints(),
            "Soil moisture by position",
            "samples (points colored by value), 6 rows, 1 without a color value, 1 above the color limits.");

    [Fact]
    public Task SharedColors() =>
        CheckBothAsync(
            "SharedColors",
            Gallery.sharedColors(),
            "Plot",
            "Colors show Residual (mm) from -10 to 10, with the middle color at 0.");

    [Fact]
    public Task DecimalSecondsAndLargeIntegers() =>
        CheckBothAsync(
            "DecimalSecondsAndLargeIntegers",
            Gallery.precise(),
            "Plot",
            "X from 9007199254740991.95 to 9007199254740993.05.");

    [Fact]
    public Task MaskAndOption() =>
        CheckBothAsync("MaskAndOption", Gallery.gap(), "Plot", "(Line), 2 rows.");

    [Fact]
    public Task RecordSelectorsKeepOnlyCompletePairs() =>
        CheckBothAsync(
            "RecordSelectorsKeepOnlyCompletePairs",
            Gallery.records(),
            "Plot",
            "X from 0.85 to 4.15. Y from 2.85 to 6.15.");

    [Fact]
    public Task NoCompleteRows() =>
        CheckBothAsync("NoCompleteRows", Gallery.empty(), "Plot", "No usable rows. X has no limits. Y has no limits.");

    [Fact]
    public Task MeasuredLimits() =>
        CheckBothAsync("MeasuredLimits", Gallery.measured(false), "Plot", "Distance (m) from 0 to 4.");

    [Fact]
    public Task FrameAndTensor() =>
        CheckBothAsync("FrameAndTensor", Gallery.frame(), "Plot", "dose from 1.9 to 4.1. Y from 2.9 to 5.1.");

    [Fact]
    public Task StyledLines() =>
        CheckBothAsync("StyledLines", Gallery.styled(), "Plot", "Simulated (Line), 3 rows. Observed (Line), 3 rows.");

    [Fact]
    public Task MarkersAndDashes() =>
        CheckBothAsync("MarkersAndDashes", Gallery.marked(), "Plot", "Planned (Line), 3 rows. Measured (Line), 3 rows.");

    [Fact]
    public Task EqualUnits() =>
        CheckBothAsync("EqualUnits", Gallery.equalUnits(), "Two legs of a route", "One unit has the same length on both axes.");

    [Fact]
    public Task LabeledPoints() =>
        CheckBothAsync(
            "LabeledPoints",
            Gallery.labeledPoints(),
            "Energy to remove an electron",
            "symbols (text), 12 labels, 0 omitted.",
            " x     y label", " 1 13.60 H", " 2 24.59 He", " 3  5.39 Li", " 4  9.32 Be", " 5  8.30 B", " 6 11.26 C", " 7 14.53 N",
            " 8 13.62 O", " 9 17.42 F", "10 21.56 Ne", "11  5.14 Na", "12  7.65 Mg");

    [Fact]
    public Task SharedLegend() =>
        CheckBothAsync("SharedLegend", Gallery.shared(), "Plot", "Sales by region");

    [Fact]
    public async Task SelectAndZoom()
    {
        string[] commands =
        [
            "SelectNext", "SelectNext", "ZoomIn", "size 480 280", "view 2", "click 185 30", "NextPanel", "SelectLast", "PanRight",
            "wheel 180 120 2", "drag 180 120 200 120", "Reset", "size 60 40", "nonsense",
        ];
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var outputs = new List<(string Text, byte[] First, byte[] Second)>();
            foreach (var extension in new[] { "cs", "fsx" })
            {
                var folder = Path.Combine(directory.FullName, extension);
                var result = await SampleProgram.RunSampleAsync($"SelectAndZoom.{extension}", SampleProgram.DefaultLimit, [folder, .. commands]);
                result.EnsureSuccess();
                outputs.Add((result.StandardOutput, await ReadAsync(1), await ReadAsync(2)));

                Task<byte[]> ReadAsync(int view) =>
                    File.ReadAllBytesAsync(Path.Combine(folder, $"SelectAndZoom-{view}.svg"), TestContext.Current.CancellationToken);
            }

            Assert.Equal(outputs[0].Text, outputs[1].Text);
            Assert.Equal(outputs[0].First, outputs[1].First);
            Assert.Equal(outputs[0].Second, outputs[1].Second);

            // The first view keeps its row and range while the second has its own.
            var lines = outputs[0].Text.Split('\n');
            Assert.Contains("row 2 (counted from 0): Time (h) = 3, Reading = 7.25.", After("size 480 280"), StringComparison.Ordinal);
            Assert.Contains("Nothing is selected.", After("click 185 30"), StringComparison.Ordinal);
            Assert.Contains("count = 4, density = 4/15, rows 1, 2, 3, 4 (counted from 0).", After("SelectLast"), StringComparison.Ordinal);
            Assert.Contains("Time (h) from 0.85 to 4.15. Reading from 5.375 to 8.125.", After("Reset"), StringComparison.Ordinal);
            Assert.NotEqual(After("PanRight"), After("Reset"));
            Assert.NotEqual(After("wheel 180 120 2"), After("drag 180 120 200 120"));
            Assert.Contains("Use a larger page or smaller text.", After("size 60 40"), StringComparison.Ordinal);
            Assert.Equal("Unknown command: nonsense", After("nonsense"));

            string After(string command) => lines[Array.IndexOf(lines, $"> {command}") + 1];
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Task CheckBothAsync(string name, Figure figure, string title, string detail, params string[] table) =>
        CheckBothAsync(name, Gallery.write(figure), title, detail, table);

    private static async Task CheckBothAsync(string name, byte[] expected, string title, string detail, params string[] table)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var extension in new[] { "cs", "fsx" })
            {
                // Give each program its own folder so it cannot pass by reading the other program's file.
                var folder = Path.Combine(directory.FullName, extension);
                var result = await SampleProgram.RunSampleAsync($"{name}.{extension}", SampleProgram.DefaultLimit, folder);
                result.EnsureSuccess();
                var path = Path.Combine(folder, $"{name}.svg");

                var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
                using var stream = new MemoryStream(bytes);
                var root = XElement.Load(stream);
                XNamespace svg = "http://www.w3.org/2000/svg";
                Assert.Equal(svg + "svg", root.Name);
                Assert.Equal("0 0 640 480", (string?)root.Attribute("viewBox"));
                Assert.Equal(title, root.Element(svg + "title")!.Value);
                var text = root.Element(svg + "desc")!.Value;
                Assert.Contains(detail, text, StringComparison.Ordinal);

                // The file adds the labels in the drawing below the description. "Plot" stands for a figure with no title.
                string[] description = [text.Split('\n')[0], "", .. table, path];
                Assert.Equal(title == "Plot" ? description : [title, .. description], result.StandardOutput.Split('\n'));
                Assert.Equal(expected, bytes);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
