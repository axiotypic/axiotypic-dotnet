// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Axiotypic.Plot.Raster;

namespace Axiotypic.Plot.Benchmarks;

/// <summary>Compares the size and the writing time of a scatter plot as vectors and with its points as an image.</summary>
internal static class BitmapLayerMeasurements
{
    private const int Repeats = 5;

    // A logical inch has 96 units. Zero stands for vectors.
    private static readonly int[] _resolutions = [0, 150, 300, 600];

    public static void Run(string? directory)
    {
        Console.WriteLine($"Runtime {Environment.Version}. {Environment.ProcessorCount} logical processors.");
        Console.WriteLine(string.Join(',', "points", "pixels per inch", "svg bytes", "gzip bytes", "png bytes", "base64 characters",
            "image size", "median ms", "lowest ms", "highest ms"));
        foreach (var count in new[] { 100, 1_000, 10_000, 100_000 })
        {
            var layout = CreateFigure(count).Layout();
            foreach (var resolution in _resolutions)
            {
                // Compile the code for this size of input before timing it.
                Write(layout, resolution, Stream.Null);
                Write(layout, resolution, Stream.Null);
            }

            // Take the resolutions in turn, so that a slow moment of the machine does not fall on one of them.
            var times = _resolutions.Select(_ => new List<double>()).ToArray();
            for (var repeat = 0; repeat < Repeats; repeat++)
            {
                foreach (var (index, resolution) in _resolutions.Index())
                {
                    var start = Stopwatch.GetTimestamp();
                    Write(layout, resolution, Stream.Null);
                    times[index].Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }
            }

            foreach (var (index, resolution) in _resolutions.Index())
            {
                using var file = new MemoryStream();
                Write(layout, resolution, file);
                var bytes = file.ToArray();
                if (directory is not null)
                {
                    File.WriteAllBytes(Path.Combine(directory, $"{count}-{resolution}.svg"), bytes);
                }

                times[index].Sort();
                Console.WriteLine(FormattableString.Invariant(
                    $"{count},{resolution},{bytes.Length},{Compress(bytes)},{DescribeImage(bytes)},{times[index][Repeats / 2]:F1},{times[index][0]:F1},{times[index][^1]:F1}"));
            }
        }
    }

    private static Figure CreateFigure(int count)
    {
        // The same points, page and opacity as the PDF comparison in docs/drawing.md.
        var figure = PlotBenchmarks.CreateFigure(count);
        return figure.ReplaceLayer("layer-1", figure.Panels[0].Layers[0].WithOpacity(0.3));
    }

    private static void Write(PlotLayout layout, int resolution, Stream stream)
    {
        if (resolution == 0)
        {
            layout.WriteSvg(stream);
        }
        else
        {
            layout.WriteSvg(stream, ["layer-1"], resolution / 96.0);
        }
    }

    private static long Compress(byte[] bytes)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(bytes);
        }

        return output.Length;
    }

    private static string DescribeImage(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes);
        const string prefix = "base64,";
        var start = text.IndexOf(prefix, StringComparison.Ordinal);
        if (start < 0)
        {
            return "0,0,none";
        }

        start += prefix.Length;
        var length = text.IndexOf('"', start, StringComparison.Ordinal) - start;
        var png = Convert.FromBase64String(text.Substring(start, length));
        var width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        return FormattableString.Invariant($"{png.Length},{length},{width} x {height}");
    }
}
