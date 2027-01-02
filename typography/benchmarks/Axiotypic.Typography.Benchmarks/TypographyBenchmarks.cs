// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using BenchmarkDotNet.Attributes;

namespace Axiotypic.Typography.Benchmarks;

/// <summary>Measures a trusted in-memory font and a report label on fresh and reused faces.</summary>
[MemoryDiagnoser]
public class TypographyBenchmarks
{
    private const string Label = "Température −12.5 °C";
    private const int Labels = 1_000;
    private static readonly string[] s_labels = [.. Enumerable.Range(0, Labels).Select(i => $"Site {i}")];
    private static readonly string[] s_rejected = [.. Enumerable.Range(0, Labels).Select(i => $"Site\t{i}")];

    // The compiled benchmark held U+FFFD in place of the half when this was a literal.
    private static readonly string s_invalid = new(['a', (char)0xD800, 'b']);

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
        _ = TextLayout.CreateLine(Label, _warm);

        if (TryMissingGlyph() || TryUnsupportedScript() || TryInvalidText() || TryLineBreak()
            || TryDistinctLabels() != Labels || TryDistinctRejectedLabels() != 0)
        {
            throw new InvalidOperationException("A benchmark does not measure the outcome that its name says.");
        }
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
    public TextLine FirstLine() => TextLayout.CreateLine(Label, _fresh);

    [Benchmark]
    public TextLine RepeatedLabel() => TextLayout.CreateLine(Label, _warm);

    [Benchmark]
    public bool TryRepeatedLabel() => TextLayout.TryCreateLine(Label, _warm, out _, out _);

    [Benchmark]
    public bool TryMissingGlyph() => TextLayout.TryCreateLine("a\tb", _warm, out _, out _);

    [Benchmark]
    public bool TryUnsupportedScript() => TextLayout.TryCreateLine("a\u05D0b", _warm, out _, out _);

    [Benchmark]
    public bool TryInvalidText() => TextLayout.TryCreateLine(s_invalid, _warm, out _, out _);

    [Benchmark]
    public bool TryLineBreak() => TextLayout.TryCreateLine("a\nb", _warm, out _, out _);

    [Benchmark(OperationsPerInvoke = Labels)]
    public int TryDistinctLabels() => CountLines(s_labels);

    [Benchmark(OperationsPerInvoke = Labels)]
    public int TryDistinctRejectedLabels() => CountLines(s_rejected);

    private int CountLines(string[] labels)
    {
        var lines = 0;
        foreach (var label in labels)
        {
            lines += TextLayout.TryCreateLine(label, _warm, out _, out _) ? 1 : 0;
        }

        return lines;
    }
}
