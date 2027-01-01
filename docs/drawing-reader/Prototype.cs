#!/usr/bin/env -S dotnet --
#:include SvgSink.cs
#:include SvgPlan.cs
#:include LevelSink.cs
#:include PartSink.cs
#:include PathPoints.cs
#:include ../../drawing/src/Axiotypic.Drawing/SvgNumber.cs
#:include ../../drawing/src/Axiotypic.Drawing/SvgText.cs
#:include ../../drawing/src/Axiotypic.Drawing/SvgTrack.cs
#:include ../../eng/test/AllocationCounter.cs
#:project ../../plot/src/Axiotypic.Plot/Axiotypic.Plot.csproj
#:property IsPackable=false
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Draws a Plot figure as SVG through the public PictureSink, compares the bytes with SvgWriter, measures a replay and shows
// what the names and item numbers in two layouts of changed data can match. Run it from the root:
// dotnet run --file docs/drawing-reader/Prototype.cs -c Release --
// To keep the SVG, pass the path of a new file after --.
using System.Diagnostics;
using System.Runtime.InteropServices;
using Axiotypic.Drawing;
using Axiotypic.DrawingReader;
using Axiotypic.Plot;
using Axiotypic.Testing;

var picture = Sales([3, 5, 2, 4], [1, 4, 6, 2]).Layout().Picture;
var options = new SvgOptions { Title = "Sales", Description = "Two years by region, and the trend.", IdPrefix = "sales-" };
var (expected, actual) = (Bytes(SvgWriter.Write), Bytes(SvgSink.Write));
var isSame = expected.AsSpan().SequenceEqual(actual);
Console.WriteLine($"SvgWriter {expected.Length:N0} bytes, SvgSink {actual.Length:N0} bytes, {(isSame ? "identical" : "DIFFERENT")}");
if (args is [var file])
{
    File.WriteAllBytes(file, actual);
}

Console.WriteLine();
Console.WriteLine($"Replay into an empty sink, {RuntimeInformation.FrameworkDescription} on {RuntimeInformation.ProcessArchitecture}");
Measure("the figure above", picture);
foreach (var count in new[] { 1_000, 100_000 })
{
    var x = Enumerable.Range(0, count).Select(i => (double)i).ToArray();
    Measure($"{count:N0} points", Figure.Single(Plots.Points(x, [.. x.Select(Math.Sin)])).Layout().Picture);
}

// The first region drops to zero, so its bar has no shape and each later bar moves up one place in the path.
var before = PartSink.Read(picture);
Console.WriteLine();
Console.WriteLine($"The {before.Count} parts, before and after the data change");
var after = PartSink.Read(Sales([0, 5, 2, 4], [1, 4, 6, 3]).Layout().Picture);
foreach (var (name, part) in before)
{
    Console.WriteLine($"  {name}: {Describe(part)}, then {Describe(after[name])}");
}

return isSame ? 0 : 1;

byte[] Bytes(Action<Picture, Stream, SvgOptions> write)
{
    using var stream = new MemoryStream();
    write(picture, stream, options);
    return stream.ToArray();
}

static string Describe((int Shapes, SortedSet<int> Items) part) =>
    part.Items.Count == 0 ? $"{part.Shapes} shapes" : $"{part.Shapes} shapes of items {string.Join(' ', part.Items)}";

static Figure Sales(double[] first, double[] second)
{
    string[] regions = ["North", "East", "South", "West"];
    var bars = Panel.Create(
            Mark.Bars(regions, first).WithTitle("2025").WithKey("first"),
            Mark.Bars(regions, second).WithTitle("2026").WithKey("second"))
        .WithBarLayout(BarLayout.Grouped)
        .WithY(Axis.Linear().WithTitle("Sales").WithGridLines());
    var (months, amounts) = (Column.Copy([1.0, 2.0, 3.0, 4.0]), Column.Copy(second));
    var trend = Panel.Create(
        Mark.Line(months, amounts).WithTitle("Trend").WithKey("trend").WithDashes(LineDashes.Dashed),
        Mark.Points(months, amounts).WithTitle("Month").WithKey("months").WithOpacity(0.5));
    return Figure.Grid(1, 2, bars, trend).WithTitle("Sales by region");
}

static void Measure(string name, Picture picture)
{
    var sink = new EmptySink();
    picture.Replay(sink);
    var calls = sink.Calls;
    var bytes = AllocationCounter.Allocated(() =>
    {
        picture.Replay(sink);
        return sink;
    });
    var times = new double[51];
    for (var i = -times.Length; i < times.Length; i++)
    {
        // The first half warms up the code. A batch is long enough for the clock.
        var clock = Stopwatch.StartNew();
        for (var run = 0; run < 1000; run++)
        {
            picture.Replay(sink);
        }

        times[Math.Abs(i) % times.Length] = clock.Elapsed.TotalMicroseconds / 1000;
    }

    Array.Sort(times);
    Console.WriteLine($"  {name}: {calls} calls, {bytes} bytes, {times[times.Length / 2]:F2} µs");
}
