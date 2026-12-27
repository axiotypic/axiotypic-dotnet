// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using BenchmarkDotNet.Attributes;

namespace Axiotypic.Drawing.Benchmarks;

/// <summary>Writes one prebuilt path to a stream without timing storage.</summary>
[MemoryDiagnoser]
public class DrawingBenchmarks
{
    private Picture _picture = null!;

    [Params(1_000, 100_000, 1_000_000)]
    public int Points { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var path = new PathBuilder();
        path.MoveTo(new(0, 240));
        for (var i = 1; i < Points; i++)
        {
            var x = 640.0 * i / (Points - 1);
            path.LineTo(new(x, 240 + (200 * Math.Sin(x / 10))));
        }

        var page = new PictureBuilder(new(640, 480));
        page.DrawPath(path.Build(), new(Colors.Blue, 1));
        _picture = page.Build();
    }

    [Benchmark]
    public void WriteSvg() => SvgWriter.Write(_picture, Stream.Null);
}
