// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#:project ../src/Axiotypic.Drawing.Raster/Axiotypic.Drawing.Raster.csproj
#:project ../../numerics/src/Axiotypic.Numerics/Axiotypic.Numerics.csproj

// Run from the root with dotnet run --file drawing/benchmarks/DenseLines.cs -c Release --
// Writes PNG images of 1280 by 960 pixels and reports the median of three after two warm-up runs.
// The line of 100,000 noise values exceeds the limit on edges. A failure of any other picture ends the program.
// Noise has independent uniform values. A walk is the running total of independent normal steps.
using System.Diagnostics;
using System.Runtime.InteropServices;
using Axiotypic.Drawing;
using Axiotypic.Drawing.Raster;
using Axiotypic.Numerics.RandomNumbers;

Console.WriteLine($"{RuntimeInformation.FrameworkDescription} {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}");
Report("Noise, 100 values", Line(Noise(100)));
Report("Noise, 1,000 values", Line(Noise(1_000)));
Report("Noise, 10,000 values", Line(Noise(10_000)));
Report("Noise, 100,000 values", Line(Noise(100_000)), canExceedLimit: true);
Report("Walk, 10,000 values", Line(Walk(10_000)));
Report("Walk, 100,000 values", Line(Walk(100_000)));
Report("Points, 100,000 values", Points(Noise(100_000)));
Report("Outlined points, 10,000 values", Points(Noise(10_000), new Pen(Colors.White, 1.5)));

static double[] Noise(int count)
{
    var random = new Philox(42);
    var values = new double[count];
    for (var i = 0; i < count; i++)
    {
        values[i] = random.NextDouble();
    }

    return values;
}

static double[] Walk(int count)
{
    var random = new Philox(42);
    var values = new double[count];
    var total = 0.0;
    for (var i = 0; i < count; i++)
    {
        // The Box-Muller transform.
        total += Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        values[i] = total;
    }

    return values;
}

static PointD[] Place(double[] values)
{
    var (low, high) = (values.Min(), values.Max());
    return [.. values.Select((value, i) => new PointD(
        40 + (590.0 * i / (values.Length - 1)),
        440 - (430 * (value - low) / (high - low))))];
}

static PictureBuilder Page()
{
    var page = new PictureBuilder(new(640, 480));
    page.FillRectangle(new(0, 0, 640, 480), Colors.White);
    return page;
}

static Picture Line(double[] values)
{
    var page = Page();
    page.DrawPolyline(Place(values), new Pen(Colors.SteelBlue, 2) { Cap = LineCap.Round, Join = LineJoin.Round });
    return page.Build();
}

static Picture Points(double[] values, Pen? outline = null)
{
    var disc = new PathBuilder();
    disc.AddEllipse(default, 3, 3);
    var page = Page();
    if (outline is null)
    {
        page.DrawSymbols(disc.Build(), Place(values), Colors.SteelBlue);
    }
    else
    {
        page.DrawSymbols(disc.Build(), Place(values), Colors.SteelBlue, outline);
    }

    return page.Build();
}

static void Report(string name, Picture picture, bool canExceedLimit = false)
{
    var times = new double[3];
    for (var i = -2; i < times.Length; i++)
    {
        var clock = Stopwatch.StartNew();
        try
        {
            PngWriter.Write(picture, Stream.Null, scale: 2);
        }
        catch (RasterizationException error) when (canExceedLimit && error.Reason == RasterizationFailureReason.TooManyEdges)
        {
            Console.WriteLine($"{name}: {error.Message}");
            return;
        }

        if (i >= 0)
        {
            times[i] = clock.Elapsed.TotalMilliseconds;
        }
    }

    Array.Sort(times);
    Console.WriteLine($"{name}: {times[1]:F1} ms, range {times[0]:F1} to {times[2]:F1}");
}
