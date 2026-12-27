// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Plot.Benchmarks;

/// <summary>Times layout and writing of a labeled point plot separately.</summary>
[MemoryDiagnoser]
public class PlotBenchmarks
{
    private readonly TextStyle _style = new(DejaVuSans.Regular, 12);
    private PreparedFigure _figure = null!;
    private Picture _picture = null!;

    [Params(1_000, 100_000, 1_000_000)]
    public int Points { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var dose = new double[Points];
        var response = new double[Points];
        for (var i = 0; i < Points; i++)
        {
            dose[i] = 10.0 * i / (Points - 1);
            response[i] = (2 * dose[i]) + Math.Sin(i);
        }

        var panel = Plots.Points(dose, response)
            .WithX(Axis.Linear().WithTitle("Dose"))
            .WithY(Axis.Linear().WithTitle("Response"));
        _figure = Figure.Single(panel).WithTitle("Response by dose").Prepare();
        _picture = Layout().Picture;
    }

    [Benchmark]
    public PlotLayout Layout() => _figure.Layout(new(640, 480), _style, CultureInfo.InvariantCulture);

    [Benchmark]
    public void WriteSvg() => SvgWriter.Write(_picture, Stream.Null);
}
