// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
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
    private PlotLayout _layout = null!;

    [Params(1_000, 100_000, 1_000_000)]
    public int Points { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _figure = CreateFigure(Points).Prepare();
        _layout = Layout();
    }

    internal static Figure CreateFigure(int count)
    {
        var dose = new double[count];
        var response = new double[count];
        for (var i = 0; i < count; i++)
        {
            dose[i] = 10.0 * i / (count - 1);
            response[i] = (2 * dose[i]) + Math.Sin(i);
        }

        var panel = Plots.Points(dose, response)
            .WithX(Axis.Linear().WithTitle("Dose"))
            .WithY(Axis.Linear().WithTitle("Response"));
        return Figure.Single(panel).WithTitle("Response by dose");
    }

    [Benchmark]
    public PlotLayout Layout() => _figure.Layout(new(640, 480), _style, CultureInfo.InvariantCulture);

    [Benchmark]
    public void WriteSvg() => _layout.WriteSvg(Stream.Null);
}
