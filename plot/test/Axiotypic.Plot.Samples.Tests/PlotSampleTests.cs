// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Xml.Linq;
using Gallery = Axiotypic.Plot.FSharp.Tests.Gallery;

namespace Axiotypic.Plot.Samples;

[Trait("Tier", "Functional")]
public sealed class PlotSampleTests
{
    [Fact]
    public Task FittedLine() =>
        CheckBothAsync("FittedLine", Gallery.fit(), "Response by dose", "Least squares (Line)");

    [Fact]
    public Task Histogram() =>
        CheckBothAsync("Histogram", Gallery.histogram(), "Plot", "Y from 0 to 4/15.");

    [Fact]
    public Task OrderedCounts() =>
        CheckBothAsync("OrderedCounts", Gallery.stages(), "Responses by stage", "stage categories include 40, 10, 70.");

    private static async Task CheckBothAsync(string name, Figure figure, string title, string detail)
    {
        var expected = Gallery.write(figure);
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            foreach (var extension in new[] { "cs", "fsx" })
            {
                // Give each program its own folder so it cannot pass by reading the other program's file.
                var folder = Path.Combine(directory.FullName, extension);
                var result = await SampleProgram.RunSampleAsync($"{name}.{extension}", TimeSpan.FromMinutes(2), folder);
                result.EnsureSuccess();
                var path = Path.Combine(folder, $"{name}.svg");
                Assert.Equal(path, result.StandardOutput);

                var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
                using var stream = new MemoryStream(bytes);
                var root = XElement.Load(stream);
                XNamespace svg = "http://www.w3.org/2000/svg";
                Assert.Equal(svg + "svg", root.Name);
                Assert.Equal("0 0 640 480", (string?)root.Attribute("viewBox"));
                Assert.Equal(title, root.Element(svg + "title")!.Value);
                Assert.Contains(detail, root.Element(svg + "desc")!.Value, StringComparison.Ordinal);
                Assert.Equal(expected, bytes);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
