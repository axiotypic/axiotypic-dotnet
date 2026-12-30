// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using BenchmarkDotNet.Attributes;

namespace Axiotypic.Drawing.Benchmarks;

/// <summary>Measures the cost of writing a small picture on its own and when many copies share a definition.</summary>
[MemoryDiagnoser]
public class SvgPictureBenchmarks
{
    private Picture _rectangle = null!;
    private Picture _repeated = null!;

    [GlobalSetup]
    public void Setup()
    {
        var size = new SizeD(32, 32);
        var child = new PictureBuilder(size);
        child.FillRectangle(new(0, 0, 1, 1), Colors.Red);
        _rectangle = child.Build();

        var page = new PictureBuilder(size);
        for (var i = 0; i < 10_000; i++)
        {
            page.DrawPicture(_rectangle, Affine2D.Identity);
        }

        _repeated = page.Build();
    }

    [Benchmark]
    public void WriteOneRectangle() => SvgWriter.Write(_rectangle, Stream.Null);

    [Benchmark]
    public void WriteTenThousandCopies() => SvgWriter.Write(_repeated, Stream.Null);
}
