// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using BenchmarkDotNet.Attributes;

namespace Axiotypic.Typography.Benchmarks;

/// <summary>Measures a trusted in-memory font and a report label on fresh and reused faces.</summary>
[MemoryDiagnoser]
public class TypographyBenchmarks
{
    private const string Label = "Température −12.5 °C";
    private byte[] _font = null!;
    private TextStyle _warm = null!;
    private TextStyle _fresh = null!;

    [GlobalSetup]
    public void Setup()
    {
        using var stream = typeof(TypographyBenchmarks).Assembly.GetManifestResourceStream("DejaVuSans.ttf")!;
        _font = new byte[stream.Length];
        stream.ReadExactly(_font);
        _warm = new TextStyle(Load(), 16);
        _ = TextLayout.SingleLine(Label, _warm);
    }

    [Benchmark]
    public FontFace Load()
    {
        using var stream = new MemoryStream(_font, writable: false);
        return FontFace.Load(stream);
    }

    [IterationSetup(Target = nameof(FirstLine))]
    public void NewFace()
    {
        _fresh = new TextStyle(Load(), 16);
    }

    [Benchmark]
    public TextLine FirstLine() => TextLayout.SingleLine(Label, _fresh);

    [Benchmark]
    public TextLine RepeatedLabel() => TextLayout.SingleLine(Label, _warm);
}
