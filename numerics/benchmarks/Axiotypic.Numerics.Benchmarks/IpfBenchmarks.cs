// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Categorical;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class IpfBenchmarks
{
    private MarginProblem _uniform = null!;
    private MarginProblem _offset = null!;
    private MarginProblem _small = null!;
    private MarginProblem _pairs = null!;

    [GlobalSetup]
    public void Setup()
    {
        _uniform = Square(256, false);
        _offset = Square(128, true);
        _small = Square(4, true);

        // The three pair margins group cells in different orders.
        var a = Axis("a", 24);
        var b = Axis("b", 24);
        var c = Axis("c", 24);
        var random = new Pcg64Dxsm(173);
        var counts = new long[24 * 24 * 24];
        for (var i = 0; i < counts.Length; i++)
            counts[i] = random.NextInt32(1, 40);
        var table = CountTable.Create([a, b, c], counts);
        _pairs = MarginProblem.Create([a, b, c], [table.Project(a, b), table.Project(b, c), table.Project(a, c)]);
    }

    [Benchmark]
    public MarginFit OneSweep() => Fit(_uniform);

    [Benchmark]
    public MarginFit RepeatedSweeps() => Fit(_offset);

    [Benchmark]
    public MarginFit SmallTable() => Fit(_small);

    [Benchmark]
    public MarginFit PairMargins() => Fit(_pairs);

    private static MarginFit Fit(MarginProblem problem) => ((MarginFitResult.Regular)Ipf.Fit(problem)).Fit;

    private static TableAxis Axis(string name, int size) => TableAxis.Create<int>(name, [.. Enumerable.Range(0, size)]);

    private static MarginProblem Square(int size, bool withOffset)
    {
        var a = Axis("a", size);
        var b = Axis("b", size);
        var totals = Enumerable.Repeat((long)size, size).ToArray();
        CountTable[] margins = [CountTable.Create([a], totals), CountTable.Create([b], totals)];
        if (!withOffset)
            return MarginProblem.Create([a, b], margins);

        // Favor matching row and column groups, with variation within each group.
        var offsets = new double[size * size];
        for (var i = 0; i < offsets.Length; i++)
            offsets[i] = (i / size % 3 == i % size % 3 ? 2 : 0) + (i * 37 % 17) * 0.01;
        return MarginProblem.Create([a, b], margins, offset: Offset.Fixed(offsets));
    }
}
