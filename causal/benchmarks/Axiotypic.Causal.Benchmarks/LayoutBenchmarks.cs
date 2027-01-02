// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Causal.Plot;
using Axiotypic.Drawing;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Causal.Benchmarks;

/// <summary>Lays out and draws a graph with about three arrows for every two variables.</summary>
[MemoryDiagnoser]
public class LayoutBenchmarks
{
    private static readonly TextStyle s_style = new(DejaVuSans.Regular, 14);
    private DagDiagram _diagram = null!;

    [Params(10, 36, 100)]
    public int Variables { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var builder = new DagBuilder();
        DagVariable[] variables = [.. Enumerable.Range(0, Variables)
            .Select(i => builder.AddObservedVariable(i.ToString(CultureInfo.InvariantCulture)))];
        for (int i = 1; i < Variables; i++)
        {
            int first = Earlier(i, i);
            int second = Earlier(i + Variables, i);
            builder.AddArrow(variables[first], variables[i]);
            if (i % 3 != 0 && second != first)
            {
                builder.AddArrow(variables[second], variables[i]);
            }
        }

        _diagram = CausalPlot.Diagram(builder.Build());

        // Multiplying by a large odd number scatters the causes, in the same way on every run.
        static int Earlier(int key, int count) => (int)((uint)key * 2_654_435_761u % (uint)count);
    }

    [Benchmark]
    public DiagramLayout Layout() => _diagram.Layout(new SizeD(10_000, 10_000), s_style);
}
